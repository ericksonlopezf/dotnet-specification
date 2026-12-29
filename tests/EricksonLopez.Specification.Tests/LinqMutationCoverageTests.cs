// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using AwesomeAssertions;
using EricksonLopez.Specification.Linq;
using EricksonLopez.Specification.Linq.Internal;
using Xunit;

namespace EricksonLopez.Specification.Tests;

public sealed class LinqMutationCoverageTests
{
    public sealed class Item
    {
        public int Id { get; set; }
        public string Category { get; set; } = string.Empty;
        public int Value { get; set; }
    }

    private sealed class PureSpecification<T>(Func<T, bool> predicate) : ISpecification<T>
    {
        public bool IsSatisfiedBy(T candidate) => predicate(candidate);
    }

    [Fact]
    public void PureSpecification_AllLinqOperators_FallBackToIsSatisfiedBy()
    {
        var items = new List<Item>
        {
            new() { Id = 1, Category = "A", Value = 10 },
            new() { Id = 2, Category = "B", Value = 20 },
            new() { Id = 3, Category = "A", Value = 30 }
        };

        var specCategoryA = new PureSpecification<Item>(x => x.Category == "A");
        var specNoMatch = new PureSpecification<Item>(x => x.Value > 100);
        var specAllMatch = new PureSpecification<Item>(x => x.Value > 0);

        // Where
        items.Where(specCategoryA).Select(x => x.Id).Should().Equal(1, 3);

        // Any
        items.Any(specCategoryA).Should().BeTrue();
        items.Any(specNoMatch).Should().BeFalse();

        // All
        items.All(specAllMatch).Should().BeTrue();
        items.All(specCategoryA).Should().BeFalse();

        // Count
        items.Count(specCategoryA).Should().Be(2);
        items.Count(specNoMatch).Should().Be(0);

        // FirstOrDefault
        items.FirstOrDefault(specCategoryA)!.Id.Should().Be(1);
        items.FirstOrDefault(specNoMatch).Should().BeNull();
    }

    [Fact]
    public void Apply_MultipleOrderClauses_ChainsOrderByAndMultipleThenBy()
    {
        var items = new[]
        {
            new Item { Category = "A", Value = 20, Id = 2 },
            new Item { Category = "A", Value = 20, Id = 1 },
            new Item { Category = "B", Value = 10, Id = 3 },
            new Item { Category = "A", Value = 10, Id = 4 }
        }.AsQueryable();

        var spec = QuerySpec<Item>.Empty
            .OrderBy(x => x.Category)
            .ThenByDescending(x => x.Value)
            .ThenBy(x => x.Id);

        var result = items.Apply(spec).ToList();
        result[0].Id.Should().Be(1); // Cat A, Val 20, Id 1
        result[1].Id.Should().Be(2); // Cat A, Val 20, Id 2
        result[2].Id.Should().Be(4); // Cat A, Val 10, Id 4
        result[3].Id.Should().Be(3); // Cat B, Val 10, Id 3
    }

    [Fact]
    public void ApplyProjected_MultipleOrderClauses_ChainsOrderByAndMultipleThenBy()
    {
        var items = new[]
        {
            new Item { Category = "A", Value = 20, Id = 2 },
            new Item { Category = "A", Value = 20, Id = 1 },
            new Item { Category = "B", Value = 10, Id = 3 }
        }.AsQueryable();

        var spec = QuerySpec<Item, string>.Empty
            .OrderBy(x => x.Category)
            .ThenByDescending(x => x.Value)
            .ThenBy(x => x.Id)
            .Select(x => $"{x.Category}_{x.Id}");

        var result = items.Apply(spec).ToList();
        result[0].Should().Be("A_1");
        result[1].Should().Be("A_2");
        result[2].Should().Be("B_3");
    }

    public sealed class ExtendedCursorItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public Guid GuidKey { get; set; }
        public Guid? NullableGuidKey { get; set; }
        public decimal Price { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTimeOffset CreatedOffset { get; set; }
        public TimeSpan Duration { get; set; }
        public DateOnly BirthDate { get; set; }
        public TimeOnly AlarmTime { get; set; }
        public ComparableRefKey? RefKey { get; set; }
    }

    public sealed class ComparableRefKey(int rank) : IComparable
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? obj) => obj is ComparableRefKey other ? Rank.CompareTo(other.Rank) : 1;
    }

    [Fact]
    public void SpanContainsNormalizer_SpanAndNonSpanCalls_RewritesOnlyMatchingMemoryExtensionsContains()
    {
        int[] ids = [1, 2, 3];
        var versionArr = new[] { new Version(1, 0) };
        var targetVersion = new Version(1, 0);

        // 2-arg MemoryExtensions.Contains -> rewritten to Enumerable.Contains
        Expression<Func<Item, bool>> expr2 = x => MemoryExtensions.Contains((ReadOnlySpan<int>)ids, x.Id);
        var norm2 = SpanContainsNormalizer.Normalize(expr2);
        ((MethodCallExpression)norm2.Body).Method.DeclaringType.Should().Be(typeof(Enumerable));
        norm2.Compile()(new Item { Id = 2 }).Should().BeTrue();
        norm2.Compile()(new Item { Id = 9 }).Should().BeFalse();

        // 3-arg MemoryExtensions.Contains with null comparer -> rewritten to Enumerable.Contains
        Expression<Func<Item, bool>> expr3Null = x => MemoryExtensions.Contains((ReadOnlySpan<int>)ids, x.Id, null);
        var norm3Null = SpanContainsNormalizer.Normalize(expr3Null);
        ((MethodCallExpression)norm3Null.Body).Method.DeclaringType.Should().Be(typeof(Enumerable));

        // 3-arg MemoryExtensions.Contains with non-null comparer -> NOT rewritten
        var nonNullComparer = EqualityComparer<int>.Default;
        Expression<Func<Item, bool>> expr3NonNull = x => MemoryExtensions.Contains((ReadOnlySpan<int>)ids, x.Id, nonNullComparer);
        var norm3NonNull = SpanContainsNormalizer.Normalize(expr3NonNull);
        ((MethodCallExpression)norm3NonNull.Body).Method.DeclaringType.Should().Be(typeof(MemoryExtensions));

        // Non-Contains MemoryExtensions method (SequenceEqual) -> NOT rewritten
        Expression<Func<Item, bool>> exprSeqEq = x => MemoryExtensions.SequenceEqual((ReadOnlySpan<int>)ids, (ReadOnlySpan<int>)ids);
        var normSeqEq = SpanContainsNormalizer.Normalize(exprSeqEq);
        ((MethodCallExpression)normSeqEq.Body).Method.Name.Should().Be(nameof(MemoryExtensions.SequenceEqual));

        // Non-MemoryExtensions method (string.Contains) -> NOT rewritten
        Expression<Func<Item, bool>> strExpr = x => x.Category.Contains("A", StringComparison.Ordinal);
        var normStr = SpanContainsNormalizer.Normalize(strExpr);
        ((MethodCallExpression)normStr.Body).Method.DeclaringType.Should().Be(typeof(string));

        // Unsupported element type (Version[]) -> NOT rewritten
        Expression<Func<Item, bool>> exprUnsupported = x => MemoryExtensions.Contains((ReadOnlySpan<Version>)versionArr, targetVersion);
        var normUnsupported = SpanContainsNormalizer.Normalize(exprUnsupported);
        ((MethodCallExpression)normUnsupported.Body).Method.DeclaringType.Should().Be(typeof(MemoryExtensions));
    }

    [Fact]
    public void QueryableCountAnyAndApplyCriteriaOnly_DistinctAndNullGuards_BehaveCorrectly()
    {
        var dup = new Item { Id = 1, Category = "A", Value = 10 };
        var items = new[]
        {
            dup,
            dup,
            new Item { Id = 2, Category = "B", Value = 20 }
        }.AsQueryable();

        var spec = QuerySpec<Item>.Empty.Where(x => x.Value >= 10).Skip(1).Take(1);
        var distinctSpec = spec.Distinct();

        QuerySpecLinqExtensions.Count(items, spec).Should().Be(3);
        QuerySpecLinqExtensions.Count(items, distinctSpec).Should().Be(2);
        QuerySpecLinqExtensions.Any(items, spec).Should().BeTrue();
        QuerySpecLinqExtensions.Any(items, QuerySpec<Item>.Empty.Where(x => x.Value > 99)).Should().BeFalse();

        QuerySpecLinqExtensions.ApplyCriteriaOnly(items, spec).ToList().Should().HaveCount(3);
        QuerySpecLinqExtensions.ApplyCriteriaOnly(items, distinctSpec).ToList().Should().HaveCount(2);

        // Null guards with exact parameter names & explicit overload casts
        ((Action)(() => QuerySpecLinqExtensions.Count((IQueryable<Item>)null!, (QuerySpec<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.Count(items, (QuerySpec<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("spec");
        ((Action)(() => QuerySpecLinqExtensions.Any((IQueryable<Item>)null!, (QuerySpec<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.Any(items, (QuerySpec<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("spec");
        ((Action)(() => QuerySpecLinqExtensions.ApplyCriteriaOnly((IQueryable<Item>)null!, (QuerySpec<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.ApplyCriteriaOnly(items, null!))).Should().Throw<ArgumentNullException>().WithParameterName("spec");
    }

    [Fact]
    public void BuildCursorPredicate_AllSupportedTypesDirectionsAndNullGuards_ProduceCorrectQueries()
    {
        var g1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var g2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var g3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var dto0 = new DateTimeOffset(t0);

        var data = new[]
        {
            new ExtendedCursorItem { Id = 1, Name = "Alice", GuidKey = g1, NullableGuidKey = null, Price = 10m, CreatedAt = t0, CreatedOffset = dto0, Duration = TimeSpan.FromSeconds(1), BirthDate = new DateOnly(2000, 1, 1), AlarmTime = new TimeOnly(8, 0), RefKey = null },
            new ExtendedCursorItem { Id = 2, Name = "Bob", GuidKey = g2, NullableGuidKey = g2, Price = 20m, CreatedAt = t0.AddDays(1), CreatedOffset = dto0.AddDays(1), Duration = TimeSpan.FromSeconds(2), BirthDate = new DateOnly(2000, 1, 2), AlarmTime = new TimeOnly(9, 0), RefKey = new ComparableRefKey(2) },
            new ExtendedCursorItem { Id = 3, Name = "Carol", GuidKey = g3, NullableGuidKey = g3, Price = 30m, CreatedAt = t0.AddDays(2), CreatedOffset = dto0.AddDays(2), Duration = TimeSpan.FromSeconds(3), BirthDate = new DateOnly(2000, 1, 3), AlarmTime = new TimeOnly(10, 0), RefKey = new ComparableRefKey(3) }
        }.AsQueryable();

        // String SeekAfter & SeekBefore without explicit OrderBy -> verifies default Ascending/Descending & String.Compare
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.Name, "Alice", 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekBefore(x => x.Name, "Carol", 5)).Select(x => x.Id).Should().Equal(2, 1);

        // Guid (value type IComparable without > / <) After & Before
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.GuidKey, g1, 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekBefore(x => x.GuidKey, g3, 5)).Select(x => x.Id).Should().Equal(2, 1);

        // Nullable<Guid> After & Before (handles null element safely!)
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.NullableGuidKey, g2, 5)).Select(x => x.Id).Should().Equal(3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekBefore(x => x.NullableGuidKey, g3, 5)).Select(x => x.Id).Should().Equal(2);

        // Reference type IComparable (handles null element safely!)
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.RefKey, new ComparableRefKey(2), 5)).Select(x => x.Id).Should().Equal(3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekBefore(x => x.RefKey, new ComparableRefKey(3), 5)).Select(x => x.Id).Should().Equal(2);

        // Relational binary types: decimal, DateTime, DateTimeOffset, TimeSpan, DateOnly, TimeOnly
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.Price, 10m, 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.CreatedAt, t0, 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.CreatedOffset, dto0, 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.Duration, TimeSpan.FromSeconds(1), 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.BirthDate, new DateOnly(2000, 1, 1), 5)).Select(x => x.Id).Should().Equal(2, 3);
        data.Apply(QuerySpec<ExtendedCursorItem>.Empty.SeekAfter(x => x.AlarmTime, new TimeOnly(8, 0), 5)).Select(x => x.Id).Should().Equal(2, 3);

        // BuildCursorPredicate guards
        ((Action)(() => QuerySpecLinqExtensions.BuildCursorPredicate<ExtendedCursorItem>(null!))).Should().Throw<ArgumentNullException>();
        Expression<Func<ExtendedCursorItem, object?>> nameSel = x => x.Name;
        var nullValueCursor = new CursorClause<ExtendedCursorItem>(nameSel, null!, CursorDirection.After);
        ((Action)(() => QuerySpecLinqExtensions.BuildCursorPredicate(nullValueCursor))).Should().Throw<InvalidOperationException>().WithMessage("*cannot be null*");
    }

    [Fact]
    public void EnumerableSpecificationExtensions_BothSourceAndSpecNull_ThrowForSourceFirst()
    {
        var pureSpec = new PureSpecification<Item>(_ => true);
        ((Action)(() => QuerySpecLinqExtensions.Where((IEnumerable<Item>)null!, (ISpecification<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.Where((IEnumerable<Item>)null!, pureSpec))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.Any((IEnumerable<Item>)null!, (ISpecification<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.All((IEnumerable<Item>)null!, (ISpecification<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.Count((IEnumerable<Item>)null!, (ISpecification<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
        ((Action)(() => QuerySpecLinqExtensions.FirstOrDefault((IEnumerable<Item>)null!, (ISpecification<Item>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("source");
    }
}
