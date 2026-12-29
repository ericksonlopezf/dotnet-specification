// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Result;
using Xunit;

namespace EricksonLopez.Specification.Tests;

public sealed class ReadRepositoryResultExtensionsTests
{
    private sealed class FakeRepository<T> : IReadRepository<T> where T : class
    {
        public T? SingleItem { get; set; }
        public IReadOnlyList<T> ListItems { get; set; } = [];
        public bool ThrowCancellation { get; set; }
        public bool ThrowInvalidOperation { get; set; }
        public bool ThrowGeneric { get; set; }

        public Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) where TId : notnull
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(SingleItem);
        }

        public Task<T?> FirstOrDefaultAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(SingleItem);
        }

        public Task<T?> SingleOrDefaultAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(SingleItem);
        }

        public Task<IReadOnlyList<T>> ListAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(ListItems);
        }

        public Task<IReadOnlyList<TResult>> ListAsync<TResult>(QuerySpec<T, TResult> specification, CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(ProjectedItems as IReadOnlyList<TResult> ?? []);
        }

        public Task<int> CountAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(ListItems.Count);
        }

        public Task<bool> AnyAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation) throw new OperationCanceledException();
            if (ThrowInvalidOperation) throw new InvalidOperationException("DB invalid operation");
            if (ThrowGeneric) throw new Exception("DB connection failed");
            return Task.FromResult(ListItems.Count > 0);
        }

        public object? ProjectedItems { get; set; }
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

    private sealed class CapturingFakeRepository<T> : IReadRepository<T> where T : class
    {
        public QuerySpec<T>? CapturedListSpec { get; private set; }
        public IReadOnlyList<T> ListItems { get; set; } = [];
        public Func<Task<T?>>? OnFirstOrDefaultAsync { get; set; }
        public Func<Task<T?>>? OnGetByIdAsync { get; set; }
        public Func<Task<IReadOnlyList<T>>>? OnListAsync { get; set; }
        public Func<Task<IReadOnlyList<string>>>? OnProjectedListAsync { get; set; }
        public Func<Task<int>>? OnCountAsync { get; set; }
        public Func<Task<bool>>? OnAnyAsync { get; set; }
        public Exception? ExceptionToThrow { get; set; }

        public Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) where TId : notnull
        {
            if (ExceptionToThrow is not null) throw ExceptionToThrow;
            return OnGetByIdAsync is not null ? OnGetByIdAsync() : Task.FromResult<T?>(null);
        }

        public Task<T?> FirstOrDefaultAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow is not null) throw ExceptionToThrow;
            return OnFirstOrDefaultAsync is not null ? OnFirstOrDefaultAsync() : Task.FromResult<T?>(null);
        }

        public Task<T?> SingleOrDefaultAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
            => Task.FromResult<T?>(null);

        public Task<IReadOnlyList<T>> ListAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            CapturedListSpec = specification;
            if (ExceptionToThrow is not null) throw ExceptionToThrow;
            return OnListAsync is not null ? OnListAsync() : Task.FromResult(ListItems);
        }

        public Task<IReadOnlyList<TResult>> ListAsync<TResult>(QuerySpec<T, TResult> specification, CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow is not null) throw ExceptionToThrow;
            if (OnProjectedListAsync is not null)
            {
                return (Task<IReadOnlyList<TResult>>)(object)OnProjectedListAsync();
            }
            return Task.FromResult<IReadOnlyList<TResult>>([]);
        }

        public Task<int> CountAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow is not null) throw ExceptionToThrow;
            return OnCountAsync is not null ? OnCountAsync() : Task.FromResult(ListItems.Count);
        }

        public Task<bool> AnyAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow is not null) throw ExceptionToThrow;
            return OnAnyAsync is not null ? OnAnyAsync() : Task.FromResult(ListItems.Count > 0);
        }
    }

    public sealed class Item
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
    }

    [Fact]
    public async Task ExtensionMethods_NullRepository_ThrowsArgumentNullException()
    {
        IReadRepository<Item> repo = null!;
        var spec = QuerySpec<Item>.Empty;

        var act1 = () => repo.FirstOrDefaultResultAsync(spec);
        await act1.Should().ThrowAsync<ArgumentNullException>();

        var act2 = () => repo.ListResultAsync(spec);
        await act2.Should().ThrowAsync<ArgumentNullException>();

        var act3 = () => repo.SingleOrDefaultResultAsync(spec);
        await act3.Should().ThrowAsync<ArgumentNullException>();

        var act4 = () => repo.GetByIdResultAsync(42);
        await act4.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task FirstOrDefaultResultAsync_Found_ReturnsSuccess()
    {
        var repo = new FakeRepository<Item> { SingleItem = new Item { Id = 1, Name = "Item 1" } };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.FirstOrDefaultResultAsync(spec);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Item 1");
    }

    [Fact]
    public async Task FirstOrDefaultResultAsync_NotFound_ReturnsNotFoundFailure()
    {
        var repo = new FakeRepository<Item> { SingleItem = null };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.FirstOrDefaultResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Item.NotFound");
        result.Error.Description.Should().Be("No Item found matching the specification.");
    }

    [Fact]
    public async Task FirstOrDefaultResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };
        var spec = QuerySpec<Item>.Empty;

        var act = () => repo.FirstOrDefaultResultAsync(spec);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task FirstOrDefaultResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.FirstOrDefaultResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task ListResultAsync_MatchingEntities_ReturnsList()
    {
        var repo = new FakeRepository<Item>
        {
            ListItems = new List<Item> { new() { Id = 1 }, new() { Id = 2 } }
        };

        var result = await repo.ListResultAsync(QuerySpec<Item>.Empty);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
    }

    [Fact]
    public async Task ListResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };
        var spec = QuerySpec<Item>.Empty;

        var act = () => repo.ListResultAsync(spec);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ListResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.ListResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task SingleOrDefaultResultAsync_Found_ReturnsSuccess()
    {
        var repo = new FakeRepository<Item> { ListItems = [new Item { Id = 1, Name = "Item 1" }] };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.SingleOrDefaultResultAsync(spec);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Item 1");
    }

    [Fact]
    public async Task SingleOrDefaultResultAsync_NotFound_ReturnsNotFoundFailure()
    {
        var repo = new FakeRepository<Item> { SingleItem = null };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.SingleOrDefaultResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Item.NotFound");
        result.Error.Description.Should().Be("No Item found matching the specification.");
    }

    [Fact]
    public async Task SingleOrDefaultResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };
        var spec = QuerySpec<Item>.Empty;

        var act = () => repo.SingleOrDefaultResultAsync(spec);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task SingleOrDefaultResultAsync_MultipleMatches_ReturnsConflictFailure()
    {
        var repo = new FakeRepository<Item>
        {
            ListItems = [new Item { Id = 1, Name = "A" }, new Item { Id = 2, Name = "B" }]
        };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.SingleOrDefaultResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.MultipleMatches");
        result.Error.Description.Should().Be("Multiple entities found matching the specification.");
    }

    [Fact]
    public async Task SingleOrDefaultResultAsync_InvalidOperationException_ReturnsDatabaseErrorNotConflict()
    {
        var repo = new FakeRepository<Item> { ThrowInvalidOperation = true };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.SingleOrDefaultResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task SingleOrDefaultResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };
        var spec = QuerySpec<Item>.Empty;

        var result = await repo.SingleOrDefaultResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task GetByIdResultAsync_Found_ReturnsSuccess()
    {
        var repo = new FakeRepository<Item> { SingleItem = new Item { Id = 42, Name = "Item 42" } };

        var result = await repo.GetByIdResultAsync(42);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Item 42");
    }

    [Fact]
    public async Task GetByIdResultAsync_NotFound_ReturnsNotFoundFailure()
    {
        var repo = new FakeRepository<Item> { SingleItem = null };

        var result = await repo.GetByIdResultAsync(42);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Item.NotFound");
        result.Error.Description.Should().Be("No Item found with ID 42.");
    }

    [Fact]
    public async Task GetByIdResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };

        var act = () => repo.GetByIdResultAsync(42);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task GetByIdResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };

        var result = await repo.GetByIdResultAsync(42);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task ExtensionMethods_NullSpecificationOrId_ThrowsArgumentNullException()
    {
        var repo = new FakeRepository<Item>();
        QuerySpec<Item> nullSpec = null!;
        QuerySpec<Item, string> nullProjectedSpec = null!;
        IReadRepository<Item> nullRepo = null!;
        var projectedSpec = QuerySpec<Item, string>.Empty.Select(x => x.Name);

        await FluentActions.Awaiting(() => repo.FirstOrDefaultResultAsync(nullSpec)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.ListResultAsync(nullSpec)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.ListResultAsync(nullProjectedSpec)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => nullRepo.ListResultAsync(projectedSpec)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.SingleOrDefaultResultAsync(nullSpec)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.GetByIdResultAsync<Item, string>(null!)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => nullRepo.CountResultAsync(QuerySpec<Item>.Empty)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.CountResultAsync(nullSpec)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => nullRepo.AnyResultAsync(QuerySpec<Item>.Empty)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => repo.AnyResultAsync(nullSpec)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task ProjectedListResultAsync_MatchingEntities_ReturnsProjectedList()
    {
        var repo = new FakeRepository<Item>
        {
            ProjectedItems = new List<string> { "Alpha", "Beta" }
        };
        var spec = QuerySpec<Item, string>.Empty.Select(x => x.Name);

        var result = await repo.ListResultAsync(spec);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal("Alpha", "Beta");
    }

    [Fact]
    public async Task ProjectedListResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };
        var spec = QuerySpec<Item, string>.Empty.Select(x => x.Name);

        var act = () => repo.ListResultAsync(spec);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ProjectedListResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };
        var spec = QuerySpec<Item, string>.Empty.Select(x => x.Name);

        var result = await repo.ListResultAsync(spec);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Theory]
    [InlineData(null, 2, null)]
    [InlineData(1, 1, null)]
    [InlineData(2, 2, null)]
    [InlineData(3, 2, null)]
    public async Task SingleOrDefaultResultAsync_TakeCountBoundary_CapsProbeTakeAtTwo(int? inputTake, int expectedTake, int? expectedSkip)
    {
        var repo = new CapturingFakeRepository<Item>
        {
            ListItems = [new Item { Id = 1, Name = "Item 1" }]
        };
        var spec = inputTake.HasValue ? QuerySpec<Item>.Empty.Take(inputTake.Value) : QuerySpec<Item>.Empty;

        var result = await repo.SingleOrDefaultResultAsync(spec);

        result.IsSuccess.Should().BeTrue();
        repo.CapturedListSpec.Should().NotBeNull();
        repo.CapturedListSpec!.TakeCount.Should().Be(expectedTake);
        repo.CapturedListSpec.SkipCount.Should().Be(expectedSkip);
    }

    [Fact]
    public async Task CountResultAsync_MatchingEntities_ReturnsCount()
    {
        var repo = new FakeRepository<Item>
        {
            ListItems = [new Item { Id = 1 }, new Item { Id = 2 }, new Item { Id = 3 }]
        };

        var result = await repo.CountResultAsync(QuerySpec<Item>.Empty);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(3);
    }

    [Fact]
    public async Task CountResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };

        var act = () => repo.CountResultAsync(QuerySpec<Item>.Empty);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task CountResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };

        var result = await repo.CountResultAsync(QuerySpec<Item>.Empty);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task AnyResultAsync_MatchingEntities_ReturnsTrue()
    {
        var repo = new FakeRepository<Item>
        {
            ListItems = [new Item { Id = 1 }]
        };

        var result = await repo.AnyResultAsync(QuerySpec<Item>.Empty);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task AnyResultAsync_Empty_ReturnsFalse()
    {
        var repo = new FakeRepository<Item>();

        var result = await repo.AnyResultAsync(QuerySpec<Item>.Empty);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task AnyResultAsync_OperationCanceled_RethrowsException()
    {
        var repo = new FakeRepository<Item> { ThrowCancellation = true };

        var act = () => repo.AnyResultAsync(QuerySpec<Item>.Empty);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AnyResultAsync_GenericException_ReturnsFailure()
    {
        var repo = new FakeRepository<Item> { ThrowGeneric = true };

        var result = await repo.AnyResultAsync(QuerySpec<Item>.Empty);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Database.Error");
        result.Error.Description.Should().Be("An unexpected database error occurred while executing the specification.");
    }

    [Fact]
    public async Task AllResultExtensions_AsyncContinuation_DoNotCaptureSynchronizationContext()
    {
        var syncCtx = new RecordingSynchronizationContext();
        var prev = SynchronizationContext.Current;

        // FirstOrDefaultResultAsync
        var tcs1 = new TaskCompletionSource<Item?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var repo = new CapturingFakeRepository<Item>
        {
            OnFirstOrDefaultAsync = () => tcs1.Task
        };
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p1 = repo.FirstOrDefaultResultAsync(QuerySpec<Item>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs1.SetResult(new Item { Id = 1 });
        (await p1).IsSuccess.Should().BeTrue();

        // ListResultAsync
        var tcs2 = new TaskCompletionSource<IReadOnlyList<Item>>(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.OnListAsync = () => tcs2.Task;
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p2 = repo.ListResultAsync(QuerySpec<Item>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs2.SetResult([new Item { Id = 1 }]);
        (await p2).IsSuccess.Should().BeTrue();

        // Projected ListResultAsync
        var tcs3 = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.OnProjectedListAsync = () => tcs3.Task;
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p3 = repo.ListResultAsync(QuerySpec<Item, string>.Empty.Select(x => x.Name));
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs3.SetResult(["A"]);
        (await p3).IsSuccess.Should().BeTrue();

        // SingleOrDefaultResultAsync
        var tcs4 = new TaskCompletionSource<IReadOnlyList<Item>>(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.OnListAsync = () => tcs4.Task;
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p4 = repo.SingleOrDefaultResultAsync(QuerySpec<Item>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs4.SetResult([new Item { Id = 1 }]);
        (await p4).IsSuccess.Should().BeTrue();

        // GetByIdResultAsync
        var tcs5 = new TaskCompletionSource<Item?>(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.OnGetByIdAsync = () => tcs5.Task;
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p5 = repo.GetByIdResultAsync(1);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs5.SetResult(new Item { Id = 1 });
        (await p5).IsSuccess.Should().BeTrue();

        // CountResultAsync
        var tcs6 = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.OnCountAsync = () => tcs6.Task;
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p6 = repo.CountResultAsync(QuerySpec<Item>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs6.SetResult(5);
        (await p6).Value.Should().Be(5);

        // AnyResultAsync
        var tcs7 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.OnAnyAsync = () => tcs7.Task;
        SynchronizationContext.SetSynchronizationContext(syncCtx);
        var p7 = repo.AnyResultAsync(QuerySpec<Item>.Empty);
        SynchronizationContext.SetSynchronizationContext(prev);
        tcs7.SetResult(true);
        (await p7).Value.Should().BeTrue();

        syncCtx.PostCount.Should().Be(0);
    }
}
