// Copyright © Erickson Lopez. MIT License.
using System;
using AwesomeAssertions;
using Xunit;

namespace EricksonLopez.Specification.Tests;

public sealed class SpecificationCompanionTests
{
    [Fact]
    public void BitwiseAnd_WithValidSpecifications_ReturnsCombinedSpecification()
    {
        var spec1 = Specification.For<Customer>(c => c.IsActive);
        var spec2 = Specification.For<Customer>(c => c.CreditLimit > 100);

        var combined = Specification.BitwiseAnd(spec1, spec2);

        combined.IsSatisfiedBy(new Customer { IsActive = true, CreditLimit = 200 }).Should().BeTrue();
        combined.IsSatisfiedBy(new Customer { IsActive = true, CreditLimit = 50 }).Should().BeFalse();
        combined.IsSatisfiedBy(new Customer { IsActive = false, CreditLimit = 200 }).Should().BeFalse();
    }

    [Fact]
    public void BitwiseAnd_WithNullLeft_ThrowsArgumentNullException()
    {
        var spec = Specification.For<Customer>(c => c.IsActive);
        var act = () => Specification.BitwiseAnd<Customer>(null!, spec);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void BitwiseAnd_WithNullRight_ThrowsArgumentNullException()
    {
        var spec = Specification.For<Customer>(c => c.IsActive);
        var act = () => Specification.BitwiseAnd(spec, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void BitwiseOr_WithValidSpecifications_ReturnsCombinedSpecification()
    {
        var spec1 = Specification.For<Customer>(c => c.IsActive);
        var spec2 = Specification.For<Customer>(c => c.CreditLimit > 100);

        var combined = Specification.BitwiseOr(spec1, spec2);

        combined.IsSatisfiedBy(new Customer { IsActive = true, CreditLimit = 50 }).Should().BeTrue();
        combined.IsSatisfiedBy(new Customer { IsActive = false, CreditLimit = 200 }).Should().BeTrue();
        combined.IsSatisfiedBy(new Customer { IsActive = false, CreditLimit = 50 }).Should().BeFalse();
    }

    [Fact]
    public void BitwiseOr_WithNullLeft_ThrowsArgumentNullException()
    {
        var spec = Specification.For<Customer>(c => c.IsActive);
        var act = () => Specification.BitwiseOr<Customer>(null!, spec);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void BitwiseOr_WithNullRight_ThrowsArgumentNullException()
    {
        var spec = Specification.For<Customer>(c => c.IsActive);
        var act = () => Specification.BitwiseOr(spec, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void LogicalNot_WithValidSpecification_ReturnsNegatedSpecification()
    {
        var spec = Specification.For<Customer>(c => c.IsActive);
        var negated = Specification.LogicalNot(spec);

        negated.IsSatisfiedBy(new Customer { IsActive = true }).Should().BeFalse();
        negated.IsSatisfiedBy(new Customer { IsActive = false }).Should().BeTrue();
    }

    [Fact]
    public void LogicalNot_WithNullSpecification_ThrowsArgumentNullException()
    {
        var act = () => Specification.LogicalNot<Customer>(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void True_DefaultSpec_ReturnsSpecificationThatIsAlwaysSatisfied()
    {
        var spec = Specification.True<Customer>();
        spec.IsSatisfiedBy(new Customer()).Should().BeTrue();
    }

    [Fact]
    public void False_DefaultSpec_ReturnsSpecificationThatIsNeverSatisfied()
    {
        var spec = Specification.False<Customer>();
        spec.IsSatisfiedBy(new Customer()).Should().BeFalse();
    }

    [Fact]
    public void For_WithValidPredicate_CreatesSpecification()
    {
        var spec = Specification.For<Customer>(c => c.Name == "Valid");
        spec.IsSatisfiedBy(new Customer { Name = "Valid" }).Should().BeTrue();
        spec.IsSatisfiedBy(new Customer { Name = "Invalid" }).Should().BeFalse();
    }

    [Fact]
    public void All_WithMultipleSpecifications_ComposesWithLogicalAnd()
    {
        var spec1 = Specification.For<Customer>(c => c.IsActive);
        var spec2 = Specification.For<Customer>(c => c.CreditLimit > 100);
        var spec3 = Specification.For<Customer>(c => c.Name == "Special");

        var all = Specification.All(spec1, spec2, spec3);

        all.IsSatisfiedBy(new Customer { IsActive = true, CreditLimit = 200, Name = "Special" }).Should().BeTrue();
        all.IsSatisfiedBy(new Customer { IsActive = true, CreditLimit = 200, Name = "Other" }).Should().BeFalse();
    }

    [Fact]
    public void BackwardCompatibility_GenericStaticMethods_StillWorkCorrectly()
    {
#pragma warning disable CS0618 // Type or member is obsolete
        var spec1 = Specification.For<Customer>(c => c.IsActive);
        var spec2 = Specification.For<Customer>(c => c.CreditLimit > 100);

        var andSpec = Specification<Customer>.BitwiseAnd(spec1, spec2);
        andSpec.IsSatisfiedBy(new Customer { IsActive = true, CreditLimit = 200 }).Should().BeTrue();

        var orSpec = Specification<Customer>.BitwiseOr(spec1, spec2);
        orSpec.IsSatisfiedBy(new Customer { IsActive = false, CreditLimit = 200 }).Should().BeTrue();

        var notSpec = Specification<Customer>.LogicalNot(spec1);
        notSpec.IsSatisfiedBy(new Customer { IsActive = true }).Should().BeFalse();
#pragma warning restore CS0618
    }
}
