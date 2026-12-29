// Copyright © Erickson Lopez. MIT License.
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Specification.Generators.Internal;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace EricksonLopez.Specification.Generators.Tests;

public sealed class GeneratorInternalModelsAndEdgeCaseTests
{
    [Fact]
    public void EquatableArray_EqualityHashCodeAndEnumeration_BehaveDeterministically()
    {
        var defaultArr = default(EquatableArray<string>);
        defaultArr.Length.Should().Be(0);
        defaultArr.IsEmpty.Should().BeTrue();
        defaultArr.AsImmutableArray().IsEmpty.Should().BeTrue();

        var emptyArr = EquatableArray<string>.Empty;
        emptyArr.Equals(defaultArr).Should().BeTrue();
        emptyArr.Equals((object)defaultArr).Should().BeTrue();
        emptyArr.Equals("not-an-array").Should().BeFalse();
        emptyArr.GetHashCode().Should().Be(defaultArr.GetHashCode());

        var a1 = new EquatableArray<string>(ImmutableArray.Create("Id", "Name"));
        var a2 = new EquatableArray<string>(ImmutableArray.Create("Id", "Name"));
        var a3 = new EquatableArray<string>(ImmutableArray.Create("Id", "Price"));
        var a4 = new EquatableArray<string>(ImmutableArray.Create("Id"));

        a1.Length.Should().Be(2);
        a1.IsEmpty.Should().BeFalse();
        a1[0].Should().Be("Id");
        a1[1].Should().Be("Name");

        a1.Equals(a2).Should().BeTrue();
        a1.Equals(a3).Should().BeFalse();
        a1.Equals(a4).Should().BeFalse();
        a1.GetHashCode().Should().Be(a2.GetHashCode());
        a1.GetHashCode().Should().NotBe(a3.GetHashCode());
        unchecked
        {
            int expectedArrHash = (((17 * 31) + "Id".GetHashCode()) * 31) + "Name".GetHashCode();
            a1.GetHashCode().Should().Be(expectedArrHash);
        }

        var items = new List<string>();
        foreach (var s in a1)
        {
            items.Add(s);
        }
        items.Should().Equal("Id", "Name");

        var genericItems = new List<string>();
        foreach (var s in (IEnumerable<string>)a1)
        {
            genericItems.Add(s);
        }
        genericItems.Should().Equal("Id", "Name");

        var nonGenericItems = new List<object?>();
        foreach (var s in (IEnumerable)a1)
        {
            nonGenericItems.Add(s);
        }
        nonGenericItems.Should().Equal("Id", "Name");
    }

    [Fact]
    public void ContainingTypeModel_EqualityAndHashCode_CompareAllFields()
    {
        var m1 = new ContainingTypeModel("class", "Outer<T>");
        var m2 = new ContainingTypeModel("class", "Outer<T>");
        var mDiffKw = new ContainingTypeModel("struct", "Outer<T>");
        var mDiffName = new ContainingTypeModel("class", "Other");
        var mNulls = new ContainingTypeModel(null!, null!);

        m1.Equals(m2).Should().BeTrue();
        m1.Equals((object)m2).Should().BeTrue();
        m1.Equals("other").Should().BeFalse();
        m1.Equals(mDiffKw).Should().BeFalse();
        m1.Equals(mDiffName).Should().BeFalse();
        m1.GetHashCode().Should().Be(m2.GetHashCode());
        m1.GetHashCode().Should().NotBe(mDiffKw.GetHashCode());
        mNulls.GetHashCode().Should().Be(0);
        unchecked
        {
            int expectedModelHash = (("class".GetHashCode() * 397) ^ "Outer<T>".GetHashCode());
            m1.GetHashCode().Should().Be(expectedModelHash);
        }
    }

    [Fact]
    public void DiagnosticLocationModel_FromLocationEqualityAndHashCode_WorkCorrectly()
    {
        var loc1 = Location.Create("a.cs", new TextSpan(1, 5), new LinePositionSpan(new LinePosition(0, 1), new LinePosition(0, 6)));
        var loc2 = Location.Create("b.cs", new TextSpan(1, 5), new LinePositionSpan(new LinePosition(0, 1), new LinePosition(0, 6)));
        var loc3 = Location.Create("a.cs", new TextSpan(2, 5), new LinePositionSpan(new LinePosition(0, 1), new LinePosition(0, 6)));
        var loc4 = Location.Create("a.cs", new TextSpan(1, 5), new LinePositionSpan(new LinePosition(1, 1), new LinePosition(1, 6)));

        var d1 = DiagnosticLocationModel.FromLocation(loc1);
        var d1Copy = DiagnosticLocationModel.FromLocation(loc1);
        var dDiffFile = DiagnosticLocationModel.FromLocation(loc2);
        var dDiffSpan = DiagnosticLocationModel.FromLocation(loc3);
        var dDiffLine = DiagnosticLocationModel.FromLocation(loc4);

        d1.ToLocation().GetLineSpan().Path.Should().Be("a.cs");
        d1.Equals(d1Copy).Should().BeTrue();
        d1.Equals((object)d1Copy).Should().BeTrue();
        d1.Equals("x").Should().BeFalse();
        d1.Equals(dDiffFile).Should().BeFalse();
        d1.Equals(dDiffSpan).Should().BeFalse();
        d1.Equals(dDiffLine).Should().BeFalse();
        d1.GetHashCode().Should().Be(d1Copy.GetHashCode());
        d1.GetHashCode().Should().NotBe(dDiffFile.GetHashCode());

        var dNullPath = new DiagnosticLocationModel(null!, new TextSpan(0, 0), default);
        dNullPath.GetHashCode().Should().Be(0);
        unchecked
        {
            int expectedLocHash = "a.cs".GetHashCode();
            expectedLocHash = (expectedLocHash * 397) ^ loc1.SourceSpan.GetHashCode();
            expectedLocHash = (expectedLocHash * 397) ^ loc1.GetLineSpan().Span.GetHashCode();
            d1.GetHashCode().Should().Be(expectedLocHash);
        }

        DiagnosticLocationModel.FromLocation(Location.None).FilePath.Should().Be(string.Empty);

        // Metadata type with 0 declaring syntax references is not partial
        var metaComp = CSharpCompilation.Create(
            "MetaCheck",
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var objectSymbol = metaComp.GetSpecialType(SpecialType.System_Object);
        objectSymbol.IsPartial().Should().BeFalse();
    }

    [Fact]
    public void SpecTargetModel_EqualityAndHashCode_CompareEveryProperty()
    {
        var loc = new DiagnosticLocationModel("a.cs", new TextSpan(1, 2), default);
        var props = new EquatableArray<string>(ImmutableArray.Create("Id"));
        var containers = new EquatableArray<ContainingTypeModel>(ImmutableArray.Create(new ContainingTypeModel("class", "Outer")));

        var baseline = new SpecTargetModel("H", "Ns", "T", "T<X>", true, loc, "global::Ns.Entity", props, containers);
        var equal = new SpecTargetModel("H", "Ns", "T", "T<X>", true, loc, "global::Ns.Entity", props, containers);

        SpecTargetModel sameSpec = baseline;
        baseline.Equals(sameSpec).Should().BeTrue();
        baseline.Equals((SpecTargetModel?)null).Should().BeFalse();
        baseline!.Equals((object)equal).Should().BeTrue();
        baseline.Equals("other").Should().BeFalse();
        baseline.Equals(equal).Should().BeTrue();
        baseline.GetHashCode().Should().Be(equal.GetHashCode());

        baseline.Equals(new SpecTargetModel("H2", "Ns", "T", "T<X>", true, loc, "global::Ns.Entity", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns2", "T", "T<X>", true, loc, "global::Ns.Entity", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T2", "T<X>", true, loc, "global::Ns.Entity", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T", "T<Y>", true, loc, "global::Ns.Entity", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T", "T<X>", false, loc, "global::Ns.Entity", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T", "T<X>", true, null, "global::Ns.Entity", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T", "T<X>", true, loc, "global::Ns.Other", props, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T", "T<X>", true, loc, "global::Ns.Entity", EquatableArray<string>.Empty, containers)).Should().BeFalse();
        baseline.Equals(new SpecTargetModel("H", "Ns", "T", "T<X>", true, loc, "global::Ns.Entity", props, EquatableArray<ContainingTypeModel>.Empty)).Should().BeFalse();

        var withNulls = new SpecTargetModel("H", "Ns", "T", "T", false, null, null, EquatableArray<string>.Empty, EquatableArray<ContainingTypeModel>.Empty);
        withNulls.GetHashCode().Should().NotBe(baseline.GetHashCode());

        unchecked
        {
            int expectedHash = "H".GetHashCode();
            expectedHash = (expectedHash * 397) ^ "Ns".GetHashCode();
            expectedHash = (expectedHash * 397) ^ "T".GetHashCode();
            expectedHash = (expectedHash * 397) ^ "T<X>".GetHashCode();
            expectedHash = (expectedHash * 397) ^ true.GetHashCode();
            expectedHash = (expectedHash * 397) ^ loc.GetHashCode();
            expectedHash = (expectedHash * 397) ^ "global::Ns.Entity".GetHashCode();
            expectedHash = (expectedHash * 397) ^ props.GetHashCode();
            expectedHash = (expectedHash * 397) ^ containers.GetHashCode();
            baseline.GetHashCode().Should().Be(expectedHash);

            int expectedNullHash = "H".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ "Ns".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ "T".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ "T".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ false.GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ 0;
            expectedNullHash = (expectedNullHash * 397) ^ 0;
            expectedNullHash = (expectedNullHash * 397) ^ EquatableArray<string>.Empty.GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ EquatableArray<ContainingTypeModel>.Empty.GetHashCode();
            withNulls.GetHashCode().Should().Be(expectedNullHash);
        }
    }

    [Fact]
    public void ColumnResolverTargetModel_EqualityAndHashCode_CompareEveryProperty()
    {
        var loc = new DiagnosticLocationModel("a.cs", new TextSpan(1, 2), default);
        var props = new EquatableArray<string>(ImmutableArray.Create("Id"));
        var containers = new EquatableArray<ContainingTypeModel>(ImmutableArray.Create(new ContainingTypeModel("class", "Outer")));

        var baseline = new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, loc, "Entity", 1, props, containers);
        var equal = new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, loc, "Entity", 1, props, containers);

        ColumnResolverTargetModel sameCol = baseline;
        baseline.Equals(sameCol).Should().BeTrue();
        baseline.Equals((ColumnResolverTargetModel?)null).Should().BeFalse();
        baseline!.Equals((object)equal).Should().BeTrue();
        baseline.Equals("other").Should().BeFalse();
        baseline.Equals(equal).Should().BeTrue();
        baseline.GetHashCode().Should().Be(equal.GetHashCode());

        baseline.Equals(new ColumnResolverTargetModel("H2", "Ns", "T", "T", false, true, loc, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns2", "T", "T", false, true, loc, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T2", "T", false, true, loc, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T2", false, true, loc, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", true, true, loc, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", false, false, loc, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, null, "Entity", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, loc, "Other", 1, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, loc, "Entity", 2, props, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, loc, "Entity", 1, EquatableArray<string>.Empty, containers)).Should().BeFalse();
        baseline.Equals(new ColumnResolverTargetModel("H", "Ns", "T", "T", false, true, loc, "Entity", 1, props, EquatableArray<ContainingTypeModel>.Empty)).Should().BeFalse();

        var withNulls = new ColumnResolverTargetModel("H", "Ns", "T", "T", false, false, null, null, 0, EquatableArray<string>.Empty, EquatableArray<ContainingTypeModel>.Empty);
        withNulls.GetHashCode().Should().NotBe(baseline.GetHashCode());

        unchecked
        {
            int expectedHash = "H".GetHashCode();
            expectedHash = (expectedHash * 397) ^ "Ns".GetHashCode();
            expectedHash = (expectedHash * 397) ^ "T".GetHashCode();
            expectedHash = (expectedHash * 397) ^ "T".GetHashCode();
            expectedHash = (expectedHash * 397) ^ false.GetHashCode();
            expectedHash = (expectedHash * 397) ^ true.GetHashCode();
            expectedHash = (expectedHash * 397) ^ loc.GetHashCode();
            expectedHash = (expectedHash * 397) ^ "Entity".GetHashCode();
            expectedHash = (expectedHash * 397) ^ 1;
            expectedHash = (expectedHash * 397) ^ props.GetHashCode();
            expectedHash = (expectedHash * 397) ^ containers.GetHashCode();
            baseline.GetHashCode().Should().Be(expectedHash);

            int expectedNullHash = "H".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ "Ns".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ "T".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ "T".GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ false.GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ false.GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ 0;
            expectedNullHash = (expectedNullHash * 397) ^ 0;
            expectedNullHash = (expectedNullHash * 397) ^ 0;
            expectedNullHash = (expectedNullHash * 397) ^ EquatableArray<string>.Empty.GetHashCode();
            expectedNullHash = (expectedNullHash * 397) ^ EquatableArray<ContainingTypeModel>.Empty.GetHashCode();
            withNulls.GetHashCode().Should().Be(expectedNullHash);
        }
    }

    [Fact]
    public async Task Generator_GenericAndNestedContainersAcrossAllTypeKinds_EmitsExactIndentationAndHintNames()
    {
        var testCode = """
            using EricksonLopez.Specification;

            namespace MyDomain;

            public class Customer
            {
                public int Id { get; set; }
            }

            public class EmptyEntity
            {
            }

            public partial record OuterRecord<TKey>
            {
                public partial struct InnerStruct
                {
                    public partial record struct InnerRecordStruct
                    {
                        public partial interface IInnerInterface
                        {
                            [Spec(typeof(Customer))]
                            public partial class NestedGenericSpec<TFirst, TSecond> { }

                            [Spec(typeof(EmptyEntity))]
                            public partial class EmptyEntitySpec { }

                            [SpecColumnResolver(typeof(Customer))]
                            public partial class NestedResolver { }
                        }
                    }
                }
            }
            """;

        var expectedGenericSpec = """
            // <auto-generated/>
            #nullable enable
            namespace MyDomain;

            partial record OuterRecord<TKey>
            {
                partial struct InnerStruct
                {
                    partial record struct InnerRecordStruct
                    {
                        partial interface IInnerInterface
                        {
                            [global::System.CodeDom.Compiler.GeneratedCode("EricksonLopez.Specification.Generators", "3.0.0")]
                            partial class NestedGenericSpec<TFirst, TSecond>
                            {
                                /// <summary>Gets a strongly-typed ordering expression targeting <c>Id</c>.</summary>
                                public static readonly global::System.Linq.Expressions.Expression<global::System.Func<global::MyDomain.Customer, object?>> OrderById = x => (object?)x.Id;
                            }
                        }
                    }
                }
            }

            """.Replace("\r\n", "\n").Replace("\n", System.Environment.NewLine);

        var expectedEmptySpec = """
            // <auto-generated/>
            #nullable enable
            namespace MyDomain;

            partial record OuterRecord<TKey>
            {
                partial struct InnerStruct
                {
                    partial record struct InnerRecordStruct
                    {
                        partial interface IInnerInterface
                        {
                            [global::System.CodeDom.Compiler.GeneratedCode("EricksonLopez.Specification.Generators", "3.0.0")]
                            partial class EmptyEntitySpec
                            {
                                // Strongly-typed ordering helpers generated by EricksonLopez.Specification.Generators
                                // Add properties to your entity class and they will appear here as ordering expressions.
                            }
                        }
                    }
                }
            }

            """.Replace("\r\n", "\n").Replace("\n", System.Environment.NewLine);

        var expectedNestedResolver = """
            // <auto-generated/>
            #nullable enable
            namespace MyDomain;

            partial record OuterRecord<TKey>
            {
                partial struct InnerStruct
                {
                    partial record struct InnerRecordStruct
                    {
                        partial interface IInnerInterface
                        {
                            [global::System.CodeDom.Compiler.GeneratedCode("EricksonLopez.Specification.Generators", "3.0.0")]
                            partial class NestedResolver : global::EricksonLopez.Specification.Sql.IColumnNameResolver
                            {
                                /// <summary>Gets the shared singleton instance of <c>NestedResolver</c>.</summary>
                                public static readonly NestedResolver Instance = new();

                                /// <summary>
                                /// Resolves a C# property name on <c>Customer</c> to its configured SQL column name.
                                /// </summary>
                                /// <param name="propertyName">The C# property name to resolve.</param>
                                /// <returns>The mapped SQL column name.</returns>
                                /// <exception cref="global::System.ArgumentException"><paramref name="propertyName"/> is not a recognized orderable property of <c>Customer</c>.</exception>
                                public string Resolve(string propertyName) => propertyName switch
                                {
                                    "Id" => "id",
                                    _ => throw new global::System.ArgumentException($"Unknown property '{propertyName}' for entity 'Customer'.", nameof(propertyName))
                                };
                            }
                        }
                    }
                }
            }

            """.Replace("\r\n", "\n").Replace("\n", System.Environment.NewLine);

        var test = new CSharpSourceGeneratorTest<SpecificationGenerator, DefaultVerifier>
        {
            TestCode = testCode,
            CompilerDiagnostics = CompilerDiagnostics.None,
        };

        test.TestState.AdditionalReferences.Add(typeof(EricksonLopez.Specification.Sql.IColumnNameResolver).Assembly);
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "Microsoft.CodeAnalysis.EmbeddedAttribute.g.cs", SourceText.From(SpecificationGenerator.EmbeddedAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "SpecAttribute.g.cs", SourceText.From(SpecificationGenerator.SpecAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "SpecColumnResolverAttribute.g.cs", SourceText.From(SpecificationGenerator.SpecColumnResolverAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "MyDomain.OuterRecord_1.InnerStruct.InnerRecordStruct.IInnerInterface.NestedGenericSpec_2.Spec.g.cs", SourceText.From(expectedGenericSpec, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "MyDomain.OuterRecord_1.InnerStruct.InnerRecordStruct.IInnerInterface.EmptyEntitySpec.Spec.g.cs", SourceText.From(expectedEmptySpec, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "MyDomain.OuterRecord_1.InnerStruct.InnerRecordStruct.IInnerInterface.NestedResolver.ColumnResolver.g.cs", SourceText.From(expectedNestedResolver, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));

        await test.RunAsync();
    }

    [Fact]
    public async Task Generator_SpecAndColumnResolverInsideNonPartialOuterClass_EmitsSpec100AndSkipsGeneration()
    {
        var testCode = """
            using EricksonLopez.Specification;

            namespace MyDomain;

            public class Customer { public int Id { get; set; } }

            public class NonPartialOuter
            {
                [Spec(typeof(Customer))]
                public partial class InnerSpec { }

                [SpecColumnResolver(typeof(Customer))]
                public partial class InnerResolver { }
            }
            """;

        var test = new CSharpSourceGeneratorTest<SpecificationGenerator, DefaultVerifier>
        {
            TestCode = testCode,
            CompilerDiagnostics = CompilerDiagnostics.None,
        };

        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "Microsoft.CodeAnalysis.EmbeddedAttribute.g.cs", SourceText.From(SpecificationGenerator.EmbeddedAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "SpecAttribute.g.cs", SourceText.From(SpecificationGenerator.SpecAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "SpecColumnResolverAttribute.g.cs", SourceText.From(SpecificationGenerator.SpecColumnResolverAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));

        test.ExpectedDiagnostics.Add(new DiagnosticResult("SPEC100", DiagnosticSeverity.Error).WithSpan(10, 26, 10, 35).WithArguments("InnerSpec"));
        test.ExpectedDiagnostics.Add(new DiagnosticResult("SPEC100", DiagnosticSeverity.Error).WithSpan(13, 26, 13, 39).WithArguments("InnerResolver"));

        await test.RunAsync();
    }

    [Fact]
    public async Task Generator_SpecWithUnrelatedBaseClass_EmitsCommentOnlyHelper()
    {
        var testCode = """
            using EricksonLopez.Specification;

            namespace MyDomain;

            public abstract class OtherBase<T> { }

            [Spec]
            public partial class UnrelatedSpec : OtherBase<string>
            {
            }
            """;

        var expected = """
            // <auto-generated/>
            #nullable enable
            namespace MyDomain;

            [global::System.CodeDom.Compiler.GeneratedCode("EricksonLopez.Specification.Generators", "3.0.0")]
            partial class UnrelatedSpec
            {
                // Strongly-typed ordering helpers generated by EricksonLopez.Specification.Generators
                // Add properties to your entity class and they will appear here as ordering expressions.
            }

            """.Replace("\r\n", "\n").Replace("\n", System.Environment.NewLine);

        var test = new CSharpSourceGeneratorTest<SpecificationGenerator, DefaultVerifier>
        {
            TestCode = testCode,
        };

        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "Microsoft.CodeAnalysis.EmbeddedAttribute.g.cs", SourceText.From(SpecificationGenerator.EmbeddedAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "SpecAttribute.g.cs", SourceText.From(SpecificationGenerator.SpecAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "SpecColumnResolverAttribute.g.cs", SourceText.From(SpecificationGenerator.SpecColumnResolverAttributeSource, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        test.TestState.GeneratedSources.Add((typeof(SpecificationGenerator), "MyDomain.UnrelatedSpec.Spec.g.cs", SourceText.From(expected, System.Text.Encoding.UTF8, SourceHashAlgorithm.Sha256)));

        await test.RunAsync();
    }

    [Fact]
    public void Generator_ShortGenericResolverMalformedAttributesAndNestedSpecificationHierarchy_HandlesAllBranchesDeterministically()
    {
        var syntaxTree = CSharpSyntaxTree.ParseText("""
            using EricksonLopez.Specification;

            namespace OuterDomain
            {
                public class RootEntity { public int RootOnlyProp { get; set; } }
                public abstract class Specification<TRoot> { }
            }

            namespace MyDomain
            {
                public class DerivedEntity { public int DerivedOnlyProp { get; set; } }
                public abstract class Specification<TDerived> : OuterDomain.Specification<OuterDomain.RootEntity> { }

                [Spec]
                public partial class HierarchySpec : Specification<DerivedEntity> { }

                [Spec(typeof(DerivedEntity))]
                public partial class S<T1> { }

                [SpecColumnResolver(typeof(DerivedEntity))]
                public partial class R<T1> { }

                [Spec(1, 2)]
                public partial class InvalidSpecConstructorArgs { }

                [SpecColumnResolver]
                public partial class MissingResolverConstructorArgs { }
            }
            """);

        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(EricksonLopez.Specification.Sql.IColumnNameResolver).Assembly.Location),
        };

        var compilation = CSharpCompilation.Create(
            "EdgeBranchKillTest",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new SpecificationGenerator());
        driver = driver.RunGenerators(compilation);
        var runResult = driver.GetRunResult();

        runResult.Diagnostics.Should().BeEmpty();

        string hierarchyGenerated = System.Linq.Enumerable.Single(
            runResult.GeneratedTrees,
            t => t.FilePath.EndsWith("MyDomain.HierarchySpec.Spec.g.cs", System.StringComparison.Ordinal)).GetText().ToString();
        hierarchyGenerated.Should().Contain("OrderByDerivedOnlyProp");
        hierarchyGenerated.Should().NotContain("OrderByRootOnlyProp");

        string shortSpecGenerated = System.Linq.Enumerable.Single(
            runResult.GeneratedTrees,
            t => t.FilePath.EndsWith("MyDomain.S_1.Spec.g.cs", System.StringComparison.Ordinal)).GetText().ToString();
        shortSpecGenerated.Should().Contain("partial class S<T1>");
        shortSpecGenerated.Should().Contain("OrderByDerivedOnlyProp");

        string genericResolverGenerated = System.Linq.Enumerable.Single(
            runResult.GeneratedTrees,
            t => t.FilePath.EndsWith("MyDomain.R_1.ColumnResolver.g.cs", System.StringComparison.Ordinal)).GetText().ToString();
        genericResolverGenerated.Should().Contain("/// <summary>Gets the shared singleton instance of <c>R&lt;T1&gt;</c>.</summary>");
        genericResolverGenerated.Should().Contain("public static readonly R<T1> Instance = new();");

        string invalidSpecGenerated = System.Linq.Enumerable.Single(
            runResult.GeneratedTrees,
            t => t.FilePath.EndsWith("MyDomain.InvalidSpecConstructorArgs.Spec.g.cs", System.StringComparison.Ordinal)).GetText().ToString();
        invalidSpecGenerated.Should().Contain("// Strongly-typed ordering helpers generated by EricksonLopez.Specification.Generators");

        System.Linq.Enumerable.Any(
            runResult.GeneratedTrees,
            t => t.FilePath.EndsWith("MissingResolverConstructorArgs.ColumnResolver.g.cs", System.StringComparison.Ordinal)).Should().BeFalse();
    }
}
