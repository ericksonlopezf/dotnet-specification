// Copyright © Erickson Lopez. MIT License.
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace EricksonLopez.Specification.Analyzers.Tests;

public sealed class BooleanAndBitwiseSpecificationAnalyzerTests
{
    private const string OperatorsMock = """
        namespace EricksonLopez.Specification
        {
            public abstract class OperatorSpec<T> : Specification<T>
            {
                public static OperatorSpec<T> operator &(OperatorSpec<T> left, OperatorSpec<T> right) => left;
                public static OperatorSpec<T> operator |(OperatorSpec<T> left, OperatorSpec<T> right) => left;
                public static bool operator true(OperatorSpec<T> spec) => false;
                public static bool operator false(OperatorSpec<T> spec) => false;
            }
        }
        """;

    [Fact]
    public async Task Spec012_IfConditionOnSpecification_ReportsWarning()
    {
        var code = OperatorsMock + """

            public sealed class ActiveSpec : EricksonLopez.Specification.OperatorSpec<string>
            {
                public override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => x.Length > 0;
            }

            public static class Consumer
            {
                public static bool Check()
                {
                    var spec = new ActiveSpec();
                    if ({|#0:spec|})
                    {
                        return true;
                    }

                    return false;
                }
            }
            """;

        var expected = new DiagnosticResult("SPEC012", DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("ActiveSpec");

        await AnalyzerTestHelper.VerifyAnalyzerAsync<BooleanContextSpecificationAnalyzer>(code, expected);
    }

    [Fact]
    public async Task Spec012_IsSatisfiedByCall_NoDiagnostic()
    {
        var code = OperatorsMock + """

            public sealed class ActiveSpec : EricksonLopez.Specification.OperatorSpec<string>
            {
                public override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => x.Length > 0;
            }

            public static class Consumer
            {
                public static bool Check(string candidate)
                {
                    var spec = new ActiveSpec();
                    return spec.IsSatisfiedBy(candidate);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<BooleanContextSpecificationAnalyzer>(code);
    }

    [Fact]
    public async Task Spec013_UnparenthesizedMixedBitwiseAndOr_ReportsWarning()
    {
        var code = OperatorsMock + """

            public sealed class ActiveSpec : EricksonLopez.Specification.OperatorSpec<string>
            {
                public override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => x.Length > 0;
            }

            public static class Consumer
            {
                public static EricksonLopez.Specification.OperatorSpec<string> Combine(
                    ActiveSpec a,
                    ActiveSpec b,
                    ActiveSpec c)
                {
                    return {|#0:a | b & c|};
                }
            }
            """;

        var expected = new DiagnosticResult("SPEC013", DiagnosticSeverity.Warning)
            .WithLocation(0);

        await AnalyzerTestHelper.VerifyAnalyzerAsync<BitwisePrecedenceSpecificationAnalyzer>(code, expected);
    }

    [Fact]
    public async Task Spec013_ParenthesizedMixedBitwiseAndOr_NoDiagnostic()
    {
        var code = OperatorsMock + """

            public sealed class ActiveSpec : EricksonLopez.Specification.OperatorSpec<string>
            {
                public override System.Linq.Expressions.Expression<System.Func<string, bool>> BuildExpression() => x => x.Length > 0;
            }

            public static class Consumer
            {
                public static EricksonLopez.Specification.OperatorSpec<string> Combine(
                    ActiveSpec a,
                    ActiveSpec b,
                    ActiveSpec c)
                {
                    return a | (b & c);
                }
            }
            """;

        await AnalyzerTestHelper.VerifyAnalyzerAsync<BitwisePrecedenceSpecificationAnalyzer>(code);
    }
}
