using System.Collections.Concurrent;
using FluentAssertions;

namespace TUtils.Common.Optimizer.Test;

[TestClass]
public class PermutationOptimizerTests
{
    private static readonly TimeSpan SafetyTimeout = TimeSpan.FromSeconds(30);

    private static PermutationOptimizerOptions Options(
        int batchSize = 5,
        int depth = 1,
        int maxDegreeOfParallelism = 4,
        int cacheCapacity = 1_000_000,
        IMutationStrategy? mutation = null) => new()
    {
        BatchSize = batchSize,
        Depth = depth,
        MaxDegreeOfParallelism = maxDegreeOfParallelism,
        CacheCapacity = cacheCapacity,
        Mutation = mutation ?? new AdjacentSwapMutation(),
    };

    private static IProgress<OptimizationProgress<int>> StopAfterRounds(
        PermutationOptimizer<int> optimizer, int rounds, List<OptimizationProgress<int>>? log = null) =>
        new SyncProgress<OptimizationProgress<int>>(p =>
        {
            log?.Add(p);
            if ((p.Reason == ProgressReason.RoundCompleted && p.Statistics.CompletedRounds >= rounds)
                || p.Reason == ProgressReason.SearchSpaceExhausted)
                optimizer.Stop();
        });

    // TST-01
    [TestMethod]
    public async Task RunAsync_InvalidArguments_Throw()
    {
        await FluentActions.Awaiting(() => new PermutationOptimizer<int>(Options()).RunAsync(null!, TestFunctions.Inversions))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => new PermutationOptimizer<int>(Options()).RunAsync([1, 2], null!))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => new PermutationOptimizer<int>(Options()).RunAsync([1, 2, 1], TestFunctions.Inversions))
            .Should().ThrowAsync<ArgumentException>();
    }

    // TST-01
    [TestMethod]
    public void Constructor_InvalidOptions_Throw()
    {
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options(batchSize: 0))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options(depth: -1))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options(maxDegreeOfParallelism: 0))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options(cacheCapacity: 0))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options() with { Mutation = null! })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new AdjacentSwapMutation(0)).Should().Throw<ArgumentOutOfRangeException>();
    }

    // TST-02
    [TestMethod]
    public async Task RunAsync_DepthZero_EvaluatesX0FirstAndOneBatchPerRound()
    {
        var mutation = new CountingMutation(new AdjacentSwapMutation());
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 5, depth: 0, mutation: mutation));
        int[] x0 = [3, 1, 4, 0, 2, 5];
        var evaluated = new ConcurrentQueue<string>();

        var result = await optimizer.RunAsync(
            x0,
            (p, ct) => { evaluated.Enqueue(TestFunctions.Key(p)); return TestFunctions.Inversions(p, ct); },
            StopAfterRounds(optimizer, 1));

        evaluated.First().Should().Be(TestFunctions.Key(x0));
        mutation.Count.Should().Be(4);
        result.Statistics.EvaluationCount.Should().BeLessThanOrEqualTo(5);
        result.Statistics.CompletedRounds.Should().Be(1);
    }

    // TST-03
    [TestMethod]
    public async Task RunAsync_DepthTwo_CreatesExpectedNumberOfMutationsPerRound()
    {
        var mutation = new CountingMutation(new AdjacentSwapMutation());
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 4, depth: 2, mutation: mutation));

        await optimizer.RunAsync(Enumerable.Range(0, 10).ToArray(), TestFunctions.Inversions, StopAfterRounds(optimizer, 1));

        // (n-1) + n(n-1) + n(n-1)^2 with n = 4
        mutation.Count.Should().Be(3 + 12 + 36);
    }

    // TST-04
    [TestMethod]
    public async Task RunAsync_Inversions_FindsSortedPermutation()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 8, depth: 2));
        var progress = new SyncProgress<OptimizationProgress<int>>(p =>
        {
            if (p.Reason == ProgressReason.NewBest && p.BestValue == 0)
                optimizer.Stop();
        });
        using var safety = new CancellationTokenSource(SafetyTimeout);

        var result = await optimizer.RunAsync([7, 6, 5, 4, 3, 2, 1, 0], TestFunctions.Inversions, progress, safety.Token);

        result.BestValue.Should().Be(0);
        result.BestPermutation.Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
    }

    // TST-05
    [TestMethod]
    public async Task Stop_DuringEvaluations_CompletesRunningAndStartsNoNewEvaluations()
    {
        const int parallelism = 4;
        var optimizer = new PermutationOptimizer<int>(
            Options(batchSize: 20, depth: 0, maxDegreeOfParallelism: parallelism, mutation: new ShuffleMutation()));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allSlotsBusy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0, started = 0, completed = 0;
        bool stopCalled = false, startedAfterStop = false;

        var run = optimizer.RunAsync(Enumerable.Range(0, 10).ToArray(), async (p, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                return 1;
            if (Volatile.Read(ref stopCalled))
                startedAfterStop = true;
            if (Interlocked.Increment(ref started) == parallelism)
                allSlotsBusy.TrySetResult();
            await gate.Task;
            Interlocked.Increment(ref completed);
            return 0;
        });

        await allSlotsBusy.Task.WaitAsync(SafetyTimeout);
        Volatile.Write(ref stopCalled, true);
        optimizer.Stop();
        gate.SetResult();
        var result = await run.WaitAsync(SafetyTimeout);

        startedAfterStop.Should().BeFalse();
        completed.Should().Be(parallelism);
        result.Statistics.EvaluationCount.Should().Be(1 + parallelism);
        result.BestValue.Should().Be(0);
    }

    // TST-06
    [TestMethod]
    public async Task Stop_BeforeRun_ReturnsX0()
    {
        var optimizer = new PermutationOptimizer<int>(Options());
        optimizer.Stop();
        int[] x0 = [2, 0, 1];

        var result = await optimizer.RunAsync(x0, TestFunctions.Inversions);

        result.BestPermutation.Should().Equal(x0);
        result.BestValue.Should().Be(2);
        result.Statistics.EvaluationCount.Should().Be(1);
    }

    // TST-07
    [TestMethod]
    public async Task RunAsync_TokenCancelled_ThrowsAndReportsCancelled()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 6, depth: 1));
        var reports = new List<OptimizationProgress<int>>();
        var progress = new SyncProgress<OptimizationProgress<int>>(reports.Add);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await FluentActions.Awaiting(() => optimizer.RunAsync(
                Enumerable.Range(0, 30).Reverse().ToArray(),
                async (p, ct) => { await Task.Yield(); return await TestFunctions.Inversions(p, ct); },
                progress,
                cts.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        reports.Last().Reason.Should().Be(ProgressReason.Cancelled);
    }

    // TST-08
    [TestMethod]
    public async Task RunAsync_LargeCache_EvaluatesEachPermutationAtMostOnce()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 6, depth: 2));
        var counts = new ConcurrentDictionary<string, int>();

        var result = await optimizer.RunAsync(
            Enumerable.Range(0, 6).Reverse().ToArray(),
            (p, ct) => { counts.AddOrUpdate(TestFunctions.Key(p), 1, (_, c) => c + 1); return TestFunctions.Inversions(p, ct); },
            StopAfterRounds(optimizer, 3));

        counts.Values.Should().OnlyContain(c => c == 1);
        result.Statistics.EvaluationCount.Should().Be(counts.Count);
        result.Statistics.CacheHitCount.Should().BePositive();
    }

    // TST-09
    [TestMethod]
    public async Task RunAsync_SmallCache_ReevaluatesEvictedPermutations()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 4, depth: 1, cacheCapacity: 1));
        var counts = new ConcurrentDictionary<string, int>();

        await optimizer.RunAsync(
            [2, 1, 0],
            (p, ct) => { counts.AddOrUpdate(TestFunctions.Key(p), 1, (_, c) => c + 1); return TestFunctions.Inversions(p, ct); },
            StopAfterRounds(optimizer, 3));

        counts.Values.Should().Contain(c => c > 1);
    }

    // TST-10
    [TestMethod]
    public async Task RunAsync_LimitsConcurrency()
    {
        const int parallelism = 3;
        var optimizer = new PermutationOptimizer<int>(
            Options(batchSize: 10, depth: 1, maxDegreeOfParallelism: parallelism, mutation: new ShuffleMutation()));
        int current = 0, max = 0;

        await optimizer.RunAsync(Enumerable.Range(0, 10).ToArray(), async (p, ct) =>
        {
            int now = Interlocked.Increment(ref current);
            int seen;
            while (now > (seen = Volatile.Read(ref max)) && Interlocked.CompareExchange(ref max, now, seen) != seen)
            {
            }

            await Task.Delay(2, ct);
            Interlocked.Decrement(ref current);
            return await TestFunctions.Inversions(p, ct);
        }, StopAfterRounds(optimizer, 1));

        max.Should().BeInRange(1, parallelism);
    }

    // TST-11
    [TestMethod]
    public async Task RunAsync_EvaluationThrows_PropagatesException()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 6, depth: 1));
        int calls = 0;

        await FluentActions.Awaiting(() => optimizer.RunAsync(Enumerable.Range(0, 6).ToArray(), (p, ct) =>
            {
                if (Interlocked.Increment(ref calls) == 3)
                    throw new InvalidOperationException("boom");
                return TestFunctions.Inversions(p, ct);
            }))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
    }

    // TST-11
    [TestMethod]
    public async Task RunAsync_NaN_IsNeverBest()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 4, depth: 1));
        int[] x0 = [0, 1, 2, 3, 4];

        var result = await optimizer.RunAsync(x0, (_, _) => Task.FromResult(double.NaN), StopAfterRounds(optimizer, 1));

        result.BestValue.Should().Be(double.PositiveInfinity);
        result.BestPermutation.Should().Equal(x0);
    }

    // TST-12
    [TestMethod]
    public async Task RunAsync_InvalidMutation_ThrowsInvalidOperationException()
    {
        var wrongLength = new DelegateMutation(p => new int[p.Length + 1]);
        var duplicates = new DelegateMutation(p => new int[p.Length]);

        await FluentActions.Awaiting(() => new PermutationOptimizer<int>(Options(mutation: wrongLength))
                .RunAsync([0, 1, 2, 3], TestFunctions.Inversions))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => new PermutationOptimizer<int>(Options(mutation: duplicates))
                .RunAsync([0, 1, 2, 3], TestFunctions.Inversions))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    // TST-14
    [TestMethod]
    public async Task RunAsync_SearchSpaceExhausted_ReportsAndWaitsForStop()
    {
        var optimizer = new PermutationOptimizer<int>(Options(batchSize: 10, depth: 1));
        var reports = new List<ProgressReason>();
        var progress = new SyncProgress<OptimizationProgress<int>>(p =>
        {
            reports.Add(p.Reason);
            if (p.Reason == ProgressReason.SearchSpaceExhausted)
                optimizer.Stop();
        });
        using var safety = new CancellationTokenSource(SafetyTimeout);

        var result = await optimizer.RunAsync([2, 1, 0], TestFunctions.Inversions, progress, safety.Token);

        result.Statistics.EvaluationCount.Should().Be(6);
        result.BestPermutation.Should().Equal(0, 1, 2);
        reports.Should().ContainSingle(r => r == ProgressReason.SearchSpaceExhausted);
        reports.Last().Should().Be(ProgressReason.Stopped);
    }

    // TST-14
    [TestMethod]
    public async Task RunAsync_SingleElement_IsExhaustedAfterX0()
    {
        var optimizer = new PermutationOptimizer<int>(Options());
        var progress = new SyncProgress<OptimizationProgress<int>>(p =>
        {
            if (p.Reason == ProgressReason.SearchSpaceExhausted)
                optimizer.Stop();
        });

        var result = await optimizer.RunAsync([42], TestFunctions.Inversions, progress).WaitAsync(SafetyTimeout);

        result.Statistics.EvaluationCount.Should().Be(1);
        result.BestPermutation.Should().Equal(42);
    }

    // TST-15
    [TestMethod]
    public async Task RunAsync_SecondCall_ThrowsInvalidOperationException()
    {
        var optimizer = new PermutationOptimizer<int>(Options());
        optimizer.Stop();
        await optimizer.RunAsync([0, 1], TestFunctions.Inversions);

        await FluentActions.Awaiting(() => optimizer.RunAsync([0, 1], TestFunctions.Inversions))
            .Should().ThrowAsync<InvalidOperationException>();
    }
}
