// Copyright © Erickson Lopez. MIT License.
using System.Diagnostics.CodeAnalysis;

namespace EricksonLopez.Specification.Internal;

internal sealed class NotSpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : ISpecification<T>
{
    internal ISpecification<T> Inner { get; }

    public NotSpecification(ISpecification<T> inner)
    {
        Inner = inner;
    }

    public bool IsSatisfiedBy(T candidate) => !Inner.IsSatisfiedBy(candidate);
}
