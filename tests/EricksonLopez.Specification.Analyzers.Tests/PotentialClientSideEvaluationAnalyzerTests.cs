// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace EricksonLopez.Specification.Analyzers.Tests;

public sealed class PotentialClientSideEvaluationAnalyzerTests
{
    [Fact]
    public void Descriptor_Metadata_HasCorrectIdAndSeverity()
    {
        var descriptor = SpecificationDiagnosticDescriptors.PotentialClientSideEvaluation;
        descriptor.Id.Should().Be("SPEC007");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Analyzer_SafeBclMethods_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public sealed class SafeSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    return x => x.Contains("test") && x.StartsWith("a") && x.Length > 2;
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }

    [Fact]
    public async Task Analyzer_CustomExternalMethod_ReportsDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public static class CustomHelper
            {
                public static bool IsValid(string s) => s.Length > 5;
            }

            public sealed class UnsafeSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    return x => {|#0:CustomHelper.IsValid(x)|};
                }
            }
            """;

        var expected = new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("IsValid");

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code, expected);
    }

    [Fact]
    public async Task Analyzer_EfFunctionsLike_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public static class EF
            {
                public static readonly EfFunctions Functions = new();
            }

            public class EfFunctions
            {
                public bool Collate(string matchExpression, string collation) => true;
            }

            public sealed class EfSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    return x => EF.Functions.Collate(x, "nocase");
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }

    [Fact]
    public async Task Analyzer_NonSpecificationMethod_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public static class CustomHelper
            {
                public static bool IsValid(string s) => s.Length > 5;
            }

            public class OtherService
            {
                public Expression<Func<string, bool>> BuildExpression()
                {
                    return x => CustomHelper.IsValid(x);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }

    [Fact]
    public async Task Analyzer_CustomMethodMatchingKnownTranslatableName_ReportsDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public static class CustomHelper
            {
                public static bool Contains(string s) => s.Length > 5;
            }

            public sealed class SpecWithCustomContains : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    return x => {|#0:CustomHelper.Contains(x)|};
                }
            }
            """;

        var expected = new DiagnosticResult("SPEC007", DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Contains");

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code, expected);
    }

    [Fact]
    public async Task Analyzer_CanonicalSpecificationExtensions_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            namespace EricksonLopez.Specification
            {
                public static class FullTextExtensions
                {
                    public static bool MatchesFullText(this string value, string searchTerm) => true;
                }

                public static class BetweenExtensions
                {
                    public static bool Between(this int value, int lower, int upper) => true;
                }

                public static class RangeExtensions
                {
                    public static bool InRange(this int value, int lower, int upper) => true;
                    public static bool ContainedByRange(this int value, int lower, int upper) => true;
                }
            }

            public sealed class CanonicalSpec : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    return x => x.MatchesFullText("erp") && x.Length.Between(1, 10) && x.Length.InRange(1, 10) && x.Length.ContainedByRange(1, 10);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }

    [Fact]
    public async Task Analyzer_UserDefinedOperator_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public struct CustomMoney
            {
                public int Amount { get; set; }
                public static bool operator ==(CustomMoney left, CustomMoney right) => left.Amount == right.Amount;
                public static bool operator !=(CustomMoney left, CustomMoney right) => !(left == right);
                public override bool Equals(object obj) => false;
                public override int GetHashCode() => 0;
            }

            public sealed class SpecWithOperator : Specification<CustomMoney>
            {
                public override Expression<Func<CustomMoney, bool>> BuildExpression()
                {
                    return x => x == default(CustomMoney);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }

    [Fact]
    public async Task Analyzer_UserDefinedOperatorExplicitInvocation_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public struct CustomMoney
            {
                public int Amount { get; set; }
                public static bool operator ==(CustomMoney left, CustomMoney right) => left.Amount == right.Amount;
                public static bool operator !=(CustomMoney left, CustomMoney right) => !(left == right);
                public override bool Equals(object obj) => false;
                public override int GetHashCode() => 0;
            }

            public sealed class SpecWithExplicitOperator : Specification<CustomMoney>
            {
                public override Expression<Func<CustomMoney, bool>> BuildExpression()
                {
                    return x => CustomMoney.op_Equality(x, default(CustomMoney));
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }

    [Fact]
    public async Task Analyzer_UnresolvableInvocation_NoDiagnostic()
    {
        var code = """
            using System.Linq.Expressions;

            public sealed class SpecWithUnresolvable : Specification<string>
            {
                public override Expression<Func<string, bool>> BuildExpression()
                {
                    return x => NonExistentMethod(x);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<PotentialClientSideEvaluationAnalyzer>(code);
    }
}
