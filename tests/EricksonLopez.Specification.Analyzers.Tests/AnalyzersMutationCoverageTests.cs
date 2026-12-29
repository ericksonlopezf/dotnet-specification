// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.CodeAnalysis.Testing.Verifiers;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace EricksonLopez.Specification.Analyzers.Tests;

public sealed class AnalyzersMutationCoverageTests
{
    private const string ExtendedSpecificationMocks = """
        namespace EricksonLopez.Specification
        {
            public interface ISpecification
            {
            }

            public interface ISpecification<T> : ISpecification
            {
                bool IsSatisfiedBy(T entity);
            }

            public interface IExpressionSpecification<T> : ISpecification<T>
            {
                System.Linq.Expressions.Expression<System.Func<T, bool>> BuildExpression();
            }

            public static class Spec
            {
                public static Specification<T> For<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> predicate) => null!;
                public static Specification<T> Guarded<T>(int mode, System.Linq.Expressions.Expression<System.Func<T, bool>> predicate) => null!;
                public static Specification<T> WithLambdaAndExpr<T>(System.Func<bool> localCheck, System.Linq.Expressions.Expression<System.Func<T, bool>> predicate) => null!;
                public static Specification<T> FakeExpr<T>(MyFakeExpr.Expression<System.Func<T, bool>> predicate) => null!;
                public static void Eval<T>(System.Func<T, bool> func) { }
                public static Specification<T> Search<T>(string phrase, params System.Linq.Expressions.Expression<System.Func<T, string>>[] selectors) => null!;
            }

            namespace MyFakeExpr
            {
                public class Expression<T> { }
            }

            public static class FullTextExtensions
            {
                public static bool MatchesFullText(this string? text, string searchTerm) => true;
            }

            public static class BetweenExtensions
            {
                public static bool Between(this int val, int min, int max) => true;
            }

            public static class RangeExtensions
            {
                public static bool InRange(this int val, int min, int max) => true;
                public static bool ContainedByRange(this int val, int min, int max) => true;
            }
        }
        """;

    private const string EfCoreMock = """
        namespace Microsoft.EntityFrameworkCore
        {
            public interface DbFunctions { }
            public static class EF
            {
                public static DbFunctions Functions => null!;
                public static T Property<T>(object entity, string propertyName) => default!;
            }
            public static class DbFunctionsExtensions
            {
                public static bool Like(this DbFunctions functions, string matchExpression, string pattern) => true;
            }
        }
        """;

    private const string ArdalisMock = """
        namespace Ardalis.Specification
        {
            public interface ISpecificationBuilder<T>
            {
                ISpecificationBuilder<T> Where(System.Linq.Expressions.Expression<System.Func<T, bool>> criteria);
                ISpecificationBuilder<T> Include<TProperty>(System.Linq.Expressions.Expression<System.Func<T, TProperty>> includeExpression);
            }

            public abstract class Specification<T>
            {
                protected ISpecificationBuilder<T> Query { get; } = null!;
            }
        }
        """;

    private static async Task VerifyWithExtrasAsync<TAnalyzer>(
        string source,
        IEnumerable<string> extraSources,
        params DiagnosticResult[] expected)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            TestCode = source,
            CompilerDiagnostics = CompilerDiagnostics.None,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80
        };

        test.TestState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        test.TestState.Sources.Add(AnalyzerTestHelper.UsingsMock);
        foreach (var extra in extraSources)
        {
            test.TestState.Sources.Add(extra);
        }

        test.ExpectedDiagnostics.AddRange(expected);
        await test.RunAsync();
    }

    private static async Task VerifyArdalisCodeFixAsync(
        string testCode,
        string fixedCode,
        bool includeEricksonLopezMock = true,
        params DiagnosticResult[] expected)
    {
        var test = new CSharpCodeFixTest<ArdalisMigrationAnalyzer, ArdalisMigrationCodeFixProvider, DefaultVerifier>
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CompilerDiagnostics = CompilerDiagnostics.None
        };

        test.TestState.Sources.Add(ArdalisMock);
        test.FixedState.Sources.Add(ArdalisMock);
        if (includeEricksonLopezMock)
        {
            test.TestState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
            test.FixedState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        }

        test.ExpectedDiagnostics.AddRange(expected);
        await test.RunAsync();
    }

    [Fact]
    public void SpecificationDiagnosticDescriptors_Spec012AndSpec013_VerifyAllTextFields()
    {
        var d12 = SpecificationDiagnosticDescriptors.SpecificationInBooleanContext;
        d12.Title.ToString().Should().NotBeNullOrWhiteSpace();
        d12.MessageFormat.ToString().Should().Contain("{0}");
        d12.Description.ToString().Should().Contain("operator").And.Contain("dead code");
        d12.HelpLinkUri.Should().EndWith("spec012.md");

        var d13 = SpecificationDiagnosticDescriptors.UnparenthesizedBitwiseSpecificationComposition;
        d13.Title.ToString().Should().NotBeNullOrWhiteSpace();
        d13.MessageFormat.ToString().Should().Contain("&").And.Contain("|");
        d13.Description.ToString().Should().Contain("precedence").And.Contain("unambiguous");
        d13.HelpLinkUri.Should().EndWith("spec013.md");
    }

    [Fact]
    public async Task AnalyzerExtensions_InterfaceImplementersAndQuerySpecScope_KillAllMutants()
    {
        // Direct ISpecification<T> and IExpressionSpecification<T> implementers resolve through
        // ImplementsSpecificationInterface() in IsSatisfiedByInExpressionAnalyzer.
        var ifaceCode = """
            public interface IPlain { bool IsSatisfiedBy(string x); }
            public sealed class NonSpec : IPlain { public bool IsSatisfiedBy(string x) => true; }
            public sealed class DirectISpec : ISpecification { public bool IsSatisfiedBy(string x) => true; }
            public sealed class TypedISpec : ISpecification<string>
            {
                public bool IsSatisfiedBy(string entity) => true;
            }
            public sealed class ExprISpec : IExpressionSpecification<string>
            {
                public bool IsSatisfiedBy(string entity) => true;
                public Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class DirectSubSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class CallerSpec : Specification<string>
            {
                private readonly NonSpec _non = new();
                private readonly DirectISpec _direct = new();
                private readonly TypedISpec _typed = new();
                private readonly ExprISpec _expr = new();
                private readonly DirectSubSpec _sub = new();
                private readonly Specification<string> _baseSpec = null!;

                public override Expression<Func<string, bool>> BuildExpression() =>
                    x => _non.IsSatisfiedBy(x) && _direct.IsSatisfiedBy(x) &&
                         {|#0:_typed.IsSatisfiedBy(x)|};

                public void CallExpr()
                {
                    _ = QuerySpec<string>.Empty.Where(x => {|#1:_expr.IsSatisfiedBy(x)|});
                    _ = Spec.For<string>(x => {|#2:_sub.IsSatisfiedBy(x)|});
                    _ = Spec.For<string>(x => {|#3:_baseSpec.IsSatisfiedBy(x)|});
                }
            }
            """;

        await VerifyWithExtrasAsync<IsSatisfiedByInExpressionAnalyzer>(
            ifaceCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(0).WithArguments("CallerSpec"),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(1).WithArguments("QuerySpec.Where"),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(2).WithArguments("Spec.For"),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(3).WithArguments("Spec.For"));

        // QuerySpec scope analysis: scalar terminals & all ordering/pagination methods & non-scalar consumption
        var unboundedCode = """
            public static class Repo
            {
                public static int Count(QuerySpec<string> s) => 0;
                public static int CountAsync(QuerySpec<string> s) => 0;
                public static int CountResultAsync(QuerySpec<string> s) => 0;
                public static int CountDocumentsAsync(QuerySpec<string> s) => 0;
                public static long LongCountAsync(QuerySpec<string> s) => 0;
                public static bool Any(QuerySpec<string> s) => false;
                public static bool AnyAsync(QuerySpec<string> s) => false;
                public static bool AnyResultAsync(QuerySpec<string> s) => false;
                public static string? FirstOrDefault(QuerySpec<string> s) => null;
                public static string? FirstOrDefaultAsync(QuerySpec<string> s) => null;
                public static string? FirstOrDefaultResultAsync(QuerySpec<string> s) => null;
                public static string? QueryFirstOrDefaultAsync(QuerySpec<string> s) => null;
                public static string? SingleOrDefault(QuerySpec<string> s) => null;
                public static string? SingleOrDefaultAsync(QuerySpec<string> s) => null;
                public static string? SingleOrDefaultResultAsync(QuerySpec<string> s) => null;
                public static string? QuerySingleOrDefaultAsync(QuerySpec<string> s) => null;
                public static void ListAsync(QuerySpec<string> s) { }
            }

            public static class QuerySpecExtensionExtras
            {
                public static QuerySpec<T> ResetOrderBy<T, TKey>(this QuerySpec<T> q, Expression<Func<T, TKey>> k) => q;
                public static QuerySpec<T> ResetOrderByDescending<T, TKey>(this QuerySpec<T> q, Expression<Func<T, TKey>> k) => q;
            }

            public class ScopeRunner
            {
                public QuerySpec<string> FieldSpec { get; set; } = QuerySpec<string>.Empty;

                public void BoundedViaScalarsAndPagination()
                {
                    var s1 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.Count(s1);
                    var s2 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.CountAsync(s2);
                    var s3 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.CountResultAsync(s3);
                    var s4 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.CountDocumentsAsync(s4);
                    var s5 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.LongCountAsync(s5);
                    var s6 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.Any(s6);
                    var s7 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.AnyAsync(s7);
                    var s8 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.AnyResultAsync(s8);
                    var s9 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.FirstOrDefault(s9);
                    var s10 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.FirstOrDefaultAsync(s10);
                    var s11 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.FirstOrDefaultResultAsync(s11);
                    var s12 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.QueryFirstOrDefaultAsync(s12);
                    var s13 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.SingleOrDefault(s13);
                    var s14 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.SingleOrDefaultAsync(s14);
                    var s15 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.SingleOrDefaultResultAsync(s15);
                    var s16 = QuerySpec<string>.Empty.Where(x => x != ""); _ = Repo.QuerySingleOrDefaultAsync(s16);

                    var p1 = QuerySpec<string>.Empty.SeekAfter("a");
                    var p2 = QuerySpec<string>.Empty.SeekBefore("a");
                    var p3 = QuerySpec<string>.Empty.WithCursor("c");
                    var p4 = QuerySpec<string>.Empty.OrderBy(x => x.Length); p4 = p4.Take(5);
                    var {|#0:both|} = QuerySpec<string>.Empty.Where(x => x != "");
                    _ = Repo.Count(both);
                    Repo.ListAsync(both);
                }

                public void OrderedAndReassignedAfter()
                {
                    var o1 = QuerySpec<string>.Empty.OrderByDescending(x => x.Length).Take(1);
                    var o2 = QuerySpec<string>.Empty.ThenBy(x => x.Length).Page(1, 2);
                    var o3 = QuerySpec<string>.Empty.ThenByDescending(x => x.Length).SeekAfter("a");
                    var o4 = QuerySpec<string>.Empty.ResetOrderBy(x => x.Length).SeekBefore("b");
                    var o5 = QuerySpec<string>.Empty.ResetOrderByDescending(x => x.Length).WithCursor("c");
                    var o6 = QuerySpec<string>.Empty.OrderBy(x => x.Length);
                    _ = Repo.AnyAsync(o6);

                    // Field is outside block scope; assignment before count still leaves unbounded var if not assigned to bounded
                    var {|#1:u1|} = QuerySpec<string>.Empty.OrderBy(x => x.Length);
                    var {|#2:u2|} = QuerySpec<string>.Empty.OrderByDescending(x => x.Length);
                    var {|#3:u3|} = QuerySpec<string>.Empty.ThenBy(x => x.Length);
                    var {|#4:u4|} = QuerySpec<string>.Empty.ThenByDescending(x => x.Length);
                    var {|#5:u5|} = QuerySpec<string>.Empty.ResetOrderBy(x => x.Length);
                    var {|#6:u6|} = QuerySpec<string>.Empty.ResetOrderByDescending(x => x.Length);
                    FieldSpec = QuerySpec<string>.Empty;
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<UnboundedQueryAnalyzer>(
            unboundedCode,
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(0).WithArguments("String"),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(1).WithArguments("String"),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(2).WithArguments("String"),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(3).WithArguments("String"),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(4).WithArguments("String"),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(5).WithArguments("String"),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(6).WithArguments("String"));

        // OrderingWithoutPaginationAnalyzer: SPEC005 enabled check for OrderByDescending / ThenBy / ThenByDescending / ResetOrderBy / ResetOrderByDescending + assignment in scope
        var orderingCode = """
            public static class ExtOrd
            {
                public static QuerySpec<T> ResetOrderBy<T, TKey>(this QuerySpec<T> q, Expression<Func<T, TKey>> k) => q;
                public static QuerySpec<T> ResetOrderByDescending<T, TKey>(this QuerySpec<T> q, Expression<Func<T, TKey>> k) => q;
            }
            public class OrdRunner
            {
                public void Run()
                {
                    var {|#0:o1|} = QuerySpec<string>.Empty.OrderByDescending(x => x.Length);
                    var {|#1:o2|} = QuerySpec<string>.Empty.ResetOrderBy(x => x.Length);
                    var {|#2:o3|} = QuerySpec<string>.Empty.ResetOrderByDescending(x => x.Length);
                    var {|#3:o4|} = QuerySpec<string>.Empty.ThenBy(x => x.Length);
                    var {|#4:o5|} = QuerySpec<string>.Empty.ThenByDescending(x => x.Length);
                    var {|#5:reassigned|} = QuerySpec<string>.Empty;
                    reassigned = reassigned.OrderBy(x => x.Length);
                    var ok1 = QuerySpec<string>.Empty.OrderBy(x => x.Length);
                    ok1 = ok1.Take(5);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<OrderingWithoutPaginationAnalyzer>(
            orderingCode,
            new DiagnosticResult("SPEC005", DiagnosticSeverity.Info).WithLocation(0).WithArguments("String"),
            new DiagnosticResult("SPEC005", DiagnosticSeverity.Info).WithLocation(1).WithArguments("String"),
            new DiagnosticResult("SPEC005", DiagnosticSeverity.Info).WithLocation(2).WithArguments("String"),
            new DiagnosticResult("SPEC005", DiagnosticSeverity.Info).WithLocation(3).WithArguments("String"),
            new DiagnosticResult("SPEC005", DiagnosticSeverity.Info).WithLocation(4).WithArguments("String"),
            new DiagnosticResult("SPEC005", DiagnosticSeverity.Info).WithLocation(5).WithArguments("String"));
    }

    [Fact]
    public async Task BooleanContextAndBitwisePrecedence_AllStatementsAndNullType_KillMutants()
    {
        var boolCode = """
            public sealed class MySpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public class Consumer
            {
                public void Use(MySpec spec, bool flag)
                {
                    if ({|#0:((spec))|}) { }
                    while ({|#1:spec|}) { break; }
                    do { break; } while ({|#2:spec|});
                    for (int i = 0; {|#3:spec|}; i++) { break; }
                    for (; ; ) { break; }
                    int v = {|#4:(spec)|} ? 1 : 2;
                    if (flag) { }
                    if (undefinedIdent) { }
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<BooleanContextSpecificationAnalyzer>(
            boolCode,
            new DiagnosticResult("SPEC012", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("MySpec"),
            new DiagnosticResult("SPEC012", DiagnosticSeverity.Warning).WithLocation(1).WithArguments("MySpec"),
            new DiagnosticResult("SPEC012", DiagnosticSeverity.Warning).WithLocation(2).WithArguments("MySpec"),
            new DiagnosticResult("SPEC012", DiagnosticSeverity.Warning).WithLocation(3).WithArguments("MySpec"),
            new DiagnosticResult("SPEC012", DiagnosticSeverity.Warning).WithLocation(4).WithArguments("MySpec"));

        var bitCode = """
            public abstract class OperatorSpec<T> : Specification<T>
            {
                public static OperatorSpec<T> operator &(OperatorSpec<T> left, OperatorSpec<T> right) => left;
                public static OperatorSpec<T> operator |(OperatorSpec<T> left, OperatorSpec<T> right) => left;
            }

            public sealed class S : OperatorSpec<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public class BitConsumer
            {
                public void Use(S a, S b, S c)
                {
                    _ = {|#0:a | b & c|};
                    _ = (a | b) & c;
                    _ = 1 | 2 & 3;
                    _ = undefA | undefB & undefC;
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<BitwisePrecedenceSpecificationAnalyzer>(
            bitCode,
            new DiagnosticResult("SPEC013", DiagnosticSeverity.Warning).WithLocation(0));
    }

    [Fact]
    public async Task PotentialClientSideEvaluation_AllSetsAndSkipsAndSpecInvocations_KillMutants()
    {
        var code = """
            public sealed class TransEntity
            {
                public string Name { get; set; } = "";
                public int Num { get; set; }
                public int? NullableNum { get; set; }
                public DateTime Dt { get; set; }
                public DateTimeOffset Dto { get; set; }
                public DateOnly DOnly { get; set; }
                public List<int> Items { get; set; } = new();
                public ICollection<int> Coll { get; set; } = new List<int>();
                public decimal Dec { get; set; }
            }

            public static class GlobalCustomHelper
            {
                public static bool Bad(string s) => true;
            }

            namespace Demo
            {
                public static class Helper
                {
                    public static bool BadNested(string s) => true;
                }
            }

            public sealed class AllTranslatableSpec : Specification<TransEntity>
            {
                private readonly IExpressionSpecification<TransEntity> _other = null!;
                public override Expression<Func<TransEntity, bool>> BuildExpression()
                {
                    string[] arr = new[] { "a", "b" };
                    return e =>
                        e.Name.Contains("a") && e.Name.StartsWith("a") && e.Name.EndsWith("a") &&
                        e.Name.ToLower() == "a" && e.Name.ToLowerInvariant() == "a" &&
                        e.Name.ToUpper() == "A" && e.Name.ToUpperInvariant() == "A" &&
                        e.Name.Trim() == "a" && e.Name.TrimStart() == "a" && e.Name.TrimEnd() == "a" &&
                        !string.IsNullOrEmpty(e.Name) && !string.IsNullOrWhiteSpace(e.Name) &&
                        e.Name.Substring(0, 1) == "a" && e.Name.Replace("a", "b") == "b" &&
                        e.Name.IndexOf("a") >= 0 && string.Compare(e.Name, "a") == 0 &&
                        e.Name.CompareTo("a") == 0 && e.Name.Equals("a") && string.Concat(e.Name, "x") == "ax" &&
                        Math.Abs(e.Num) >= 0 && Math.Ceiling(e.Dec) >= 0 && Math.Floor(e.Dec) >= 0 &&
                        Math.Round(e.Dec) >= 0 && Math.Pow(e.Num, 2) >= 0 && Math.Sqrt(e.Num) >= 0 &&
                        Math.Min(e.Num, 1) >= 0 && Math.Max(e.Num, 1) >= 0 && Math.Truncate(e.Dec) >= 0 &&
                        Math.Acos(0.5) >= 0 && Math.Asin(0.5) >= 0 && Math.Atan(0.5) >= 0 && Math.Atan2(1, 1) >= 0 &&
                        Math.Cos(0.5) >= 0 && Math.Sin(0.5) >= 0 && Math.Tan(0.5) >= 0 &&
                        Math.Exp(1) >= 0 && Math.Log(2) >= 0 && Math.Log10(10) >= 0 && Math.Sign(e.Num) >= -1 &&
                        e.Dt.AddDays(1) > DateTime.MinValue && e.Dt.AddMonths(1) > DateTime.MinValue &&
                        e.Dt.AddYears(1) > DateTime.MinValue && e.Dt.AddHours(1) > DateTime.MinValue &&
                        e.Dt.AddMinutes(1) > DateTime.MinValue && e.Dt.AddSeconds(1) > DateTime.MinValue &&
                        e.Dt.AddMilliseconds(1) > DateTime.MinValue && e.Dt.Equals(DateTime.MinValue) &&
                        DateTime.Compare(e.Dt, DateTime.MinValue) >= 0 && e.Dt.CompareTo(DateTime.MinValue) >= 0 &&
                        e.Dto.AddDays(1) > DateTimeOffset.MinValue && e.DOnly.AddDays(1) > DateOnly.MinValue &&
                        Convert.ToBoolean(1) && Convert.ToByte(1) == 1 && Convert.ToDecimal(e.Num) > 0m &&
                        Convert.ToDouble(e.Num) > 0 && Convert.ToInt16(e.Num) > 0 && Convert.ToInt32(e.Num) > 0 &&
                        Convert.ToInt64(e.Num) > 0 && Convert.ToSingle(e.Num) > 0f && Convert.ToString(e.Num) == "1" &&
                        e.Items.Contains(1) && e.Coll.Contains(1) && arr.Contains(e.Name) &&
                        e.Items.Any() && e.Items.All(x => x > 0) && e.Items.Count() > 0 && e.Items.LongCount() > 0 &&
                        e.Items.Where(x => x > 0).Select(x => x).First() > 0 &&
                        e.Items.FirstOrDefault() >= 0 && e.Items.Single() >= 0 && e.Items.SingleOrDefault() >= 0 &&
                        e.Items.Min() >= 0 && e.Items.Max() >= 0 && e.Items.Sum() >= 0 && e.Items.Average() >= 0 &&
                        e.NullableNum.GetValueOrDefault() >= 0 && e.Num.Equals(1) &&
                        e.Num.CompareTo(1) == 0 && e.Num == 1 && e.Dec > 0m &&
                        Microsoft.EntityFrameworkCore.EF.Functions.Like(e.Name, "%a%") &&
                        Microsoft.EntityFrameworkCore.EF.Property<int>(e, "Id") > 0 &&
                        MemoryExtensions.Contains((ReadOnlySpan<string>)arr, e.Name) &&
                        e.Name.MatchesFullText("a") && e.Num.Between(1, 5) &&
                        e.Num.InRange(1, 5) && e.Num.ContainedByRange(1, 5) &&
                        MathF.Abs(1.0f) >= 0f && TimeOnly.MinValue.AddHours(1) >= TimeOnly.MinValue &&
                        ImmutableArray<int>.Empty.Contains(1) &&
                        new DateTime(2025, 1, 1) > DateTime.MinValue &&
                        _other.IsSatisfiedBy(e);
                }

                public bool BuildExpression(int dummy) => GlobalCustomHelper.Bad("x");
            }

            public class NotASpec
            {
                public Expression<Func<string, bool>> BuildExpression() => x => GlobalCustomHelper.Bad(x);
                public void Run(Expression<Func<string, bool>> prebuilt)
                {
                    var q = new[] { "a" }.AsQueryable().Where(x => GlobalCustomHelper.Bad(x));
                    Spec.Eval<string>(x => GlobalCustomHelper.Bad(x));
                    _ = Spec.For(prebuilt);
                    _ = Spec.FakeExpr<string>(null!);
                    _ = Spec.WithLambdaAndExpr<string>(() => GlobalCustomHelper.Bad("ok"), x => x.Length > 0);
                    _ = Spec.Guarded<string>(1, predicate: x => {|#0:Demo.Helper.BadNested(x)|});
                    _ = QuerySpec<string>.Empty.Where(x => {|#1:GlobalCustomHelper.Bad(x)|});
                    _ = Spec.For<string>(x => {|#2:MemoryExtensions.SequenceEqual<int>(new[] { 1 }, new[] { 1 })|});
                    _ = Spec.For<string>(x => {|#3:new List<int>().ClearAndCheck()|});
                    _ = Spec.For<string>(x => {|#6:string.IsInterned(x)|} != null);
                    _ = Spec.For<string>(x => {|#7:new CustomNullableBox().GetValueOrDefault()|});
                }
            }

            public struct CustomNullableBox
            {
                public bool GetValueOrDefault() => true;
            }

            public class CtorRunner
            {
                public CtorRunner()
                {
                    _ = QuerySpec<string>.Empty.Where(x => {|#4:GlobalCustomHelper.Bad(x)|});
                }
            }

            public sealed class BadInvokeInsideBuildExpr : Specification<TransEntity>
            {
                public override Expression<Func<TransEntity, bool>> BuildExpression()
                {
                    Expression<Func<TransEntity, bool>> inner = e => e.Num > 0;
                    _ = QuerySpec<TransEntity>.Empty.Where(e => {|#5:Demo.Helper.BadNested(e.Name)|});
                    return e => Expression.Invoke(inner, e) is not null;
                }
            }

            public static class ListExt
            {
                public static bool ClearAndCheck(this List<int> list) => true;
            }
            """;

        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(
            code,
            new[] { ExtendedSpecificationMocks, EfCoreMock },
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BadNested"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(1).WithArguments("Bad"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(2).WithArguments("SequenceEqual"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(3).WithArguments("ClearAndCheck"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(6).WithArguments("IsInterned"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(7).WithArguments("GetValueOrDefault"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(4).WithArguments("Bad"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(5).WithArguments("BadNested"));
    }

    [Fact]
    public async Task AsyncExpressionInvokeAndIsSatisfiedBy_SpecInvocationsAndNonTask_KillMutants()
    {
        // AsyncInExpressionAnalyzer: Spec.For, QuerySpec.Where, ValueTask.Result, Task.Wait(), GetAwaiter().GetResult(), plus non-Task .Result/.Wait()/.GetResult()
        var asyncCode = """
            namespace MyFakeTasks
            {
                public sealed class Task { public bool Result => true; public void Wait() { } }
            }

            namespace System.Runtime.CompilerServices
            {
                public sealed class OtherAwaiter { public bool GetResult() => true; }
            }

            public sealed class FakeResultBox
            {
                public bool Result => true;
                public void Wait() { }
                public FakeAwaiter GetAwaiter() => new();
                public MyFakeTasks.Task FakeTask => new();
                public System.Runtime.CompilerServices.OtherAwaiter OtherAwait => new();
            }

            public sealed class FakeAwaiter
            {
                public bool GetResult() => true;
            }

            public sealed class SafeBoxSpec : Specification<string>
            {
                private readonly FakeResultBox _box = new();
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    _box.Wait();
                    _ = _box.GetAwaiter().GetResult();
                    _box.FakeTask.Wait();
                    _ = _box.OtherAwait.GetResult();
                    return x => _box.Result && _box.FakeTask.Result;
                }
            }

            public class SpecCallConsumer
            {
                public void Run(Task<bool> t, ValueTask<bool> vt, Task nonGenTask, Func<string, Task<bool>> ft)
                {
                    _ = QuerySpec<string>.Empty.Where(x => ((Func<Task<bool>>)({|#0:async|} () => await ft(x))) != null);
                    _ = Spec.For<string>(x => {|#1:t.Result|});
                    _ = Spec.For<string>(x => {|#2:vt.Result|});
                    _ = QuerySpec<string>.Empty.Where(x => {|#3:t.GetAwaiter().GetResult()|});
                    _ = Spec.For<string>(x => WaitAndTrue(nonGenTask));
                    _ = Spec.For<string>(x => {|#4:vt.GetAwaiter().GetResult()|});
                }

                private static bool WaitAndTrue(Task t) { t.Wait(); return true; }
            }

            public sealed class WaitInsideSpec : Specification<string>
            {
                private readonly Task _t = Task.CompletedTask;
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    {|#5:_t.Wait()|};
                    return x => true;
                }
            }

            public sealed class NonGenTaskAwaiterSpec : Specification<string>
            {
                private readonly Task _t = Task.CompletedTask;
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    {|#6:_t.GetAwaiter().GetResult()|};
                    return x => true;
                }
            }
            """;

        await VerifyWithExtrasAsync<AsyncInExpressionAnalyzer>(
            asyncCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(5).WithArguments("WaitInsideSpec"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(6).WithArguments("NonGenTaskAwaiterSpec"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(0).WithArguments("QuerySpec.Where"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(1).WithArguments("Spec.For"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(2).WithArguments("Spec.For"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(3).WithArguments("QuerySpec.Where"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(4).WithArguments("Spec.For"));

        // ExpressionInvokeAnalyzer: QuerySpec.Where & captured delegate .Invoke(x) vs non-lambda helper inside BuildExpression
        var invokeCode = """
            public sealed class DirectCallInBuild : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    Func<bool> localFn = () => true;
                    _ = {|#4:localFn()|};
                    return x => x.Length > 0;
                }
            }

            public class InvokeConsumer
            {
                public void Run(Expression<Func<string, bool>> expr, Func<string, bool> fn)
                {
                    _ = QuerySpec<string>.Empty.Where(x => {|#0:Expression.Invoke(expr, Expression.Constant(x))|} != null);
                    _ = Spec.For<string>(x => {|#1:fn(x)|});
                    _ = Spec.For<string>(x => {|#2:fn.Invoke(x)|});
                    _ = Spec.For<Func<bool>>((p) => {|#3:p()|});
                    _ = Spec.For<string>((x) => new[] { 1 }.Any((int item) => item > 0));
                }
            }
            """;

        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(
            invokeCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(4).WithArguments("DirectCallInBuild"),
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(0).WithArguments("QuerySpec.Where"),
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(1).WithArguments("Spec.For"),
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(2).WithArguments("Spec.For"),
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(3).WithArguments("Spec.For"));

        // IsSatisfiedByInExpressionAnalyzer: Spec.For & QuerySpec.Where & ISpecification<T> & candidate overload
        var satCode = """
            public sealed class OverloadedSpec : ISpecification<string>
            {
                bool ISpecification<string>.IsSatisfiedBy(string entity) => true;
                public bool IsSatisfiedBy(IConvertible x) => true;
                public bool IsSatisfiedBy(IEnumerable<char> x) => true;
            }

            public sealed class AmbigInsideBuildSpec : Specification<string>
            {
                private readonly OverloadedSpec _o = new();
                public override Expression<Func<string, bool>> BuildExpression() => x => {|#1:_o.IsSatisfiedBy(x)|};
            }

            public class SatConsumer
            {
                public void Run(ISpecification<string> s)
                {
                    _ = QuerySpec<string>.Empty.Where(x => {|#0:s.IsSatisfiedBy(x)|});
                }
            }
            """;

        await VerifyWithExtrasAsync<IsSatisfiedByInExpressionAnalyzer>(
            satCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(1).WithArguments("AmbigInsideBuildSpec"),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(0).WithArguments("QuerySpec.Where"));
    }

    [Fact]
    public async Task InfrastructureInSpec_AllKnownTypesPrefixesSuffixesAndBareDomainNames_KillMutants()
    {
        var infraMocks = """
            namespace Microsoft.Extensions.Logging { public interface ILogger { } public sealed class LogLevel { } }
            namespace System.Data { public interface IDbConnection { } public abstract class DbConnection { } public interface IDbTransaction { } public abstract class DbTransaction { } public sealed class SqlDbType { } }
            namespace Microsoft.EntityFrameworkCore { public class DbContext { } public class CustomEfThing { } }
            namespace Microsoft.Extensions.DependencyInjection { public interface IServiceProvider { } public class DiHelper { } }
            namespace Microsoft.Extensions.Caching { public interface IMemoryCache { } public interface IDistributedCache { } public class MemBox { } }
            namespace Microsoft.Extensions.Http { public interface IHttpClientFactory { } public class HttpTag { } }
            namespace System.Net.Http { public class HttpClient { } public class HttpMethod { } }
            namespace MongoDB.Driver { public interface IMongoCollection { } public interface IMongoDatabase { } public interface IMongoClient { } public class DriverThing { } }
            namespace Dapper { public class SqlMapperThing { } }
            namespace Domain
            {
                public interface IAllowedFilter { }
                public sealed class AllowedCompoundValue { }
                public sealed class Client { }
                public sealed class Store { }
                public sealed class Context { }
                public sealed class Bus { }
                public interface ILogger { }
                public interface IServiceProvider { }
                public sealed class HttpClient { }
                public interface IHttpClientFactory { }
                public interface IDbConnection { }
                public sealed class DbConnection { }
                public interface IDbTransaction { }
                public sealed class DbTransaction { }
                public sealed class DbContext { }
                public interface IMongoCollection { }
                public interface IMongoDatabase { }
                public interface IMongoClient { }
                public interface IMemoryCache { }
                public interface IDistributedCache { }
                public interface IOrderRepository { }
                public interface IOrderService { }
                public interface IOrderContext { }
                public interface IOrderClient { }
                public interface IOrderManager { }
                public interface IOrderProvider { }
                public interface IOrderFactory { }
                public interface IOrderSender { }
                public interface IOrderDispatcher { }
                public interface IOrderBus { }
                public interface IOrderStore { }
                public interface IOrderCache { }
                public interface IOrderDao { }
                public interface IOrderGateway { }
                public sealed class OrderRepository { }
                public sealed class OrderService { }
                public sealed class OrderDbContext { }
                public sealed class OrderHttpClient { }
                public sealed class OrderApiClient { }
                public sealed class OrderGrpcClient { }
                public sealed class OrderManager { }
                public sealed class OrderProvider { }
                public sealed class OrderFactory { }
                public sealed class OrderSender { }
                public sealed class OrderDispatcher { }
                public sealed class OrderEventBus { }
                public sealed class OrderMessageBus { }
                public sealed class OrderCache { }
                public sealed class OrderDao { }
            }
            """;

        var code = """
            using Microsoft.Extensions.Logging;
            using Microsoft.EntityFrameworkCore;
            using System.Data;
            using System.Net.Http;
            using Microsoft.Extensions.Caching;
            using Microsoft.Extensions.Http;
            using MongoDB.Driver;
            using Domain;

            public sealed class ValidDomainSpec : Specification<string>
            {
                public ValidDomainSpec(int a, string b, IAllowedFilter okIface, AllowedCompoundValue okVal, Client c, Store s, Context ctx, Bus bus, UnknownErrType err) { }
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class NeutralNsKnownInfraSpec : Specification<string>
            {
                public NeutralNsKnownInfraSpec(
                    Domain.ILogger {|#49:k0|},
                    Domain.IServiceProvider {|#50:k1|},
                    Domain.HttpClient {|#51:k2|},
                    Domain.IHttpClientFactory {|#52:k3|},
                    Domain.IDbConnection {|#53:k4|},
                    Domain.DbConnection {|#54:k5|},
                    Domain.IDbTransaction {|#55:k6|},
                    Domain.DbTransaction {|#56:k7|},
                    Domain.DbContext {|#57:k8|},
                    Domain.IMongoCollection {|#58:k9|},
                    Domain.IMongoDatabase {|#59:k10|},
                    Domain.IMongoClient {|#60:k11|},
                    Domain.IMemoryCache {|#61:k12|},
                    Domain.IDistributedCache {|#62:k13|}) { }
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class InfraKnownTypesSpec : Specification<string>
            {
                public InfraKnownTypesSpec(
                    ILogger {|#0:p0|},
                    System.IServiceProvider {|#1:p1|},
                    HttpClient {|#2:p2|},
                    IHttpClientFactory {|#3:p3|},
                    IDbConnection {|#4:p4|},
                    DbConnection {|#5:p5|},
                    IDbTransaction {|#6:p6|},
                    DbTransaction {|#7:p7|},
                    DbContext {|#8:p8|},
                    IMongoCollection {|#9:p9|},
                    IMongoDatabase {|#10:p10|},
                    IMongoClient {|#11:p11|},
                    IMemoryCache {|#12:p12|},
                    IDistributedCache {|#13:p13|},
                    Microsoft.EntityFrameworkCore.CustomEfThing {|#14:p14|},
                    Microsoft.Extensions.DependencyInjection.DiHelper {|#15:p15|},
                    Microsoft.Extensions.Caching.MemBox {|#16:p16|},
                    Microsoft.Extensions.Http.HttpTag {|#17:p17|},
                    MongoDB.Driver.DriverThing {|#18:p18|},
                    Dapper.SqlMapperThing {|#19:p19|},
                    Microsoft.Extensions.Logging.LogLevel {|#63:p20|},
                    System.Data.SqlDbType {|#64:p21|},
                    System.Net.Http.HttpMethod {|#65:p22|}) { }
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class InfraInterfacesSpec : Specification<string>
            {
                public InfraInterfacesSpec(
                    IOrderRepository {|#20:i0|}, IOrderService {|#21:i1|}, IOrderContext {|#22:i2|}, IOrderClient {|#23:i3|},
                    IOrderManager {|#24:i4|}, IOrderProvider {|#25:i5|}, IOrderFactory {|#26:i6|}, IOrderSender {|#27:i7|},
                    IOrderDispatcher {|#28:i8|}, IOrderBus {|#29:i9|}, IOrderStore {|#30:i10|}, IOrderCache {|#31:i11|},
                    IOrderDao {|#32:i12|}, IOrderGateway {|#33:i13|}) { }
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class InfraConcretesSpec : Specification<string>
            {
                public InfraConcretesSpec(
                    OrderRepository {|#34:c0|}, OrderService {|#35:c1|}, OrderDbContext {|#36:c2|}, OrderHttpClient {|#37:c3|},
                    OrderApiClient {|#38:c4|}, OrderGrpcClient {|#39:c5|}, OrderManager {|#40:c6|}, OrderProvider {|#41:c7|},
                    OrderFactory {|#42:c8|}, OrderSender {|#43:c9|}, OrderDispatcher {|#44:c10|}, OrderEventBus {|#45:c11|},
                    OrderMessageBus {|#46:c12|}, OrderCache {|#47:c13|}, OrderDao {|#48:c14|}) { }
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """;

        var expected = Enumerable.Range(0, 66)
            .Select(i => new DiagnosticResult("SPEC008", DiagnosticSeverity.Warning).WithLocation(i))
            .ToArray();

        await VerifyWithExtrasAsync<InfrastructureInSpecAnalyzer>(code, new[] { infraMocks }, expected);
    }

    [Fact]
    public async Task SpecificationMutableState_AllCollectionsAndPrimaryCtorMutations_KillMutants()
    {
        var code = """
            using System.Collections.Concurrent;

            public sealed class AllMutableCollectionsSpec : Specification<string>
            {
                private readonly Dictionary<string, int> {|#0:_dict|} = new();
                private readonly HashSet<int> {|#1:_set|} = new();
                private readonly Queue<int> {|#2:_queue|} = new();
                private readonly Stack<int> {|#3:_stack|} = new();
                private readonly LinkedList<int> {|#4:_ll|} = new();
                private readonly SortedDictionary<int, int> {|#5:_sd|} = new();
                private readonly SortedList<int, int> {|#6:_sl|} = new();
                private readonly SortedSet<int> {|#7:_ss|} = new();
                private readonly ICollection<int> {|#8:_ic|} = new List<int>();
                private readonly IList<int> {|#9:_il|} = new List<int>();
                private readonly IDictionary<int, int> {|#10:_id|} = new Dictionary<int, int>();
                private readonly ISet<int> {|#11:_is|} = new HashSet<int>();
                private readonly ConcurrentDictionary<int, int> {|#12:_cd|} = new();
                private readonly ConcurrentBag<int> {|#13:_cb|} = new();
                private readonly ConcurrentQueue<int> {|#14:_cq|} = new();
                private readonly ConcurrentStack<int> {|#15:_cs|} = new();

                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            public sealed class PrimaryCtorMutableSpec(
                List<int> {|#16:items|},
                int {|#17:assigned|},
                int {|#18:preInc|},
                int {|#19:postDec|},
                int {|#20:byRef|},
                int cleanParam) : Specification<string>
            {
                public void Mutate()
                {
                    assigned = 5;
                    ++preInc;
                    postDec--;
                    TakeRef(ref byRef);
                }

                private static void TakeRef(ref int v) => v++;

                public override Expression<Func<string, bool>> BuildExpression() => x => x.Length > cleanParam + items.Count;
            }

            public sealed class PrimaryCtorNonSpec(List<int> items, int count)
            {
                public void Mutate() { count++; }
            }
            """;

        var expected = Enumerable.Range(0, 21)
            .Select(i => new DiagnosticResult("SPEC002", DiagnosticSeverity.Warning).WithLocation(i))
            .ToArray();

        await AnalyzerTestHelper.VerifyAnalyzerAsync<SpecificationMutableStateAnalyzer>(code, expected);
    }

    [Fact]
    public async Task DomainSpecificationLayer_AllSegmentsAndGlobalNamespace_KillMutants()
    {
        var code = """
            public sealed class GlobalSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            namespace MyApp.Infrastructure { public sealed class {|#0:S0|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.Persistence { public sealed class {|#1:S1|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.Repository { public sealed class {|#2:S2|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.Repositories { public sealed class {|#3:S3|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.EntityFramework { public sealed class {|#4:S4|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.EntityFrameworkCore { public sealed class {|#5:S5|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.EfCore { public sealed class {|#6:S6|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.SqlServer { public sealed class {|#7:S7|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.PostgreSql { public sealed class {|#8:S8|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.Dapper { public sealed class {|#9:S9|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.MongoDB { public sealed class {|#10:S10|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.Data { public sealed class {|#11:S11|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            namespace MyApp.DataAccess { public sealed class {|#12:S12|} : Specification<string> { public override Expression<Func<string, bool>> BuildExpression() => x => true; } }
            """;

        var expected = Enumerable.Range(0, 13)
            .Select(i => new DiagnosticResult("SPEC006", DiagnosticSeverity.Info).WithLocation(i))
            .ToArray();

        await AnalyzerTestHelper.VerifyAnalyzerAsync<DomainSpecificationLayerAnalyzer>(code, expected);
    }

    [Fact]
    public async Task ArdalisMigrationAndSealedCodeFixes_AllEdgeCases_KillMutants()
    {
        // 1. Multiple Query.Where calls with different lambda parameter names + extra identifier token (`prefix`) + non-spec generic interface base
        var multiWhereTest = """
            using Ardalis.Specification;

            public interface IExtra<T1, T2> { }

            public class {|#0:MultiWhereSpec|} : Specification<string>, IExtra<int, string>
            {
                private readonly string _p = "a";
                public MultiWhereSpec()
                {
                    Query.Where(a => a.Length > 0);
                    Query.Where((b) => b.Contains(_p) && b.StartsWith(b.Trim()));
                }
                public MultiWhereSpec(int unused) { }
            }
            """;

        var multiWhereFixed = """
            using EricksonLopez.Specification;

            public interface IExtra<T1, T2> { }

            public sealed class MultiWhereSpec : Specification<string>, IExtra<int, string>
            {
                private readonly string _p = "a";
                public MultiWhereSpec(int unused) { }
                protected override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => a => (a.Length > 0) && (a.Contains(_p) && a.StartsWith(a.Trim()));
            }
            """;

        await VerifyArdalisCodeFixAsync(
            multiWhereTest,
            multiWhereFixed,
            includeEricksonLopezMock: true,
            new DiagnosticResult("SPEC011", DiagnosticSeverity.Info).WithLocation(0).WithArguments("MultiWhereSpec"));

        // Verify AddSealedModifier behavior on abstract class (via Ardalis fixer), and partial-first + leading trivia (via Sealed fixer)
        var absArdalisTest = """
            using Ardalis.Specification;

            public abstract class {|#0:AbsC|} : Specification<string>
            {
            }
            """;
        var absArdalisFixed = """
            using EricksonLopez.Specification;

            public abstract class AbsC : Specification<string>
            {
            }
            """;
        await VerifyArdalisCodeFixAsync(
            absArdalisTest,
            absArdalisFixed,
            includeEricksonLopezMock: true,
            new DiagnosticResult("SPEC011", DiagnosticSeverity.Info).WithLocation(0).WithArguments("AbsC"));

        static async Task VerifySealedFixAsync(string testCode, string fixedCode, params DiagnosticResult[] expected)
        {
            var t = new CSharpCodeFixTest<SpecificationSealedAnalyzer, SpecificationSealedCodeFixProvider, DefaultVerifier>
            {
                TestCode = testCode,
                FixedCode = fixedCode,
                CompilerDiagnostics = CompilerDiagnostics.None
            };
            t.TestState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
            t.TestState.Sources.Add(AnalyzerTestHelper.UsingsMock);
            t.FixedState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
            t.FixedState.Sources.Add(AnalyzerTestHelper.UsingsMock);
            t.ExpectedDiagnostics.AddRange(expected);
            await t.RunAsync();
        }

        await VerifySealedFixAsync(
            """
            /*lead*/ class {|#0:BareC|} : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """,
            """
            /*lead*/ sealed class BareC : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """,
            new DiagnosticResult("SPEC001", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BareC"));

        await VerifySealedFixAsync(
            """
            /*p*/ partial class {|#0:PartC|} : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """,
            """
            /*p*/ sealed partial class PartC : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """,
            new DiagnosticResult("SPEC001", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("PartC"));

        // 2. Qualified base type Ardalis.Specification.Specification<T>, already has EricksonLopez.Specification using, parameterized ctor preserved
        var qualifiedAndExistingUsingTest = """
            using Ardalis.Specification;
            using EricksonLopez.Specification;

            public class QualSpec : Ardalis.Specification.Specification<string>
            {
                public QualSpec(string prefix)
                {
                    Query.Where(x => x.StartsWith(prefix));
                }
            }
            """;

        var qualProvider = new ArdalisMigrationCodeFixProvider();
        using (var ws = new AdhocWorkspace())
        {
            var proj = ws.AddProject("PQ", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            proj = proj.AddDocument("EricksonLopez.cs", AnalyzerTestHelper.SpecificationBaseMock).Project;
            var doc = proj.AddDocument("QualSpec.cs", qualifiedAndExistingUsingTest);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), "QualSpec");
            var actions = new List<CodeAction>();
            await qualProvider.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().ContainSingle();
            var ops = await actions[0].GetOperationsAsync(CancellationToken.None);
            var apply = ops.OfType<ApplyChangesOperation>().Single();
            var updatedDoc = apply.ChangedSolution.GetDocument(doc.Id)!;
            var updatedText = (await updatedDoc.GetTextAsync()).ToString();
            updatedText.Should().NotContain("using Ardalis.Specification;");
            updatedText.Should().Contain("using EricksonLopez.Specification;");
            updatedText.Should().Contain("public sealed class QualSpec");
            updatedText.Should().Contain("public QualSpec(string prefix)");
            updatedText.Should().Contain("BuildExpression() => x => x.StartsWith(prefix);");
        }

        // 3. Constructor with remaining statement + already has BuildExpression (must not duplicate BuildExpression)
        var existingBuildExprTest = """
            using Ardalis.Specification;

            public class {|#0:HasBuildSpec|} : Specification<string>
            {
                private readonly int _x;
                public HasBuildSpec()
                {
                    _x = 1;
                    Query.Where(x => x.Length > _x);
                }

                protected override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => true;
            }
            """;

        var existingBuildExprFixed = """
            using EricksonLopez.Specification;

            public sealed class HasBuildSpec : Specification<string>
            {
                private readonly int _x;
                public HasBuildSpec()
                {
                    _x = 1;
                }

                protected override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => true;
            }
            """;

        await VerifyArdalisCodeFixAsync(
            existingBuildExprTest,
            existingBuildExprFixed,
            includeEricksonLopezMock: true,
            new DiagnosticResult("SPEC011", DiagnosticSeverity.Info).WithLocation(0).WithArguments("HasBuildSpec"));

        // 4. Unsafe cases (multiple ctors with Query.Where, chained Include, non-ExpressionStatement) -> no code action registered
        var unsafeMultiCtor = """
            using Ardalis.Specification;
            public class TwoCtorSpec : Specification<string>
            {
                public TwoCtorSpec() { Query.Where(x => true); }
                public TwoCtorSpec(int n) { Query.Where(x => x.Length > n); }
            }
            """;

        var unsafeChained = """
            using Ardalis.Specification;
            public class ChainedSpec : Specification<string>
            {
                public ChainedSpec() { Query.Where(x => true).Include(x => x.Length); }
            }
            """;

        var unsafeExprStmt = """
            using Ardalis.Specification;
            public class AssignedSpec : Specification<string>
            {
                public AssignedSpec() { var b = Query.Where(x => true); }
            }
            """;

        var provider = new ArdalisMigrationCodeFixProvider();
        foreach (var (code, className) in new[] { (unsafeMultiCtor, "TwoCtorSpec"), (unsafeChained, "ChainedSpec"), (unsafeExprStmt, "AssignedSpec") })
        {
            var ws = new AdhocWorkspace();
            var proj = ws.AddProject("P", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            var doc = proj.AddDocument("Test.cs", code);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), className);
            var actions = new List<CodeAction>();
            await provider.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().BeEmpty();
        }

        // 5. Sealed code fix on class with NO modifiers (`class MySpec`) + FixAllProvider check
        var bareSealedTest = """
            class {|#0:BareSpec|} : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """;
        var bareSealedFixed = """
            sealed class BareSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }
            """;

        var sealedTest = new CSharpCodeFixTest<SpecificationSealedAnalyzer, SpecificationSealedCodeFixProvider, DefaultVerifier>
        {
            TestCode = bareSealedTest,
            FixedCode = bareSealedFixed,
            CompilerDiagnostics = CompilerDiagnostics.None
        };
        sealedTest.TestState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        sealedTest.TestState.Sources.Add(AnalyzerTestHelper.UsingsMock);
        sealedTest.FixedState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        sealedTest.FixedState.Sources.Add(AnalyzerTestHelper.UsingsMock);
        sealedTest.ExpectedDiagnostics.Add(new DiagnosticResult("SPEC001", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BareSpec"));
        await sealedTest.RunAsync();
    }

    [Fact]
    public async Task Analyzers_RemainingEdgeAndCodeFixPaths_KillAllMutants()
    {
        // 1. Ardalis migration edge paths: multi-class file (Decoy before target), using System before Ardalis,
        //    non-Query ctor invocation, multiple Where lambdas -> unsafe, Specification<T, TResult>, no-diag Adhoc code fix
        var multiClassWithUsingTest = """
            using System;
            using Ardalis.Specification;

            public class DecoyClass
            {
            }

            public class {|#0:SecondSpec|} : Specification<string>
            {
                private static void Touch() { }
                public SecondSpec()
                {
                    Touch();
                    Query.Where(x => x.Length > 0);
                }
            }
            """;
        var multiClassWithUsingFixed = """
            using System;
            using EricksonLopez.Specification;

            public class DecoyClass
            {
            }

            public sealed class SecondSpec : Specification<string>
            {
                private static void Touch() { }
                public SecondSpec()
                {
                    Touch();
                }
                protected override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => x.Length > 0;
            }
            """;
        await VerifyArdalisCodeFixAsync(
            multiClassWithUsingTest,
            multiClassWithUsingFixed,
            includeEricksonLopezMock: false,
            new DiagnosticResult("SPEC011", DiagnosticSeverity.Info).WithLocation(0).WithArguments("SecondSpec"));

        // Two Where lambdas -> unsafe (no code action) & Specification<T, TResult> (2 type args) & FixAllProvider check
        var twoWhereAndProjCode = """
            using Ardalis.Specification;

            public class TwoWhereSpec : Specification<string>
            {
                public TwoWhereSpec()
                {
                    Query.Where(x => x.Length > 0);
                    Query.Where(x => x != "");
                }
            }

            public class TwoArgSpec : Specification<string, int>
            {
                public TwoArgSpec()
                {
                    Query.Where(x => x.Length > 0);
                }
            }
            """;
        var ardalisProvider = new ArdalisMigrationCodeFixProvider();
        ardalisProvider.GetFixAllProvider().Should().NotBeNull();
        var sealedProvider = new SpecificationSealedCodeFixProvider();
        sealedProvider.GetFixAllProvider().Should().NotBeNull();

        using (var ws = new AdhocWorkspace())
        {
            var proj = ws.AddProject("P2", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            var doc = proj.AddDocument("Two.cs", twoWhereAndProjCode);
            var root = await doc.GetSyntaxRootAsync();
            var classes = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().ToList();

            var actionsTwoWhere = new List<CodeAction>();
            await ardalisProvider.RegisterCodeFixesAsync(new CodeFixContext(
                doc,
                Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, classes[0].Identifier.Span), "TwoWhereSpec"),
                (a, _) => actionsTwoWhere.Add(a),
                CancellationToken.None));
            actionsTwoWhere.Should().ContainSingle();
            var opsTwoWhere = await actionsTwoWhere[0].GetOperationsAsync(CancellationToken.None);
            var updatedTwoWhereText = (await opsTwoWhere.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetDocument(doc.Id)!.GetTextAsync()).ToString();
            updatedTwoWhereText.Should().Contain("&&");
            updatedTwoWhereText.Should().Contain("x.Length > 0");
            updatedTwoWhereText.Should().Contain("x != \"\"");

            var actionsTwoArg = new List<CodeAction>();
            await ardalisProvider.RegisterCodeFixesAsync(new CodeFixContext(
                doc,
                Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, classes[1].Identifier.Span), "TwoArgSpec"),
                (a, _) => actionsTwoArg.Add(a),
                CancellationToken.None));
            actionsTwoArg.Should().ContainSingle();
            var ops = await actionsTwoArg[0].GetOperationsAsync(CancellationToken.None);
            var updatedDoc = ops.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetDocument(doc.Id)!;
            var updatedText = (await updatedDoc.GetTextAsync()).ToString();
            updatedText.Should().Contain("public sealed class TwoArgSpec : Specification<string, int>");
        }

        // 2. DomainSpecificationLayerAnalyzer: global-namespace class & partial specification inside Infrastructure namespace
        var domainCode = """
            public sealed class GlobalValidSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression() => x => true;
            }

            namespace MyApp.Infrastructure.Specifications
            {
                public sealed partial class {|#0:PartialDomainSpec|} : Specification<string>
                {
                }

                public sealed partial class PartialDomainSpec
                {
                    public override Expression<Func<string, bool>> BuildExpression() => x => true;
                }
            }
            """;
        await VerifyWithExtrasAsync<DomainSpecificationLayerAnalyzer>(
            domainCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC006", DiagnosticSeverity.Info).WithLocation(0).WithArguments("PartialDomainSpec", "MyApp.Infrastructure.Specifications"));

        // 3. SpecificationMutableStateAnalyzer: array field + primary ctor mutable array/collection param
        var mutableCode = """
            public sealed class ArrayAndPrimarySpec(List<int> {|#0:items|}, int[] {|#1:rawArr|}) : Specification<string>
            {
                private readonly int[] {|#2:_arrField|} = rawArr;
                private readonly ImmutableArray<int> _safeImm = ImmutableArray<int>.Empty;
                public override Expression<Func<string, bool>> BuildExpression() => x => _arrField.Length > 0 && _safeImm.Length >= 0;
            }
            """;
        await VerifyWithExtrasAsync<SpecificationMutableStateAnalyzer>(
            mutableCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC002", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("items", "ArrayAndPrimarySpec"),
            new DiagnosticResult("SPEC002", DiagnosticSeverity.Warning).WithLocation(1).WithArguments("rawArr", "ArrayAndPrimarySpec"),
            new DiagnosticResult("SPEC002", DiagnosticSeverity.Warning).WithLocation(2).WithArguments("_arrField", "ArrayAndPrimarySpec"));

        // 4. InfrastructureInSpecAnalyzer & PotentialClientSideEvaluationAnalyzer: ctor params (primitive/struct/global/Dapper.Sub) & global helper
        var infraAndClientCode = """
            public static class GlobalHelper
            {
                public static bool Check(string s) => s.Length > 0;
            }

            public readonly struct MoneyVal
            {
                public int Amount { get; }
                public MoneyVal(int amount) => Amount = amount;
                public static MoneyVal operator +(MoneyVal a, MoneyVal b) => new(a.Amount + b.Amount);
            }

            public sealed class HasPrimitivesSpec : Specification<MoneyVal>
            {
                public HasPrimitivesSpec(int count, string tag, MoneyVal val, Dapper.Custom.SqlHelper {|#0:helper|})
                {
                    _ = count;
                    _ = tag;
                    _ = val;
                    _ = helper;
                }

                public override Expression<Func<MoneyVal, bool>> BuildExpression()
                    => m => (m + new MoneyVal(1)).Amount > 0 && GlobalHelper.Check("x");
            }

            namespace Dapper.Custom
            {
                public class SqlHelper { }
            }
            """;
        await VerifyWithExtrasAsync<InfrastructureInSpecAnalyzer>(
            infraAndClientCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC008", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("helper", "SqlHelper", "HasPrimitivesSpec"));

        var globalClientCode = """
            public static class GlobalHelper
            {
                public static bool Check(string s) => s.Length > 0;
            }

            public readonly struct MoneyVal
            {
                public int Amount { get; }
                public MoneyVal(int amount) => Amount = amount;
                public static MoneyVal operator +(MoneyVal a, MoneyVal b) => new(a.Amount + b.Amount);
            }

            public sealed class GlobalHelperSpec : Specification<MoneyVal>
            {
                public override Expression<Func<MoneyVal, bool>> BuildExpression()
                    => m => (m + new MoneyVal(1)).Amount > 0 && {|#0:GlobalHelper.Check("x")|};
            }
            """;
        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(
            globalClientCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Check"));

        // 5. ExpressionInvokeAnalyzer: non-delegate .Invoke(x) outside lambda in BuildExpression must NOT trigger SPEC003; delegate inside lambda DOES
        var invokeNonDelegateCode = """
            public sealed class NonDelegateTarget
            {
                public bool Invoke(string s) => s.Length > 0;
            }

            public sealed class SafeInvokeInBuildSpec : Specification<string>
            {
                private readonly NonDelegateTarget _target = new();
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    _ = _target.Invoke("ok");
                    return x => x.Length > 0;
                }
            }
            """;
        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(
            invokeNonDelegateCode,
            new[] { ExtendedSpecificationMocks });
    }

    [Fact]
    public async Task Analyzers_GeneratedCode_SuppressesAllDiagnostics()
    {
        var generatedCode = """
            // <auto-generated/>
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Linq.Expressions;
            using System.Threading.Tasks;
            using EricksonLopez.Specification;

            namespace Domain.Specifications
            {
                public class EfDbContext { }
                public sealed class DomainEntity
                {
                    public int Id { get; set; }
                }

                public class UnsealedGenSpec : Specification<DomainEntity>
                {
                    private int _mutableCount;
                    private readonly EfDbContext _db;

                    public UnsealedGenSpec(EfDbContext db) => _db = db;

                    public override Expression<Func<DomainEntity, bool>> BuildExpression()
                    {
                        Func<int, bool> fn = x => x > _mutableCount;
                        return e => fn(e.Id) && GlobalGenHelper.Compute(e.Id) > 0 && new UnsealedGenSpec(_db).IsSatisfiedBy(e);
                    }

                    public async void RunAsync()
                    {
                        _ = Spec.For<DomainEntity>(async e => await Task.FromResult(e.Id > 0));
                    }

                    public void UseQuery()
                    {
                        _mutableCount++;
                        var a = new UnsealedGenSpec(_db);
                        var b = new UnsealedGenSpec(_db);
                        var c = a & b | a;
                        if (a) { }
                        var q = QuerySpec<DomainEntity>.Empty.Where(e => e.Id > 0).OrderBy(e => e.Id);
                    }
                }
            }

            public static class GlobalGenHelper
            {
                public static int Compute(int x) => x;
            }
            """;

        var generatedArdalisCode = """
            // <auto-generated/>
            using Ardalis.Specification;

            namespace GenApp
            {
                public class GenArdalisSpec : Ardalis.Specification.Specification<int>
                {
                    public GenArdalisSpec()
                    {
                        Query.Where(x => x > 0);
                    }
                }
            }
            """;

        await VerifyWithExtrasAsync<AsyncInExpressionAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<BitwisePrecedenceSpecificationAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<BooleanContextSpecificationAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<DomainSpecificationLayerAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<InfrastructureInSpecAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<IsSatisfiedByInExpressionAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<OrderingWithoutPaginationAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<SpecificationMutableStateAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<SpecificationSealedAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<UnboundedQueryAnalyzer>(generatedCode, new[] { ExtendedSpecificationMocks });

        var ardalisGenTest = new CSharpAnalyzerTest<ArdalisMigrationAnalyzer, DefaultVerifier>
        {
            TestCode = generatedArdalisCode,
            CompilerDiagnostics = CompilerDiagnostics.None,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80
        };
        ardalisGenTest.TestState.Sources.Add(ArdalisMock);
        await ardalisGenTest.RunAsync();
    }

    [Fact]
    public async Task Analyzers_CodeFixAndExtensionEdges_KillRemainingMutants()
    {
        // 1. SpecificationSealedCodeFixProvider: multi-modifier non-partial nested class puts sealed at end (kills partialIndex = +1)
        var sealedCodeFixTest = new CSharpCodeFixTest<SpecificationSealedAnalyzer, SpecificationSealedCodeFixProvider, DefaultVerifier>
        {
            TestCode = """
                using EricksonLopez.Specification;

                public class OuterHolder
                {
                    public class NestedSpec { }
                }

                public sealed class DerivedHolder : OuterHolder
                {
                    public new class {|#0:NestedSpec|} : Specification<int> { }
                }
                """,
            FixedCode = """
                using EricksonLopez.Specification;

                public class OuterHolder
                {
                    public class NestedSpec { }
                }

                public sealed class DerivedHolder : OuterHolder
                {
                    public new sealed class NestedSpec : Specification<int> { }
                }
                """,
            CompilerDiagnostics = CompilerDiagnostics.None,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80
        };
        sealedCodeFixTest.TestState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        sealedCodeFixTest.FixedState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        sealedCodeFixTest.ExpectedDiagnostics.Add(
            new DiagnosticResult("SPEC001", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("NestedSpec"));
        await sealedCodeFixTest.RunAsync();

        // 3. ArdalisMigrationCodeFixProvider: QualifiedName base, 2 constructors (one with Query.Where + helper, one helper-only), both usings present, 2 Query.Where lambdas
        var ardalisTestCode = """
            using System;
            using Ardalis.Specification;
            using EricksonLopez.Specification;

            public sealed class OrderItem { public int Id { get; set; } }
            public interface IAltMarker<A, B> { }

            public class QualifiedMultiCtorSpec : IAltMarker<int, string>, Ardalis.Specification.Specification<OrderItem>
            {
                public QualifiedMultiCtorSpec()
                {
                    Helper();
                    Query.Where(x => x.Id > 0);
                    Query.Where((OrderItem y) => y.Id < 10);
                }

                public QualifiedMultiCtorSpec(int unused)
                {
                    Helper();
                }

                private static void Helper() { }
            }
            """;
        var ardalisProvider = new ArdalisMigrationCodeFixProvider();
        using (var ws = new AdhocWorkspace())
        {
            var proj = ws.AddProject("PQ2", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            proj = proj.AddDocument("EricksonLopez.cs", AnalyzerTestHelper.SpecificationBaseMock).Project;
            var doc = proj.AddDocument("QualifiedMultiCtorSpec.cs", ardalisTestCode);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), "QualifiedMultiCtorSpec");
            var actions = new List<CodeAction>();
            await ardalisProvider.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().ContainSingle();
            var ops = await actions[0].GetOperationsAsync(CancellationToken.None);
            var apply = ops.OfType<ApplyChangesOperation>().Single();
            var updatedText = (await apply.ChangedSolution.GetDocument(doc.Id)!.GetTextAsync()).ToString();
            updatedText.Should().NotContain("using Ardalis.Specification;");
            updatedText.Should().Contain("using EricksonLopez.Specification;");
            updatedText.Should().Contain("public sealed class QualifiedMultiCtorSpec");
            updatedText.Should().Contain("x => (x.Id > 0) && (x.Id < 10)");

            // Empty parameterless ctor with no Query.Where lambdas must NOT be removed (kills whereLambdas.Count >= 0)
            var keepEmptyCtorCode = """
                using Ardalis.Specification;

                public sealed class DummyEntity { public int Id { get; set; } }
                public class KeepEmptyCtorSpec : Specification<DummyEntity>
                {
                    public KeepEmptyCtorSpec() { }
                }
                """;
            var docEmpty = proj.AddDocument("KeepEmptyCtorSpec.cs", keepEmptyCtorCode);
            var rootEmpty = await docEmpty.GetSyntaxRootAsync();
            var spanEmpty = rootEmpty!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diagEmpty = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(rootEmpty.SyntaxTree, spanEmpty), "KeepEmptyCtorSpec");
            var actionsEmpty = new List<CodeAction>();
            await ardalisProvider.RegisterCodeFixesAsync(new CodeFixContext(docEmpty, diagEmpty, (a, _) => actionsEmpty.Add(a), CancellationToken.None));
            actionsEmpty.Should().ContainSingle();
            var opsEmpty = await actionsEmpty[0].GetOperationsAsync(CancellationToken.None);
            var applyEmpty = opsEmpty.OfType<ApplyChangesOperation>().Single();
            var updatedEmpty = (await applyEmpty.ChangedSolution.GetDocument(docEmpty.Id)!.GetTextAsync()).ToString();
            updatedEmpty.Should().Contain("public KeepEmptyCtorSpec()");
        }

        // 4. PotentialClientSideEvaluationAnalyzer: Constructor (DateTime), MemoryExtensions.Contains, List.Contains, ImmutableArray.Contains, Nullable.GetValueOrDefault, CompareTo
        var clientSideAllowedCode = """
            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq.Expressions;
            using EricksonLopez.Specification;

            public sealed class OrderRow
            {
                public int Id { get; set; }
                public int? Optional { get; set; }
                public string Code { get; set; } = string.Empty;
                public DateTime CreatedAt { get; set; }
            }

            public sealed class AllowedClientMethodsSpec : Specification<OrderRow>
            {
                private static readonly int[] Ids = [1, 2];
                public override Expression<Func<OrderRow, bool>> BuildExpression()
                {
                    var list = new List<int> { 1, 2 };
                    var imm = ImmutableArray.Create(1, 2);
                    return o =>
                        o.CreatedAt == new DateTime(2026, 1, 1) &&
                        MemoryExtensions.Contains((ReadOnlySpan<int>)Ids, o.Id) &&
                        list.Contains(o.Id) &&
                        imm.Contains(o.Id) &&
                        o.Optional.GetValueOrDefault() > 0 &&
                        o.Id.CompareTo(0) > 0;
                }
            }
            """;
        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(
            clientSideAllowedCode,
            new[] { ExtendedSpecificationMocks });

        // 5. InfrastructureInSpecAnalyzer: IServiceProvider, IMemoryCache, IDistributedCache + plain primitive/domain struct safe params
        var infraExtraCode = """
            using System;
            using EricksonLopez.Specification;

            public interface IServiceProvider { }
            public interface IMemoryCache { }
            public interface IDistributedCache { }
            public readonly struct DomainAmount { public int Value => 1; }

            public sealed class MultiInfraCtorSpec : Specification<int>
            {
                public MultiInfraCtorSpec(
                    IServiceProvider {|#0:sp|},
                    IMemoryCache {|#1:mem|},
                    IDistributedCache {|#2:dist|},
                    int plainCount,
                    DomainAmount amt)
                {
                }
            }
            """;
        await VerifyWithExtrasAsync<InfrastructureInSpecAnalyzer>(
            infraExtraCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC008", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("sp", "IServiceProvider", "MultiInfraCtorSpec"),
            new DiagnosticResult("SPEC008", DiagnosticSeverity.Warning).WithLocation(1).WithArguments("mem", "IMemoryCache", "MultiInfraCtorSpec"),
            new DiagnosticResult("SPEC008", DiagnosticSeverity.Warning).WithLocation(2).WithArguments("dist", "IDistributedCache", "MultiInfraCtorSpec"));

        // 6. SpecificationMutableStateAnalyzer: primary constructor generic type param T (ITypeParameterSymbol) + mutated int param
        var primaryMutableCode = """
            using System.Linq.Expressions;
            using EricksonLopez.Specification;

            public sealed class PrimGenericSpec<T>(T tag, int {|#0:counter|}) : Specification<int>
            {
                public T Tag => tag;
                public void Touch() => counter++;
                public override Expression<Func<int, bool>> BuildExpression() => x => x > 0;
            }
            """;
        await VerifyWithExtrasAsync<SpecificationMutableStateAnalyzer>(
            primaryMutableCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC002", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("counter", "PrimGenericSpec"));

        // 7. ExpressionInvokeAnalyzer: delegate invocation outside any lambda (lambdaParameters.Count == 0) must NOT report SPEC003
        //    + AnalyzerExtensions: Spec.Eval / Spec.FakeExpr / OtherNs.Spec.For + uninitialized QuerySpec assigned & paginated
        var nonLambdaAndQueryEdgesCode = """
            using System;
            using EricksonLopez.Specification;

            namespace OtherNs
            {
                public static class Spec
                {
                    public static void For<T>(System.Linq.Expressions.Expression<Func<T, bool>> p) { }
                }
            }

            public static class EdgesRunner
            {
                public static void Run()
                {
                    Func<int, bool> del = x => x > 0;
                    _ = del(5);
                    _ = del.Invoke(5);

                    Spec.Eval<int>(x => del(x));
                    Spec.FakeExpr<int>(new EricksonLopez.Specification.MyFakeExpr.Expression<Func<int, bool>>());
                    OtherNs.Spec.For<int>(x => del(x));

                    QuerySpec<int> q;
                    q = QuerySpec<int>.Empty.Where(x => x > 0).OrderBy(x => x).Take(10);
                    _ = q;
                }
            }
            """;
        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(
            nonLambdaAndQueryEdgesCode,
            new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<UnboundedQueryAnalyzer>(
            nonLambdaAndQueryEdgesCode,
            new[] { ExtendedSpecificationMocks });
        await VerifyWithExtrasAsync<OrderingWithoutPaginationAnalyzer>(
            nonLambdaAndQueryEdgesCode,
            new[] { ExtendedSpecificationMocks });

        // 8. Final precision kills:
        //    - InfrastructureInSpec: Enum name ending in Service (L127) & sub-namespace prefix Microsoft.EntityFrameworkCoreExtra (L143) must NOT trigger SPEC008
        var infraNsAndEnumCode = """
            using EricksonLopez.Specification;

            namespace Microsoft.EntityFrameworkCoreExtra
            {
                public interface IFakeExtra { }
            }

            public enum OrderService { Fast = 1 }

            public sealed class SafeEnumAndExtraNsSpec : Specification<int>
            {
                public SafeEnumAndExtraNsSpec(OrderService mode, Microsoft.EntityFrameworkCoreExtra.IFakeExtra extra) { }
            }
            """;
        await VerifyWithExtrasAsync<InfrastructureInSpecAnalyzer>(
            infraNsAndEnumCode,
            new[] { ExtendedSpecificationMocks });

        //    - PotentialClientSideEvaluation: IndexOf/Concat/DateTime.Compare/DateTime.Equals safe (L33, L48), System.Guid.NewGuid() triggers SPEC007 (L216),
        //      double untranslatable calls in BuildExpression (L89) & Spec.For (L115) emit only 1 diagnostic each, Spec.Search 3 args (L108)
        //      and Spec.For inside BuildExpression does not double-report (L85), non-BuildExpression method with Guid.NewGuid is ignored (L72)
        var clientSidePrecisionCode = """
            using System;
            using System.Linq.Expressions;
            using EricksonLopez.Specification;

            public sealed class ClientRow
            {
                public int Id { get; set; }
                public string Name { get; set; } = string.Empty;
                public string Code { get; set; } = string.Empty;
                public DateTime CreatedAt { get; set; }
            }

            public sealed class AllowedExtraMethodsSpec : Specification<ClientRow>
            {
                public override Expression<Func<ClientRow, bool>> BuildExpression()
                    => r =>
                        r.Code.IndexOf("A") >= 0 &&
                        string.Concat(r.Code, "X") == "AX" &&
                        DateTime.Compare(r.CreatedAt, r.CreatedAt) == 0 &&
                        r.CreatedAt.Equals(r.CreatedAt);

                public Guid HelperOutsideBuild() => Guid.NewGuid();
            }

            public sealed class MultiBadInBuildSpec : Specification<ClientRow>
            {
                public override Expression<Func<ClientRow, bool>> BuildExpression()
                    => r => r.CreatedAt == r.CreatedAt && {|#0:Guid.NewGuid()|} == Guid.Empty && r.Code == BadHelper().ToString();

                private static int BadHelper() => 1;
            }

            public sealed class InnerSpecForInsideBuildSpec : Specification<ClientRow>
            {
                public override Expression<Func<ClientRow, bool>> BuildExpression()
                {
                    _ = Spec.For<ClientRow>(r => r.CreatedAt == r.CreatedAt && {|#1:Guid.NewGuid()|} == Guid.Empty);
                    return r => r.Id > 0;
                }
            }

            public static class MultiBadInvocationRunner
            {
                public static void Run()
                {
                    _ = Spec.For<ClientRow>(r => r.CreatedAt == r.CreatedAt && {|#2:Guid.NewGuid()|} == Guid.Empty && r.Code == HelperCall());
                    _ = Spec.Search<ClientRow>("a", r => r.Name, r => r.Code, r => r.Code);
                }

                private static string HelperCall() => "x";
            }
            """;
        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(
            clientSidePrecisionCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("NewGuid"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(1).WithArguments("NewGuid"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(2).WithArguments("NewGuid"));

        //    - Early return single-diagnostic + non-BuildExpression guard for ExpressionInvoke, IsSatisfiedBy, AsyncInExpression
        var doubleInvokeCode = """
            using System;
            using System.Linq.Expressions;
            using EricksonLopez.Specification;

            public sealed class DoubleInvokeSpec : Specification<int>
            {
                public void OutsideBuild()
                {
                    Func<int, bool> del = x => x > 0;
                    _ = del(1);
                }

                public override Expression<Func<int, bool>> BuildExpression()
                {
                    Func<int, bool> del = x => x > 0;
                    _ = {|#0:del(1)|};
                    _ = del(2);
                    return x => x > 0;
                }

                public static void Invocations()
                {
                    Func<int, bool> del = x => x > 0;
                    _ = Spec.For<int>(x => {|#1:del(x)|} && del(x + 1));
                }
            }
            """;
        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(
            doubleInvokeCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(0).WithArguments("DoubleInvokeSpec"),
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(1).WithArguments("Spec.For"));

        var doubleSatisfiedCode = """
            using System;
            using System.Linq.Expressions;
            using EricksonLopez.Specification;

            public sealed class DoubleSatisfiedSpec : Specification<int>
            {
                private readonly Specification<int> _other = Spec.For<int>(x => x > 0);

                public void OutsideBuild() => _ = _other.IsSatisfiedBy(1);

                public override Expression<Func<int, bool>> BuildExpression()
                    => x => {|#0:_other.IsSatisfiedBy(x)|} && _other.IsSatisfiedBy(x + 1);

                public static void Invocations()
                {
                    var other = Spec.For<int>(x => x > 0);
                    _ = Spec.For<int>(x => {|#1:other.IsSatisfiedBy(x)|} && other.IsSatisfiedBy(x + 1));
                }
            }
            """;
        await VerifyWithExtrasAsync<IsSatisfiedByInExpressionAnalyzer>(
            doubleSatisfiedCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(0).WithArguments("DoubleSatisfiedSpec"),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(1).WithArguments("Spec.For"));

        var doubleAsyncCode = """
            using System;
            using System.Linq.Expressions;
            using System.Threading.Tasks;
            using EricksonLopez.Specification;

            public sealed class DoubleAsyncSpec : Specification<int>
            {
                public void OutsideBuild()
                {
                    Func<int, Task<bool>> afn = async x => await Task.FromResult(x > 0);
                    _ = afn;
                }

                public override Expression<Func<int, bool>> BuildExpression()
                {
                    _ = {|#0:async|} () => await Task.FromResult(true);
                    _ = async () => await Task.FromResult(false);
                    return x => x > 0;
                }

                public static void Invocations()
                {
                    _ = Spec.For<int>(x => ((Func<Task<bool>>)(async () => await Task.FromResult(true)))().Result && ((Func<Task<bool>>)(async () => await Task.FromResult(false)))().Result);
                }
            }
            """;
        await VerifyWithExtrasAsync<AsyncInExpressionAnalyzer>(
            doubleAsyncCode,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithLocation(0).WithArguments("DoubleAsyncSpec"),
            new DiagnosticResult("SPEC009", DiagnosticSeverity.Error).WithSpan(23, 32, 23, 102).WithArguments("Spec.For"));

        //    - ArdalisMigrationCodeFixProvider: chained Query.Where(...).Include(...) skips codefix cleanly (kills L105)
        var chainedArdalisCode = """
            using Ardalis.Specification;

            public sealed class ChainedEntity { public int Id { get; set; } }
            public class ChainedWhereIncludeSpec : Specification<ChainedEntity>
            {
                public ChainedWhereIncludeSpec()
                {
                    Query.Where(x => x.Id > 0).Include(x => x.Id);
                }
            }
            """;
        var chainedProvider = new ArdalisMigrationCodeFixProvider();
        using (var wsChained = new AdhocWorkspace())
        {
            var proj = wsChained.AddProject("PQChained", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            var doc = proj.AddDocument("Chained.cs", chainedArdalisCode);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), "ChainedWhereIncludeSpec");
            var actions = new List<CodeAction>();
            await chainedProvider.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Analyzers_RemainingEdgesAndGuards_KillMutants()
    {
        // 1. DomainSpecificationLayerAnalyzer: global namespace class is ignored safely (kills L54/56)
        const string globalDomainSpec = """
            public sealed class GlobalEntity { public int Id { get; set; } }
            public sealed class GlobalNsSpec : Specification<GlobalEntity>
            {
                public override Expression<Func<GlobalEntity, bool>> BuildExpression() => e => e.Id > 0;
            }
            """;
        await VerifyWithExtrasAsync<DomainSpecificationLayerAnalyzer>(globalDomainSpec, Array.Empty<string>());

        // 2. ExpressionInvokeAnalyzer: zero-parameter lambda invocation (kills L147/L154)
        const string zeroParamExprInvoke = """
            public sealed class SampleOrder { public int Id { get; set; } }
            public sealed class ZeroParamExprInvokeSpec : Specification<SampleOrder>
            {
                private static readonly Expression<Func<bool>> AlwaysTrue = () => true;

                public override Expression<Func<SampleOrder, bool>> BuildExpression()
                    => o => {|#0:Expression.Invoke(AlwaysTrue)|};
            }
            """;
        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(
            zeroParamExprInvoke,
            Array.Empty<string>(),
            new DiagnosticResult("SPEC003", DiagnosticSeverity.Error).WithLocation(0).WithArguments("ZeroParamExprInvokeSpec"));

        // 3. PotentialClientSideEvaluationAnalyzer: global namespace helper (kills L182, L184)
        const string globalHelperSpec = """
            public sealed class Wallet { public int Value { get; set; } }
            public static class GlobalHelper { public static int Compute(int x) => x + 1; }

            public sealed class GlobalHelperSpec : Specification<Wallet>
            {
                public override Expression<Func<Wallet, bool>> BuildExpression()
                    => w => w.Value == {|#0:GlobalHelper.Compute(w.Value)|};
            }
            """;
        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(
            globalHelperSpec,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Compute"));

        // 4. InfrastructureInSpecAnalyzer: implicit ctor (L105), struct named DbContext (kills L127 &&), global namespace class (covers L139)
        const string infraEdgeSpecs = """
            public sealed class InfraOrder { public int Id { get; set; } }
            public struct DbContext { }
            public sealed class PlainGlobalDep { }

            public sealed class ImplicitCtorSpec : Specification<InfraOrder>
            {
                public override Expression<Func<InfraOrder, bool>> BuildExpression() => o => o.Id > 0;
            }

            public sealed class StructAndGlobalDepSpec : Specification<InfraOrder>
            {
                public StructAndGlobalDepSpec(DbContext valueStruct, PlainGlobalDep dep) { _ = valueStruct; _ = dep; }
                public override Expression<Func<InfraOrder, bool>> BuildExpression() => o => o.Id > 0;
            }
            """;
        await VerifyWithExtrasAsync<InfrastructureInSpecAnalyzer>(infraEdgeSpecs, Array.Empty<string>());

        // 5. AnalyzerExtensions: local QuerySpec in switch section without BlockSyntax (hits L143/144/146)
        const string switchLocalUnbounded = """
            public sealed class SwitchOrder { public int Id { get; set; } }
            public static class SwitchSpecRunner
            {
                public static int Run(int mode)
                {
                    switch (mode)
                    {
                        case 1:
                            var {|#0:q|} = QuerySpec<SwitchOrder>.Empty.Where(o => o.Id > 0);
                            _ = q;
                            return 1;
                        default:
                            return 0;
                    }
                }
            }
            """;
        await VerifyWithExtrasAsync<UnboundedQueryAnalyzer>(
            switchLocalUnbounded,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(0).WithArguments("SwitchOrder"));

        // 6. ArdalisMigrationCodeFixProvider:
        //    - multiple Query.Where with block lambda + different param names + no using directives + extra non-Spec base generic
        const string ardalisMultiComplexCode = """
            public interface IExtraMarker<T> { }
            public sealed class ComplexOrder { public int Id { get; set; } public bool IsActive { get; set; } }
            public class ComplexLegacySpec : IExtraMarker<int>, Ardalis.Specification.Specification<ComplexOrder>
            {
                public ComplexLegacySpec()
                {
                    Query.Where(a => a.Id > 0);
                    Query.Where(b => { return b.IsActive; });
                }
            }
            """;
        var complexFixer = new ArdalisMigrationCodeFixProvider();
        using (var ws1 = new AdhocWorkspace())
        {
            var proj = ws1.AddProject("PQ1", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            var doc = proj.AddDocument("Complex.cs", ardalisMultiComplexCode);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), "ComplexLegacySpec");
            var actions = new List<CodeAction>();
            await complexFixer.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().HaveCount(1);
            var ops = await actions[0].GetOperationsAsync(CancellationToken.None);
            var updatedDoc = ((ApplyChangesOperation)ops[0]).ChangedSolution.GetDocument(doc.Id)!;
            var text = (await updatedDoc.GetTextAsync()).ToString();
            text.Should().Contain("Expression<System.Func<ComplexOrder, bool>>");
            text.Should().Contain("(a.Id > 0) && (true)");
        }

        //    - Two ctors where first calls Query.Where AND Helper(), second ALSO calls Query.Where -> L67 Any vs All
        const string twoCtorWithHelperCode = """
            using Ardalis.Specification;

            public sealed class HelperEntity { public int Id { get; set; } }
            public class TwoCtorHelperSpec : Specification<HelperEntity>
            {
                private static void Helper() { }
                public TwoCtorHelperSpec()
                {
                    Helper();
                    Query.Where(x => x.Id > 0);
                }
                public TwoCtorHelperSpec(int minId)
                {
                    Query.Where(x => x.Id > minId);
                }
            }
            """;
        using (var ws2 = new AdhocWorkspace())
        {
            var proj = ws2.AddProject("PQ2", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            var doc = proj.AddDocument("TwoCtor.cs", twoCtorWithHelperCode);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), "TwoCtorHelperSpec");
            var actions = new List<CodeAction>();
            await complexFixer.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().BeEmpty();
        }

        //    - Document with extra using System; + using Ardalis.Specification; (kills ReplaceArdalisUsing Any vs All L292)
        const string multiUsingArdalisCode = """
            using System;
            using Ardalis.Specification;

            public sealed class MultiUseEntity { public int Id { get; set; } }
            public class MultiUseSpec : Specification<MultiUseEntity>
            {
                public MultiUseSpec()
                {
                    Query.Where(x => x.Id > 0);
                }
            }
            """;
        using (var ws3 = new AdhocWorkspace())
        {
            var proj = ws3.AddProject("PQ3", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;
            var doc = proj.AddDocument("MultiUse.cs", multiUsingArdalisCode);
            var root = await doc.GetSyntaxRootAsync();
            var span = root!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root.SyntaxTree, span), "MultiUseSpec");
            var actions = new List<CodeAction>();
            await complexFixer.RegisterCodeFixesAsync(new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None));
            actions.Should().HaveCount(1);
            var ops = await actions[0].GetOperationsAsync(CancellationToken.None);
            var updatedDoc = ((ApplyChangesOperation)ops[0]).ChangedSolution.GetDocument(doc.Id)!;
            var text = (await updatedDoc.GetTextAsync()).ToString();
            text.Should().Contain("using EricksonLopez.Specification;");
            text.Should().NotContain("Ardalis.Specification");
        }

        // 7. PotentialClientSideEvaluationAnalyzer & AnalyzerExtensions L85/L89/L99/L115 + L60:
        //    - Two lambdas in BuildExpression both invalid -> single SPEC007 (kills L89)
        //    - Multi-lambda Spec.Search both invalid -> single SPEC007 (kills L115)
        //    - Non-Specification class with method named BuildExpression calling Spec.For -> still reports SPEC007 (kills L85)
        //    - Non-Spec helper taking Expression<Func<int, bool>> -> no SPEC007 (kills L99)
        const string analyzerExtAndClientSideMulti = """
            public static class UnrelatedRepo
            {
                public static void Filter(Expression<Func<int, bool>> pred) { }
                public static bool BadCheck(int x) => x > 0;
            }

            public sealed class TwoLambdaSpec : Specification<int>
            {
                public override Expression<Func<int, bool>> BuildExpression()
                {
                    Expression<Func<int, bool>> first = x => {|#0:UnrelatedRepo.BadCheck(x)|};
                    Expression<Func<int, bool>> second = x => UnrelatedRepo.BadCheck(x + 1);
                    _ = second;
                    return first;
                }

                public static void OtherMethodWithLambda(List<int> items)
                {
                    _ = items.Where(x => UnrelatedRepo.BadCheck(x)).ToList();
                }
            }

            public sealed class NonSpecWithBuildExpression
            {
                public void BuildExpression()
                {
                    _ = Spec.For<int>(x => {|#1:UnrelatedRepo.BadCheck(x)|});
                }

                public void CallUnrelatedFilter()
                {
                    UnrelatedRepo.Filter(x => UnrelatedRepo.BadCheck(x));
                }
            }
            """;
        await VerifyWithExtrasAsync<PotentialClientSideEvaluationAnalyzer>(
            analyzerExtAndClientSideMulti,
            new[] { ExtendedSpecificationMocks },
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BadCheck"),
            new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning).WithLocation(1).WithArguments("BadCheck"));

        // 8. Standalone IExpressionSpecification<T> (without ISpecification<T>, kills AnalyzerExtensions L60)
        //    + IsSatisfiedBy overload resolution failure on non-spec (kills IsSatisfiedByInExpressionAnalyzer L122)
        const string standaloneIExprAndBadIsSatisfiedBy = """
            namespace EricksonLopez.Specification
            {
                public interface IExpressionSpecification<T>
                {
                    bool IsSatisfiedBy(T entity);
                    Expression<Func<T, bool>> BuildExpression();
                }
            }

            public sealed class StandaloneExprSpec : IExpressionSpecification<int>
            {
                public bool IsSatisfiedBy(int entity) => entity > 0;
                public Expression<Func<int, bool>> BuildExpression() => x => x > 0;
            }

            public sealed class NonSpecOverload
            {
                public bool IsSatisfiedBy(int a, int b) => a == b;
            }

            public sealed class StandaloneCallerSpec : Specification<int>
            {
                private readonly StandaloneExprSpec _standalone = new();
                private readonly NonSpecOverload _non = new();

                public override Expression<Func<int, bool>> BuildExpression()
                    => x => _non.IsSatisfiedBy(x) && {|#0:_standalone.IsSatisfiedBy(x)|};
            }
            """;
        await VerifyWithExtrasAsync<IsSatisfiedByInExpressionAnalyzer>(
            standaloneIExprAndBadIsSatisfiedBy,
            Array.Empty<string>(),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(0).WithArguments("StandaloneCallerSpec"));

        // 9. AnalyzerExtensions L154/L156: scalar consumer inside variable initializer (node.SpanStart <= variable.Span.End)
        const string selfAssignBeforeEnd = """
            public static class SpecInitHelper
            {
                public static int CountAsync(QuerySpec<int> spec) => 0;
                public static QuerySpec<int> Wrap(Action action, QuerySpec<int> spec) => spec;
            }

            public static class SelfAssignRunner
            {
                public static void Run()
                {
                    QuerySpec<int> {|#0:q|} = SpecInitHelper.Wrap(
                        () => { _ = SpecInitHelper.CountAsync(q); },
                        QuerySpec<int>.Empty.Where(x => x > 0));
                    _ = q;
                }
            }
            """;
        await VerifyWithExtrasAsync<UnboundedQueryAnalyzer>(
            selfAssignBeforeEnd,
            Array.Empty<string>(),
            new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(0).WithArguments("Int32"));

        // 10. ArdalisMigrationAnalyzer L47 (return after first Ardalis ancestor match)
        const string doubleArdalisHierarchy = """
            namespace Ardalis.Specification
            {
                public class {|#1:Specification|}<T, TResult> : Specification<T>
                {
                }
            }

            public sealed class DoubleArdalisOrder { public int Id { get; set; } }
            public sealed class {|#0:NestedArdalisSpec|} : Ardalis.Specification.Specification<DoubleArdalisOrder, int>
            {
            }
            """;
        await VerifyWithExtrasAsync<ArdalisMigrationAnalyzer>(
            doubleArdalisHierarchy,
            new[] { ArdalisMock },
            new DiagnosticResult("SPEC011", DiagnosticSeverity.Info).WithLocation(1).WithArguments("Specification"),
            new DiagnosticResult("SPEC011", DiagnosticSeverity.Info).WithLocation(0).WithArguments("NestedArdalisSpec"));

        // 11. ShadowSpec (AnalyzerExtensions L45) + MissingMethod non-IMethodSymbol (AnalyzerExtensions L91)
        const string shadowSpecAndMissingMethod = """
            public sealed class ShadowSpec : Specification<int>
            {
                public new bool IsSatisfiedBy(int x) => true;

                public override Expression<Func<int, bool>> BuildExpression()
                    => x => {|#0:IsSatisfiedBy(x)|};
            }
            """;
        await VerifyWithExtrasAsync<IsSatisfiedByInExpressionAnalyzer>(
            shadowSpecAndMissingMethod,
            Array.Empty<string>(),
            new DiagnosticResult("SPEC010", DiagnosticSeverity.Error).WithLocation(0).WithArguments("ShadowSpec"));

        const string unresolvedQuerySpecInvocation = """
            public static class UnresolvedQuerySpecCall
            {
                public static void Run()
                {
                    _ = QuerySpec<int>.Empty.MissingMethod(x => x > 0);
                }
            }
            """;
        await VerifyWithExtrasAsync<AsyncInExpressionAnalyzer>(
            unresolvedQuerySpecInvocation,
            Array.Empty<string>());

        // 12. ExpressionInvokeAnalyzer L147 & L154: zero-lambda BuildExpression returning delegate.Invoke() / delegate()
        const string zeroLambdaDelegateFactory = """
            public sealed class FactoryExprSpec : Specification<int>
            {
                private readonly Func<Expression<Func<int, bool>>> _factory = () => x => x > 0;

                public override Expression<Func<int, bool>> BuildExpression() => _factory.Invoke();
            }

            public sealed class FactoryExprDirectSpec : Specification<int>
            {
                private readonly Func<Expression<Func<int, bool>>> _factory = () => x => x > 0;

                public override Expression<Func<int, bool>> BuildExpression() => _factory();
            }
            """;
        await VerifyWithExtrasAsync<ExpressionInvokeAnalyzer>(zeroLambdaDelegateFactory, Array.Empty<string>());

        // 13. Top-level statement (no BlockSyntax ancestor -> kills AnalyzerExtensions L143, L144, L146)
        var topLevelTest = new CSharpAnalyzerTest<UnboundedQueryAnalyzer, DefaultVerifier>
        {
            TestCode = "var {|#0:topQ|} = QuerySpec<int>.Empty.Where(x => x > 0);\n_ = topQ;",
            CompilerDiagnostics = CompilerDiagnostics.None,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
            SolutionTransforms =
            {
                (solution, projectId) => solution.WithProjectCompilationOptions(
                    projectId,
                    solution.GetProject(projectId)!.CompilationOptions!.WithOutputKind(OutputKind.ConsoleApplication))
            }
        };
        topLevelTest.TestState.Sources.Add(AnalyzerTestHelper.SpecificationBaseMock);
        topLevelTest.TestState.Sources.Add(AnalyzerTestHelper.UsingsMock);
        topLevelTest.ExpectedDiagnostics.Add(new DiagnosticResult("SPEC004", DiagnosticSeverity.Info).WithLocation(0).WithArguments("Int32"));
        await topLevelTest.RunAsync();

        // 14. ArdalisMigrationCodeFixProvider L132 (no BaseList), L141 (QualifiedName non-spec), L238 (zero-param first Query.Where), L289/L291 (both usings)
        var edgeFixer = new ArdalisMigrationCodeFixProvider();
        using (var wsEdge = new AdhocWorkspace())
        {
            var proj = wsEdge.AddProject("PQEdge", LanguageNames.CSharp)
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
                .AddMetadataReference(MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location));
            proj = proj.AddDocument("Ardalis.cs", ArdalisMock).Project;

            // L141 + L238 + L289 + L291
            const string qualAndDualUsingCode = """
                using Ardalis.Specification;
                using EricksonLopez.Specification;

                public sealed class DualOrder { public int Id { get; set; } public bool IsActive { get; set; } }
                public class QualAndDualSpec : System.IDisposable, Ardalis.Specification.Specification<DualOrder>
                {
                    public void Dispose() { }
                    public QualAndDualSpec()
                    {
                        Query.Where(() => true);
                        Query.Where(b => b.IsActive);
                    }
                }
                """;
            var doc1 = proj.AddDocument("QualDual.cs", qualAndDualUsingCode);
            var root1 = await doc1.GetSyntaxRootAsync();
            var span1 = root1!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag1 = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root1.SyntaxTree, span1), "QualAndDualSpec");
            var actions1 = new List<CodeAction>();
            await edgeFixer.RegisterCodeFixesAsync(new CodeFixContext(doc1, diag1, (a, _) => actions1.Add(a), CancellationToken.None));
            actions1.Should().HaveCount(1);
            var ops1 = await actions1[0].GetOperationsAsync(CancellationToken.None);
            var text1 = (await ((ApplyChangesOperation)ops1[0]).ChangedSolution.GetDocument(doc1.Id)!.GetTextAsync()).ToString();
            text1.Should().Contain("Expression<System.Func<DualOrder, bool>>");
            text1.Should().Contain("x =>");
            text1.Should().NotContain("Ardalis.Specification;");
            text1.Split("using EricksonLopez.Specification;").Length.Should().Be(2);

            // L141 with generic QualifiedNameSyntax System.Collections.Generic.IEnumerable<int>
            const string qualGenericNonSpec = """
                public sealed class QualGenOrder { public int Id { get; set; } }
                public class QualGenSpec : System.Collections.Generic.IReadOnlyCollection<int>, Ardalis.Specification.Specification<QualGenOrder>
                {
                    public int Count => 0;
                    public System.Collections.Generic.IEnumerator<int> GetEnumerator() => null!;
                    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => null!;
                    public QualGenSpec()
                    {
                        Query.Where(x => x.Id > 0);
                    }
                }
                """;
            var doc2 = proj.AddDocument("QualGen.cs", qualGenericNonSpec);
            var root2 = await doc2.GetSyntaxRootAsync();
            var span2 = root2!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag2 = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root2.SyntaxTree, span2), "QualGenSpec");
            var actions2 = new List<CodeAction>();
            await edgeFixer.RegisterCodeFixesAsync(new CodeFixContext(doc2, diag2, (a, _) => actions2.Add(a), CancellationToken.None));
            actions2.Should().HaveCount(1);
            var ops2 = await actions2[0].GetOperationsAsync(CancellationToken.None);
            var text2 = (await ((ApplyChangesOperation)ops2[0]).ChangedSolution.GetDocument(doc2.Id)!.GetTextAsync()).ToString();
            text2.Should().Contain("Expression<System.Func<QualGenOrder, bool>>");

            // L132 (class with no BaseList)
            const string noBaseCode = """
                public class NoBaseSpec
                {
                    public NoBaseSpec()
                    {
                        Query.Where(x => x.Id > 0);
                    }
                }
                """;
            var doc3 = proj.AddDocument("NoBase.cs", noBaseCode);
            var root3 = await doc3.GetSyntaxRootAsync();
            var span3 = root3!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().Last().Identifier.Span;
            var diag3 = Diagnostic.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected, Location.Create(root3.SyntaxTree, span3), "NoBaseSpec");
            var actions3 = new List<CodeAction>();
            await edgeFixer.RegisterCodeFixesAsync(new CodeFixContext(doc3, diag3, (a, _) => actions3.Add(a), CancellationToken.None));
            actions3.Should().HaveCount(1);
            var ops3 = await actions3[0].GetOperationsAsync(CancellationToken.None);
            var text3 = (await ((ApplyChangesOperation)ops3[0]).ChangedSolution.GetDocument(doc3.Id)!.GetTextAsync()).ToString();
            text3.Should().NotContain("BuildExpression");

            // MigrateNamespaceAsync with Ardalis.Specification using (kills L308)
            var migrateNsDoc = proj.AddDocument("NsDoc.cs", "using Ardalis.Specification;\npublic class NsFoo {}");
            var migrateNsMethod = typeof(ArdalisMigrationCodeFixProvider).GetMethod(
                "MigrateNamespaceAsync",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            var migratedDoc = await (Task<Document>)migrateNsMethod.Invoke(null, new object[] { migrateNsDoc, CancellationToken.None })!;
            (await migratedDoc.GetTextAsync()).ToString().Should().Be("using EricksonLopez.Specification;\npublic class NsFoo {}");
        }
    }
}
