// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NSubstitute;
using Xunit;

namespace EricksonLopez.Specification.MongoDB.Tests;

public sealed class MongoFullAndEdgeCoverageTests
{
    private static readonly string StaticFieldTerm = "static-field";
    private static string StaticPropertyTerm => "static-prop";
    private static string PrivateStaticPropertyTerm => "private-static-prop";

    private sealed class Holder
    {
        public string FieldTerm = "instance-field";
        public string PropTerm { get; init; } = "instance-prop";
        public string this[int index] => "indexed-prop";
    }

    public sealed class ComparableValueStruct : IComparable
    {
        public int Rank { get; init; }

        public int CompareTo(object? obj) => obj is ComparableValueStruct other ? Rank.CompareTo(other.Rank) : 1;
    }

    public readonly struct ComparableStructKey(int value) : IComparable
    {
        public int Value { get; } = value;

        public int CompareTo(object? obj) => obj is ComparableStructKey other ? Value.CompareTo(other.Value) : 1;
    }

    public sealed class NonComparableKey
    {
        public int Code { get; init; }
    }

    public sealed class CursorDocument
    {
        public string Id { get; init; } = string.Empty;
        public string? Name { get; init; }
        public int Score { get; init; }
        public ComparableValueStruct? CompClass { get; init; }
        public ComparableStructKey CompStruct { get; init; }
        public ComparableStructKey? NullableCompStruct { get; init; }
        public NonComparableKey NonComp { get; init; } = new();
    }

    private sealed class RecordingSynchronizationContext : SynchronizationContext
    {
        public int PostCount;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref PostCount);
            ThreadPool.QueueUserWorkItem(_ => d(state));
        }
    }

    private static BsonDocument RenderFilter<T>(FilterDefinition<T> filter)
    {
        var serializer = BsonSerializer.SerializerRegistry.GetSerializer<T>();
        return filter.Render(new RenderArgs<T>(serializer, BsonSerializer.SerializerRegistry));
    }

    private static BsonDocument RenderSort<T>(SortDefinition<T> sort)
    {
        var serializer = BsonSerializer.SerializerRegistry.GetSerializer<T>();
        return sort.Render(new RenderArgs<T>(serializer, BsonSerializer.SerializerRegistry));
    }

    private static Func<T, bool> CompileFilter<T>(FilterDefinition<T> filter)
    {
        if (filter is ExpressionFilterDefinition<T> exprDef)
        {
            return exprDef.Expression.Compile();
        }

        var filtersField = filter.GetType().GetField("_filters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (filtersField?.GetValue(filter) is IEnumerable<FilterDefinition<T>> children)
        {
            Func<T, bool>? combined = null;
            foreach (var child in children)
            {
                if (child.GetType().Name.StartsWith("EmptyFilterDefinition", StringComparison.Ordinal))
                {
                    continue;
                }

                var childFn = CompileFilter(child);
                combined = combined is null ? childFn : x => combined(x) && childFn(x);
            }

            if (combined is not null)
            {
                return combined;
            }
        }

        throw new InvalidOperationException($"Unsupported filter definition type: {filter.GetType().Name}");
    }

    [Fact]
    public void FullTextRewriter_LiteralAndWhitespacePhrases_RewritesToRegexOrFalse()
    {
        var specRegex = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText("a+b.c"));
        var renderedRegex = RenderFilter(MongoSpecificationEvaluator.GetFilter(specRegex)).ToString();
        renderedRegex.Should().Contain("$regularExpression").And.Contain("a\\\\+b\\\\.c").And.Contain("i").And.Contain("$ne");

        var specBlank = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText("   "));
        var filterBlank = MongoSpecificationEvaluator.GetFilter(specBlank);
        RenderFilter(filterBlank).ToString().Should().NotContain("$regularExpression");
        CompileFilter(filterBlank)(new TestDocument { Name = "anything" }).Should().BeFalse();

        var specNull = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(null!));
        var filterNull = MongoSpecificationEvaluator.GetFilter(specNull);
        RenderFilter(filterNull).ToString().Should().NotContain("$regularExpression");
        CompileFilter(filterNull)(new TestDocument { Name = "anything" }).Should().BeFalse();
    }

    [Fact]
    public void FullTextRewriter_StaticAndInstanceMemberChains_EvaluatePhraseToRegex()
    {
        var holder = new Holder();

        var specStaticField = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(StaticFieldTerm));
        RenderFilter(MongoSpecificationEvaluator.GetFilter(specStaticField)).ToString().Should().Contain("static-field");

        var specStaticProp = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(StaticPropertyTerm));
        RenderFilter(MongoSpecificationEvaluator.GetFilter(specStaticProp)).ToString().Should().Contain("static-prop");

        var specPrivateProp = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(PrivateStaticPropertyTerm));
        RenderFilter(MongoSpecificationEvaluator.GetFilter(specPrivateProp)).ToString().Should().Contain("private-static-prop");

        var specIndexer = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(holder[0]));
        RenderFilter(MongoSpecificationEvaluator.GetFilter(specIndexer)).ToString().Should().Contain("$ne");

        var specInstanceField = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(holder.FieldTerm));
        RenderFilter(MongoSpecificationEvaluator.GetFilter(specInstanceField)).ToString().Should().Contain("instance-field");

        var specInstanceProp = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(holder.PropTerm));
        RenderFilter(MongoSpecificationEvaluator.GetFilter(specInstanceProp)).ToString().Should().Contain("instance-prop");

        Holder? nullHolder = null;
        var specNullHolder = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(nullHolder!.PropTerm));
        var filterNullHolder = MongoSpecificationEvaluator.GetFilter(specNullHolder);
        var actNullHolder = () => RenderFilter(filterNullHolder);
        actNullHolder.Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<NullReferenceException>();
    }

    [Fact]
    public void FullTextRewriter_DocumentDependentExpression_FallsBackToCaseInsensitiveContains()
    {
        var spec = QuerySpec<TestDocument>.Empty.Where(d => d.Name.MatchesFullText(d.Category));
        var rendered = RenderFilter(MongoSpecificationEvaluator.GetFilter(spec)).ToString();
        rendered.Should().Contain("$ne");
    }

    [Fact]
    public void GetFilter_CursorTypesAndDirections_RenderExpectedPredicatesAndValidateContracts()
    {
        // Direct numeric comparison After & Before (must emit direct binary comparison, not IComparable.CompareTo)
        var numAfter = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.Score, 10, 5);
        var numAfterFilter = MongoSpecificationEvaluator.GetFilter(numAfter);
        RenderFilter(numAfterFilter).ToString().Should().Contain("$gt").And.Contain("10");
        ExtractExpressionGeneric(numAfterFilter).ToString().Should().NotContain("CompareTo");

        var numBefore = QuerySpec<CursorDocument>.Empty.SeekBefore(d => d.Score, 10, 5);
        RenderFilter(MongoSpecificationEvaluator.GetFilter(numBefore)).ToString().Should().Contain("$lt").And.Contain("10");

        // Combined criteria + cursor uses AND, never OR
        var combinedSpec = QuerySpec<CursorDocument>.Empty.Where(d => d.Score > 0).SeekAfter(d => d.Score, 10, 5);
        var renderedCombined = RenderFilter(MongoSpecificationEvaluator.GetFilter(combinedSpec)).ToString();
        renderedCombined.Should().Contain("$and").And.NotContain("$or");

        // String cursor uses null check + comparison
        var strAfter = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.Name!, "Bob", 5);
        var strAfterFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(strAfter));
        strAfterFn(new CursorDocument { Name = "Carol" }).Should().BeTrue();
        strAfterFn(new CursorDocument { Name = "Bob" }).Should().BeFalse();
        strAfterFn(new CursorDocument { Name = "Alice" }).Should().BeFalse();
        strAfterFn(new CursorDocument { Name = null }).Should().BeFalse();

        var strBefore = QuerySpec<CursorDocument>.Empty.SeekBefore(d => d.Name!, "Bob", 5);
        var strBeforeFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(strBefore));
        strBeforeFn(new CursorDocument { Name = "Alice" }).Should().BeTrue();
        strBeforeFn(new CursorDocument { Name = "Bob" }).Should().BeFalse();
        strBeforeFn(new CursorDocument { Name = "Carol" }).Should().BeFalse();
        strBeforeFn(new CursorDocument { Name = null }).Should().BeFalse();

        // IComparable reference type & value type fallback (Expression.GreaterThan throws InvalidOperationException)
        var compClassAfter = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.CompClass!, new ComparableValueStruct { Rank = 2 }, 5);
        var compClassAfterFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(compClassAfter));
        compClassAfterFn(new CursorDocument { CompClass = new ComparableValueStruct { Rank = 3 } }).Should().BeTrue();
        compClassAfterFn(new CursorDocument { CompClass = new ComparableValueStruct { Rank = 1 } }).Should().BeFalse();
        compClassAfterFn(new CursorDocument { CompClass = null }).Should().BeFalse();

        var compClassBefore = QuerySpec<CursorDocument>.Empty.SeekBefore(d => d.CompClass!, new ComparableValueStruct { Rank = 2 }, 5);
        var compClassBeforeFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(compClassBefore));
        compClassBeforeFn(new CursorDocument { CompClass = new ComparableValueStruct { Rank = 1 } }).Should().BeTrue();
        compClassBeforeFn(new CursorDocument { CompClass = new ComparableValueStruct { Rank = 3 } }).Should().BeFalse();

        var compStructAfter = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.CompStruct, new ComparableStructKey(5), 5);
        var compStructAfterFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(compStructAfter));
        compStructAfterFn(new CursorDocument { CompStruct = new ComparableStructKey(6) }).Should().BeTrue();
        compStructAfterFn(new CursorDocument { CompStruct = new ComparableStructKey(4) }).Should().BeFalse();

        var nullableStructAfter = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.NullableCompStruct, (ComparableStructKey?)new ComparableStructKey(5), 5);
        var nullableStructAfterFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(nullableStructAfter));
        nullableStructAfterFn(new CursorDocument { NullableCompStruct = new ComparableStructKey(6) }).Should().BeTrue();
        nullableStructAfterFn(new CursorDocument { NullableCompStruct = null }).Should().BeFalse();

        var nullableStructBefore = QuerySpec<CursorDocument>.Empty.SeekBefore(d => d.NullableCompStruct, (ComparableStructKey?)new ComparableStructKey(5), 5);
        var nullableStructBeforeFn = CompileFilter(MongoSpecificationEvaluator.GetFilter(nullableStructBefore));
        nullableStructBeforeFn(new CursorDocument { NullableCompStruct = new ComparableStructKey(4) }).Should().BeTrue();
        nullableStructBeforeFn(new CursorDocument { NullableCompStruct = null }).Should().BeFalse();

        // Non-IComparable key throws NotSupportedException
        var nonCompSpec = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.NonComp, new NonComparableKey(), 5);
        var actNonComp = () => MongoSpecificationEvaluator.GetFilter(nonCompSpec);
        actNonComp.Should().Throw<NotSupportedException>().WithMessage("*NonComparableKey*does not support relational ordering*");

        // Incompatible cursor value throws ArgumentException
        Expression<Func<CursorDocument, object?>> scoreExpr = d => d.Score;
        var badValueClause = new CursorClause<CursorDocument>(scoreExpr, "wrong", CursorDirection.After);
        var badSpec = new QuerySpec<CursorDocument> { Cursor = badValueClause };
        var actBadVal = () => MongoSpecificationEvaluator.GetFilter(badSpec);
        actBadVal.Should().Throw<ArgumentException>().WithParameterName("cursor").WithMessage("*is not compatible*");

        // Null cursor value throws ArgumentException
        var nullValueClause = new CursorClause<CursorDocument>(scoreExpr, null!, CursorDirection.After);
        var nullValSpec = new QuerySpec<CursorDocument> { Cursor = nullValueClause };
        var actNullVal = () => MongoSpecificationEvaluator.GetFilter(nullValSpec);
        actNullVal.Should().Throw<ArgumentException>().WithParameterName("cursor").WithMessage("*cannot be null*");
    }

    [Fact]
    public void GetSort_CursorAndOrderClauseCombinations_ResolveDirectionCorrectly()
    {
        var cursorOnlyAfter = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.Score, 1, 5);
        RenderSort(MongoSpecificationEvaluator.GetSort(cursorOnlyAfter)!)["Score"].AsInt32.Should().Be(1);

        var cursorOnlyBefore = QuerySpec<CursorDocument>.Empty.SeekBefore(d => d.Score, 1, 5);
        RenderSort(MongoSpecificationEvaluator.GetSort(cursorOnlyBefore)!)["Score"].AsInt32.Should().Be(-1);

        // OrderBy ascending on same key as SeekBefore -> flips to descending (-1)
        var sameKeyBefore = QuerySpec<CursorDocument>.Empty
            .OrderBy(d => d.Score)
            .ThenBy(d => d.Id)
            .SeekBefore(d => d.Score, 1, 5);
        var sameKeySort = RenderSort(MongoSpecificationEvaluator.GetSort(sameKeyBefore)!);
        sameKeySort["Score"].AsInt32.Should().Be(-1);
        sameKeySort["_id"].AsInt32.Should().Be(1);

        // OrderBy ascending on different key from SeekBefore -> stays ascending (1)
        var diffKeyBefore = QuerySpec<CursorDocument>.Empty
            .OrderBy(d => d.Id)
            .SeekBefore(d => d.Score, 1, 5);
        RenderSort(MongoSpecificationEvaluator.GetSort(diffKeyBefore)!)["_id"].AsInt32.Should().Be(1);
    }

    [Fact]
    public void ApplySpecification_DistinctAndTag_EnforcesDistinctRejectionAndSetsComment()
    {
        var distinctSpec = QuerySpec<TestDocument>.Empty.Distinct();
        var findFluent = Substitute.For<IFindFluent<TestDocument, TestDocument>>();

        var actDistinct = () => findFluent.ApplySpecification(distinctSpec);
        actDistinct.Should().Throw<NotSupportedException>().WithMessage("*Distinct*");

        var options = new FindOptions<TestDocument, TestDocument>();
        findFluent.Options.Returns(options);
        var taggedSpec = QuerySpec<TestDocument>.Empty.TagWith("trace-mongo-tag");
        findFluent.ApplySpecification(taggedSpec);
        options.Comment.Should().Be("trace-mongo-tag");

        var blankTagFluent = Substitute.For<IFindFluent<TestDocument, TestDocument>>();
        var blankOptions = new FindOptions<TestDocument, TestDocument>();
        blankTagFluent.Options.Returns(blankOptions);
        blankTagFluent.ApplySpecification(new QuerySpec<TestDocument> { Tag = "   " });
        blankOptions.Comment.Should().BeNull();

        var nullOptionsFluent = Substitute.For<IFindFluent<TestDocument, TestDocument>>();
        nullOptionsFluent.Options.Returns((FindOptions<TestDocument, TestDocument>?)null);
        nullOptionsFluent.ApplySpecification(taggedSpec).Should().BeSameAs(nullOptionsFluent);
    }

    [Fact]
    public async Task CountDocumentsAsync_WithCursor_StripsCursorWhileRetainingCriteria()
    {
        var collection = Substitute.For<IMongoCollection<CursorDocument>>();
        FilterDefinition<CursorDocument>? capturedWithCursor = null;
        FilterDefinition<CursorDocument>? capturedNoCursor = null;

        collection.CountDocumentsAsync(
            Arg.Do<FilterDefinition<CursorDocument>>(f =>
            {
                if (capturedWithCursor is null) capturedWithCursor = f;
                else capturedNoCursor = f;
            }),
            Arg.Any<CountOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(3L));

        var spec = QuerySpec<CursorDocument>.Empty
            .Where(d => d.Score > 0)
            .SeekAfter(d => d.Score, 5, 10);
        await collection.CountDocumentsAsync(spec);

        var criteriaOnly = RenderFilter(capturedWithCursor!).ToString();
        criteriaOnly.Should().Contain("Score").And.Contain("0").And.NotContain("5");

        var noCursorSpec = QuerySpec<CursorDocument>.Empty.Where(d => d.Score > 0);
        await collection.CountDocumentsAsync(noCursorSpec);
        RenderFilter(capturedNoCursor!).ToString().Should().Contain("Score");
    }

    [Fact]
    public async Task MongoSpecificationExtensions_DistinctTagTakeAndAsyncSyncContext_EnforceContracts()
    {
        var collection = Substitute.For<IMongoCollection<TestDocument>>();
        var distinctSpec = QuerySpec<TestDocument>.Empty.Distinct();

        await FluentActions.Awaiting(() => collection.CountDocumentsAsync(distinctSpec))
            .Should().ThrowExactlyAsync<NotSupportedException>()
            .WithMessage("*Distinct document counts are not supported*");

        collection.CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<CountOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(7L));

        var taggedSpec = QuerySpec<TestDocument>.Empty.TagWith("count-tag");
        (await collection.CountDocumentsAsync(taggedSpec)).Should().Be(7L);
        await collection.Received(1).CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<CountOptions?>(o => o != null && o.Comment == "count-tag"),
            Arg.Any<CancellationToken>());

        var untaggedSpec = QuerySpec<TestDocument>.Empty;
        await collection.CountDocumentsAsync(untaggedSpec);
        await collection.Received(1).CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<CountOptions?>(o => o == null),
            Arg.Any<CancellationToken>());

        // FirstOrDefaultAsync preserves explicit TakeCount when present, else applies Take(1)
        var cursor = Substitute.For<IAsyncCursor<TestDocument>>();
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(cursor));

        await collection.FirstOrDefaultAsync(QuerySpec<TestDocument>.Empty);
        await collection.Received(1).FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 1 && o.Skip == null),
            Arg.Any<CancellationToken>());

        await collection.FirstOrDefaultAsync(QuerySpec<TestDocument>.Empty.Take(5));
        await collection.Received(2).FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 1 && o.Skip == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MongoReadRepository_AllMethodsAndEdgeGuards_WorkDeterministically()
    {
        var collection = Substitute.For<IMongoCollection<TestDocument>>();
        var repo = new MongoReadRepository<TestDocument>(collection);

        // GetByIdAsync null & cancelled
        await FluentActions.Awaiting(() => repo.GetByIdAsync<string>(null!)).Should().ThrowExactlyAsync<ArgumentNullException>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await FluentActions.Awaiting(() => repo.GetByIdAsync("id-1", cts.Token)).Should().ThrowAsync<OperationCanceledException>();

        // GetByIdAsync valid (verify _id filter field)
        var cursorById = Substitute.For<IAsyncCursor<TestDocument>>();
        cursorById.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        cursorById.Current.Returns([new TestDocument { Id = "id-1", Name = "One" }]);
        FilterDefinition<TestDocument>? capturedIdFilter = null;
        collection.FindAsync(
            Arg.Do<FilterDefinition<TestDocument>>(f => capturedIdFilter = f),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(cursorById));

        var byId = await repo.GetByIdAsync("id-1");
        byId.Should().NotBeNull();
        byId!.Id.Should().Be("id-1");
        RenderFilter(capturedIdFilter!).ToString().Should().Contain("\"_id\"").And.Contain("\"id-1\"");

        // Projected ListAsync guards & happy path
        await FluentActions.Awaiting(() => repo.ListAsync((QuerySpec<TestDocument, string>)null!)).Should().ThrowExactlyAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.ListAsync(QuerySpec<TestDocument, string>.Empty))
            .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("*Selector must not be null*");
        await FluentActions.Awaiting(() => repo.ListAsync(QuerySpec<TestDocument, string>.Empty.Select(d => d.Name).Distinct()))
            .Should().ThrowExactlyAsync<NotSupportedException>().WithMessage("*Distinct projected queries*");

        var projCursor = Substitute.For<IAsyncCursor<string>>();
        projCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        projCursor.Current.Returns(["Alpha", "Beta"]);
        FilterDefinition<TestDocument>? capturedProjFilter = null;
        FindOptions<TestDocument, string>? capturedProjOptions = null;
        collection.FindAsync(
            Arg.Do<FilterDefinition<TestDocument>>(f => capturedProjFilter = f),
            Arg.Do<FindOptions<TestDocument, string>>(o => capturedProjOptions = o),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(projCursor));

        var projSpec = QuerySpec<TestDocument, string>.Empty
            .Where(d => d.IsActive)
            .OrderBy(d => d.Name)
            .Page(1, 5)
            .TagWith("proj-tag")
            .Select(d => d.Name);
        var projResults = await repo.ListAsync(projSpec);
        projResults.Should().Equal("Alpha", "Beta");
        RenderFilter(capturedProjFilter!).ToString().Should().Contain("IsActive");
        capturedProjOptions!.Limit.Should().Be(5);
        capturedProjOptions.Skip.Should().Be(0);
        capturedProjOptions.Comment.Should().Be("proj-tag");
        capturedProjOptions.Sort.Should().NotBeNull();

        // SingleOrDefaultAsync: null, 0, 1, 2, Take(1), Take(2), Take(5), Empty
        collection.ClearReceivedCalls();
        await FluentActions.Awaiting(() => repo.SingleOrDefaultAsync(null!)).Should().ThrowExactlyAsync<ArgumentNullException>();

        var emptyCursor = Substitute.For<IAsyncCursor<TestDocument>>();
        emptyCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(emptyCursor));
        (await repo.SingleOrDefaultAsync(QuerySpec<TestDocument>.Empty.Take(1))).Should().BeNull();
        await collection.Received(1).FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 1),
            Arg.Any<CancellationToken>());

        emptyCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        (await repo.SingleOrDefaultAsync(QuerySpec<TestDocument>.Empty.Take(2))).Should().BeNull();
        await collection.Received().FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 2),
            Arg.Any<CancellationToken>());

        var singleCursor = Substitute.For<IAsyncCursor<TestDocument>>();
        singleCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        singleCursor.Current.Returns([new TestDocument { Id = "1", Name = "Solo" }]);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(singleCursor));
        (await repo.SingleOrDefaultAsync(QuerySpec<TestDocument>.Empty.Take(5)))!.Name.Should().Be("Solo");
        await collection.Received().FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 2),
            Arg.Any<CancellationToken>());

        var multiCursor = Substitute.For<IAsyncCursor<TestDocument>>();
        multiCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        multiCursor.Current.Returns([new TestDocument { Id = "1" }, new TestDocument { Id = "2" }]);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(multiCursor));
        await FluentActions.Awaiting(() => repo.SingleOrDefaultAsync(QuerySpec<TestDocument>.Empty))
            .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("*more than one matching element*");
        await collection.Received(3).FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 2),
            Arg.Any<CancellationToken>());

        // CountAsync checked overflow & LongCountAsync & AnyAsync
        collection.CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<CountOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult((long)int.MaxValue + 1L));
        await FluentActions.Awaiting(() => repo.CountAsync(QuerySpec<TestDocument>.Empty))
            .Should().ThrowExactlyAsync<OverflowException>();

        await FluentActions.Awaiting(() => repo.LongCountAsync(null!)).Should().ThrowExactlyAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.AnyAsync(null!)).Should().ThrowExactlyAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.AnyAsync(QuerySpec<TestDocument>.Empty.Distinct()))
            .Should().ThrowExactlyAsync<NotSupportedException>().WithMessage("*Distinct existence checks*");

        collection.CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<CountOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(1L), Task.FromResult(0L));

        (await repo.AnyAsync(QuerySpec<TestDocument>.Empty.TagWith("any-tag"))).Should().BeTrue();
        await collection.Received(1).CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<CountOptions>(o => o.Limit == 1 && o.Comment == "any-tag"),
            Arg.Any<CancellationToken>());

        (await repo.AnyAsync(new QuerySpec<TestDocument> { Tag = "   " })).Should().BeFalse();
        await collection.Received(1).CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<CountOptions>(o => o.Limit == 1 && o.Comment == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MongoExtensionsAndRepository_AsyncContinuations_DoNotCaptureSynchronizationContext()
    {
        var syncCtx = new RecordingSynchronizationContext();
        var prev = SynchronizationContext.Current;
        var collection = Substitute.For<IMongoCollection<TestDocument>>();
        var repo = new MongoReadRepository<TestDocument>(collection);

        // CountDocumentsAsync / CountAsync / AnyAsync
        var tcsCount = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<CountOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => tcsCount.Task);

        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pCount = repo.CountAsync(QuerySpec<TestDocument>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcsCount.SetResult(3L);
        (await pCount).Should().Be(3);

        var tcsAny = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.CountDocumentsAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<CountOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => tcsAny.Task);

        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pAny = repo.AnyAsync(QuerySpec<TestDocument>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcsAny.SetResult(1L);
        (await pAny).Should().BeTrue();

        // FindAsync / ListAsync (both ToCursorAsync AND cursor.ToListAsync!)
        var cursorTcs = new TaskCompletionSource<IAsyncCursor<TestDocument>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var moveNextTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => cursorTcs.Task);

        var cursor = Substitute.For<IAsyncCursor<TestDocument>>();
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(_ => moveNextTcs.Task, _ => Task.FromResult(false));
        cursor.Current.Returns([new TestDocument { Id = "1", Name = "One" }]);

        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pList = repo.ListAsync(QuerySpec<TestDocument>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        cursorTcs.SetResult(cursor);
        moveNextTcs.SetResult(true);
        (await pList).Should().ContainSingle();

        // SingleOrDefaultAsync
        var singleCursorTcs = new TaskCompletionSource<IAsyncCursor<TestDocument>>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => singleCursorTcs.Task);
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pSingle = repo.SingleOrDefaultAsync(QuerySpec<TestDocument>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        singleCursorTcs.SetResult(cursor);
        (await pSingle)!.Id.Should().Be("1");

        // GetByIdAsync & FirstOrDefaultAsync
        var byIdTcs = new TaskCompletionSource<IAsyncCursor<TestDocument>>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => byIdTcs.Task);
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pById = repo.GetByIdAsync("1");
        SynchronizationContext.SetSynchronizationContext(prev);
        byIdTcs.SetResult(cursor);
        (await pById)!.Id.Should().Be("1");

        var firstTcs = new TaskCompletionSource<IAsyncCursor<TestDocument>>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, TestDocument>>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => firstTcs.Task);
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(true), Task.FromResult(false));
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pFirst = collection.FirstOrDefaultAsync(QuerySpec<TestDocument>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        firstTcs.SetResult(cursor);
        (await pFirst)!.Id.Should().Be("1");

        // Projected ListAsync (both ToCursorAsync AND cursor.ToListAsync!)
        var projCursorTcs = new TaskCompletionSource<IAsyncCursor<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var projMoveNextTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        collection.FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Any<FindOptions<TestDocument, string>>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => projCursorTcs.Task);
        var projCursor = Substitute.For<IAsyncCursor<string>>();
        projCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(_ => projMoveNextTcs.Task, _ => Task.FromResult(false));
        projCursor.Current.Returns(["One"]);

        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var pProj = repo.ListAsync(QuerySpec<TestDocument, string>.Empty.Select(d => d.Name));
        SynchronizationContext.SetSynchronizationContext(prev);
        projCursorTcs.SetResult(projCursor);
        projMoveNextTcs.SetResult(true);
        (await pProj).Should().Equal("One");

        syncCtx.PostCount.Should().Be(0);
    }

    private static class FakeFullTextHelper
    {
        public static bool MatchesFullText(string? source, string? phrase) => source is not null && phrase is not null && source.Contains(phrase);
    }

    private sealed class NestedHolder
    {
        public Holder Inner { get; } = new();
    }

    private static LambdaExpression ExtractExpression(FilterDefinition<TestDocument> filter)
        => ExtractExpressionGeneric(filter);

    private static LambdaExpression ExtractExpressionGeneric<T>(FilterDefinition<T> filter)
    {
        if (filter is ExpressionFilterDefinition<T> exprDef)
        {
            return exprDef.Expression;
        }

        var filtersField = filter.GetType().GetField("_filters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (filtersField?.GetValue(filter) is IEnumerable<FilterDefinition<T>> children)
        {
            foreach (var child in children)
            {
                if (child.GetType().Name.StartsWith("EmptyFilterDefinition", StringComparison.Ordinal))
                {
                    continue;
                }

                return ExtractExpressionGeneric(child);
            }
        }

        throw new InvalidOperationException($"Unsupported filter definition type: {filter.GetType().Name}");
    }

    private static LambdaExpression RewriteViaFilter(Expression<Func<TestDocument, bool>> predicate)
        => ExtractExpression(MongoSpecificationEvaluator.GetFilter(QuerySpec<TestDocument>.Empty.Where(predicate)));

    [Fact]
    public void MongoFullTextRewriter_DirectAstAndEdgeCases_KillAllRewriterMutants()
    {
        // Same method name, 2 args, non-FullTextExtensions declaring type -> unchanged
        var rewrittenFake = RewriteViaFilter(d => FakeFullTextHelper.MatchesFullText(d.Name, "abc"));
        ((MethodCallExpression)rewrittenFake.Body).Method.DeclaringType.Should().Be(typeof(FakeFullTextHelper));

        // Wrong method name, 2 args -> unchanged
        var rewrittenConcat = RewriteViaFilter(d => string.Concat(d.Name, "abc").Length > 0);
        rewrittenConcat.ToString().Should().Contain("Concat");

        // Convert unary wrapping string constant -> evaluates phrase to regex
        object boxedStr = "hello.world";
        var rewrittenConv = RewriteViaFilter(d => d.Name.MatchesFullText((string?)boxedStr!));
        rewrittenConv.ToString().Should().Contain("IsMatch").And.Contain("hello\\.world");

        // Convert wrapping non-string -> falls back to Contains (does not treat int as regex string!)
        object boxedInt = 12345;
        var rewrittenInt = RewriteViaFilter(d => d.Name.MatchesFullText((string)(object)boxedInt));
        rewrittenInt.ToString().Should().Contain("Contains").And.NotContain("IsMatch");

        // Double Convert unary wrapping closure member -> kills `continue;` mutation in TryEvaluateString
        var docParam = Expression.Parameter(typeof(TestDocument), "d");
        var matchesMethod = typeof(FullTextExtensions).GetMethod(nameof(FullTextExtensions.MatchesFullText))!;
        var holderField = Expression.Field(Expression.Constant(new Holder()), nameof(Holder.FieldTerm));
        var doubleConverted = Expression.Convert(Expression.Convert(holderField, typeof(object)), typeof(string));
        var doubleConvLambda = Expression.Lambda<Func<TestDocument, bool>>(
            Expression.Call(matchesMethod, Expression.Property(docParam, nameof(TestDocument.Name)), doubleConverted),
            docParam);
        RewriteViaFilter(doubleConvLambda).ToString().Should().Contain("IsMatch").And.Contain("instance-field");

        // Multi-hop instance chain + static field/prop -> Regex.IsMatch
        var nested = new NestedHolder();
        RewriteViaFilter(d => d.Name.MatchesFullText(nested.Inner.FieldTerm))
            .ToString().Should().Contain("IsMatch").And.Contain("instance-field");
        RewriteViaFilter(d => d.Name.MatchesFullText(StaticFieldTerm))
            .ToString().Should().Contain("IsMatch");
        RewriteViaFilter(d => d.Name.MatchesFullText(StaticPropertyTerm))
            .ToString().Should().Contain("IsMatch");

        // Null target on instance field/prop -> falls back cleanly to Contains (no throw during GetFilter)
        Holder? nullHolder = null;
        RewriteViaFilter(d => d.Name.MatchesFullText(nullHolder!.FieldTerm))
            .ToString().Should().Contain("Contains").And.NotContain("IsMatch");
        RewriteViaFilter(d => d.Name.MatchesFullText(nullHolder!.PropTerm))
            .ToString().Should().Contain("Contains").And.NotContain("IsMatch");
    }

    [Fact]
    public async Task MongoRepositoryAndExtensions_AdditionalGuardsLimitsAndToListSyncCtx_KillRemainingMutants()
    {
        var collection = Substitute.For<IMongoCollection<TestDocument>>();
        var repo = new MongoReadRepository<TestDocument>(collection);

        static string FirstMongoFrame(Exception ex)
            => ex.StackTrace!.Split('\n').First(static l => l.Contains("EricksonLopez.Specification.MongoDB.", StringComparison.Ordinal));

        var exRepoList = await Assert.ThrowsAsync<ArgumentNullException>(() => repo.ListAsync((QuerySpec<TestDocument>)null!));
        FirstMongoFrame(exRepoList).Should().Contain("MongoReadRepository");
        var exRepoFirst = Assert.Throws<ArgumentNullException>(() => { _ = repo.FirstOrDefaultAsync(null!); });
        exRepoFirst.ParamName.Should().Be("specification");
        var exRepoCount = await Assert.ThrowsAsync<ArgumentNullException>(() => repo.CountAsync(null!));
        FirstMongoFrame(exRepoCount).Should().Contain("MongoReadRepository");
        var exRepoLong = Assert.Throws<ArgumentNullException>(() => { _ = repo.LongCountAsync(null!); });
        exRepoLong.ParamName.Should().Be("specification");

        var exExtFind1 = await Assert.ThrowsAsync<ArgumentNullException>(() => MongoSpecificationExtensions.FindAsync<TestDocument>(null!, QuerySpec<TestDocument>.Empty));
        exExtFind1.ParamName.Should().Be("collection");
        FirstMongoFrame(exExtFind1).Should().Contain("MongoSpecificationExtensions");
        var exExtFind2 = await Assert.ThrowsAsync<ArgumentNullException>(() => collection.FindAsync((QuerySpec<TestDocument>)null!));
        exExtFind2.ParamName.Should().Be("specification");
        FirstMongoFrame(exExtFind2).Should().Contain("MongoSpecificationExtensions");
        var exExtFirst1 = await Assert.ThrowsAsync<ArgumentNullException>(() => MongoSpecificationExtensions.FirstOrDefaultAsync<TestDocument>(null!, QuerySpec<TestDocument>.Empty));
        exExtFirst1.ParamName.Should().Be("collection");
        FirstMongoFrame(exExtFirst1).Should().Contain("MongoSpecificationExtensions");
        var exExtFirst2 = await Assert.ThrowsAsync<ArgumentNullException>(() => collection.FirstOrDefaultAsync((QuerySpec<TestDocument>)null!));
        exExtFirst2.ParamName.Should().Be("specification");
        FirstMongoFrame(exExtFirst2).Should().Contain("MongoSpecificationExtensions");

        var exEvalFind = Assert.Throws<ArgumentNullException>(() => MongoSpecificationEvaluator.Find(collection, null!));
        exEvalFind.ParamName.Should().Be("specification");
        FirstMongoFrame(exEvalFind).Should().Contain(".Find[");

        collection.CountDocumentsAsync(Arg.Any<FilterDefinition<TestDocument>>(), Arg.Any<CountOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(42L));
        (await repo.LongCountAsync(QuerySpec<TestDocument>.Empty)).Should().Be(42L);

        // FirstOrDefaultAsync preserves explicit Take(5) vs defaults to Limit=1 when TakeCount is null
        var cursor = Substitute.For<IAsyncCursor<TestDocument>>();
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        collection.FindAsync(Arg.Any<FilterDefinition<TestDocument>>(), Arg.Any<FindOptions<TestDocument, TestDocument>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(cursor));

        collection.ClearReceivedCalls();
        await collection.FirstOrDefaultAsync(QuerySpec<TestDocument>.Empty);
        await collection.Received(1).FindAsync(
            Arg.Any<FilterDefinition<TestDocument>>(),
            Arg.Is<FindOptions<TestDocument, TestDocument>>(o => o.Limit == 1),
            Arg.Any<CancellationToken>());

        // Non-nullable ComparableStructKey must NOT emit redundant Convert(d.CompStruct, ComparableStructKey)
        var nonNullStructSpec = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.CompStruct, new ComparableStructKey(5), 5);
        var nonNullExprFilter = MongoSpecificationEvaluator.GetFilter(nonNullStructSpec);
        var nonNullCompFilter = (ExpressionFilterDefinition<CursorDocument>)((IEnumerable<FilterDefinition<CursorDocument>>)nonNullExprFilter.GetType().GetField("_filters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(nonNullExprFilter)!).Last();
        nonNullCompFilter.Expression.ToString().Should().Contain("CompareTo").And.NotContain("Convert(d.CompStruct, ComparableStructKey)");

        // Synchronous ToCursorAsync + async MoveNextAsync so ToListAsync().ConfigureAwait(false) observes SynchronizationContext!
        var syncCtx = new RecordingSynchronizationContext();
        var prev = SynchronizationContext.Current;
        var m1 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asyncCursor = Substitute.For<IAsyncCursor<TestDocument>>();
        asyncCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(_ => m1.Task, _ => Task.FromResult(false));
        asyncCursor.Current.Returns([new TestDocument { Id = "x" }]);
        collection.FindAsync(Arg.Any<FilterDefinition<TestDocument>>(), Arg.Any<FindOptions<TestDocument, TestDocument>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(asyncCursor));

        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var tFind = collection.FindAsync(QuerySpec<TestDocument>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        m1.SetResult(true);
        (await tFind).Should().ContainSingle();

        var m2 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var projCursor = Substitute.For<IAsyncCursor<string>>();
        projCursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(_ => m2.Task, _ => Task.FromResult(false));
        projCursor.Current.Returns(["y"]);
        collection.FindAsync(Arg.Any<FilterDefinition<TestDocument>>(), Arg.Any<FindOptions<TestDocument, string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(projCursor));

        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var tProj = repo.ListAsync(QuerySpec<TestDocument, string>.Empty.Select(d => d.Name));
        SynchronizationContext.SetSynchronizationContext(prev);
        m2.SetResult(true);
        (await tProj).Should().Equal("y");

        syncCtx.PostCount.Should().Be(0);

        // Verify Nullable<ComparableStructKey> cursor expression unboxes to underlyingType before IComparable
        var nullableStructSpec = QuerySpec<CursorDocument>.Empty.SeekAfter(d => d.NullableCompStruct, (ComparableStructKey?)new ComparableStructKey(5), 5);
        var exprFilter = MongoSpecificationEvaluator.GetFilter(nullableStructSpec);
        exprFilter.ToString().Should().NotBeNullOrEmpty();
        var compFilter = (ExpressionFilterDefinition<CursorDocument>)((IEnumerable<FilterDefinition<CursorDocument>>)exprFilter.GetType().GetField("_filters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(exprFilter)!).Last();
        compFilter.Expression.ToString().Should().Contain("Convert(d.NullableCompStruct, ComparableStructKey)");
    }
}
