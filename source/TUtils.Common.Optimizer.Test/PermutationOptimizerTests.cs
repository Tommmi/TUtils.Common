using System.Collections.Concurrent;
using FluentAssertions;

namespace TUtils.Common.Optimizer.Test;

[TestClass]
public class PermutationOptimizerTests
{
    private static readonly TimeSpan SafetyTimeout = TimeSpan.FromSeconds(30);

    private static PermutationOptimizerOptions Options(
        int maxDegreeOfParallelism = 4,
        int cacheCapacity = 1_000_000,
        IMutationStrategy? mutation = null,
        IJumpStrengthStrategy? jumpStrength = null)
    {
        var options = new PermutationOptimizerOptions
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
            CacheCapacity = cacheCapacity,
            JumpMutation = mutation ?? new AdjacentSwapMutation(),
        };
        return jumpStrength is null ? options : options with { CreateJumpStrength = _ => jumpStrength };
    }

    private static IProgress<OptimizationProgress<int>> StopAfterRounds(PermutationOptimizer<int> optimizer, int rounds) =>
        new SyncProgress<OptimizationProgress<int>>(p =>
        {
            if ((p.Reason == ProgressReason.RoundCompleted && p.Statistics.CompletedRounds >= rounds)
                || p.Reason == ProgressReason.SearchSpaceExhausted)
                optimizer.Stop();
        });

    private static bool AreNeighbors(IReadOnlyList<int> a, IReadOnlyList<int> b)
    {
        int[] changed = Enumerable.Range(0, a.Count).Where(i => a[i] != b[i]).ToArray();
        return changed.Length == 2 && changed[1] - changed[0] == 1;
    }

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
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options(maxDegreeOfParallelism: 0))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options(cacheCapacity: 0))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options() with { JumpMutation = null! })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PermutationOptimizer<int>(Options() with { CreateJumpStrength = null! })).Should().Throw<ArgumentNullException>();
    }

    // TST-04
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public async Task RunAsync_Inversions_FirstDescentFindsSortedPermutation(int parallelism)
    {
        var optimizer = new PermutationOptimizer<int>(Options(parallelism));

        var result = await optimizer.RunAsync([7, 6, 5, 4, 3, 2, 1, 0], TestFunctions.Inversions, StopAfterRounds(optimizer, 1))
            .WaitAsync(SafetyTimeout);

        result.BestValue.Should().Be(0);
        result.BestPermutation.Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
        result.Statistics.CompletedRounds.Should().Be(1);
    }

    // TST-05
    [TestMethod]
    public async Task Stop_DuringEvaluations_CompletesRunningAndStartsNoNewEvaluations()
    {
        const int parallelism = 4;
        var optimizer = new PermutationOptimizer<int>(Options(parallelism));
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
        var optimizer = new PermutationOptimizer<int>(Options());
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
        var optimizer = new PermutationOptimizer<int>(Options());
        var counts = new ConcurrentDictionary<string, int>();

        var result = await optimizer.RunAsync(
            Enumerable.Range(0, 6).Reverse().ToArray(),
            (p, ct) => { counts.AddOrUpdate(TestFunctions.Key(p), 1, (_, c) => c + 1); return TestFunctions.Inversions(p, ct); },
            StopAfterRounds(optimizer, 20));

        counts.Values.Should().OnlyContain(c => c == 1);
        result.Statistics.EvaluationCount.Should().Be(counts.Count);
        result.Statistics.CacheHitCount.Should().BePositive();
    }

    // TST-09
    [TestMethod]
    public async Task RunAsync_SmallCache_ReevaluatesEvictedPermutations()
    {
        var optimizer = new PermutationOptimizer<int>(Options(cacheCapacity: 1));
        var counts = new ConcurrentDictionary<string, int>();

        await optimizer.RunAsync(
            [2, 1, 0],
            (p, ct) => { counts.AddOrUpdate(TestFunctions.Key(p), 1, (_, c) => c + 1); return TestFunctions.Inversions(p, ct); },
            StopAfterRounds(optimizer, 3));

        counts.Values.Should().Contain(c => c > 1);
    }

    // TST-10
    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public async Task RunAsync_LimitsConcurrency(int parallelism)
    {
        var optimizer = new PermutationOptimizer<int>(Options(parallelism));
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
        }, StopAfterRounds(optimizer, 3));

        max.Should().BeInRange(1, parallelism);
    }

    // TST-11
    [TestMethod]
    public async Task RunAsync_EvaluationThrows_PropagatesException()
    {
        var optimizer = new PermutationOptimizer<int>(Options());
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
        var optimizer = new PermutationOptimizer<int>(Options());
        int[] x0 = [0, 1, 2, 3, 4];

        var result = await optimizer.RunAsync(x0, (_, _) => Task.FromResult(double.NaN), StopAfterRounds(optimizer, 2));

        result.BestValue.Should().Be(double.PositiveInfinity);
        result.BestPermutation.Should().Equal(x0);
    }

    // TST-12
    [TestMethod]
    public async Task RunAsync_InvalidMutation_ThrowsInvalidOperationException()
    {
        var wrongLength = new DelegateMutation((p, _) => new int[p.Length + 1]);
        var duplicates = new DelegateMutation((p, _) => new int[p.Length]);

        foreach (var mutation in new[] { wrongLength, duplicates })
        {
            await FluentActions.Awaiting(() => new PermutationOptimizer<int>(Options(mutation: mutation))
                    .RunAsync([0, 1, 2, 3], TestFunctions.Inversions).WaitAsync(SafetyTimeout))
                .Should().ThrowAsync<InvalidOperationException>();
        }
    }

    // TST-14
    [TestMethod]
    public async Task RunAsync_SearchSpaceExhausted_ReportsAndWaitsForStop()
    {
        var optimizer = new PermutationOptimizer<int>(Options());
        var reports = new ConcurrentQueue<ProgressReason>();
        var exhausted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var progress = new SyncProgress<OptimizationProgress<int>>(p =>
        {
            reports.Enqueue(p.Reason);
            if (p.Reason == ProgressReason.SearchSpaceExhausted)
                exhausted.TrySetResult();
        });

        var run = optimizer.RunAsync([2, 1, 0], TestFunctions.Inversions, progress);
        await exhausted.Task.WaitAsync(SafetyTimeout);
        await Task.Delay(50);
        reports.Last().Should().Be(ProgressReason.SearchSpaceExhausted);
        run.IsCompleted.Should().BeFalse();
        optimizer.Stop();
        var result = await run.WaitAsync(SafetyTimeout);

        result.Statistics.EvaluationCount.Should().Be(6);
        result.BestPermutation.Should().Equal(0, 1, 2);
        reports.Should().ContainSingle(r => r == ProgressReason.SearchSpaceExhausted);
        reports.Last().Should().Be(ProgressReason.Stopped);
    }

    // TST-14
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public async Task RunAsync_LessThanTwoElements_IsExhaustedAfterX0(int itemCount)
    {
        var optimizer = new PermutationOptimizer<int>(Options());
        int[] x0 = Enumerable.Range(0, itemCount).ToArray();
        var progress = new SyncProgress<OptimizationProgress<int>>(p =>
        {
            if (p.Reason == ProgressReason.SearchSpaceExhausted)
                optimizer.Stop();
        });

        var result = await optimizer.RunAsync(x0, TestFunctions.Inversions, progress).WaitAsync(SafetyTimeout);

        result.Statistics.EvaluationCount.Should().Be(1);
        result.BestPermutation.Should().Equal(x0);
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

    // TST-16: minimum 10, jump to 15, descent to 7
    [TestMethod]
    public async Task RunAsync_WorseLandingLeadsToBetterMinimum_NextJumpStartsThere()
    {
        var evaluate = TestFunctions.Table(otherwise: 20, new() { ["0,1,2"] = 10, ["1,2,0"] = 15, ["2,1,0"] = 7 });
        var jumpOrigins = new List<string>();
        PermutationOptimizer<int> optimizer = null!;
        var mutation = new DelegateMutation((parent, _) =>
        {
            jumpOrigins.Add(TestFunctions.Key(parent));
            if (jumpOrigins.Count == 2)
                optimizer.Stop();
            return [1, 2, 0];
        });
        // The small cache prevents the run from ending early because all six permutations are known.
        optimizer = new PermutationOptimizer<int>(Options(cacheCapacity: 5, mutation: mutation));

        var result = await optimizer.RunAsync([0, 1, 2], evaluate).WaitAsync(SafetyTimeout);

        jumpOrigins.Should().Equal("0,1,2", "2,1,0");
        result.BestValue.Should().Be(7);
    }

    // TST-18
    [TestMethod]
    public async Task RunAsync_Sequential_FollowsFirstImprovementToLocalMinimum()
    {
        var optimizer = new PermutationOptimizer<int>(Options(maxDegreeOfParallelism: 1));
        int[] x0 = [4, 2, 5, 0, 3, 1];
        var evaluated = new List<(IReadOnlyList<int> Permutation, double Value)>();

        await optimizer.RunAsync(x0, async (p, ct) =>
        {
            double value = await TestFunctions.Inversions(p, ct);
            evaluated.Add((p, value));
            return value;
        }, StopAfterRounds(optimizer, 1)).WaitAsync(SafetyTimeout);

        var current = evaluated[0];
        current.Permutation.Should().Equal(x0);
        foreach (var next in evaluated.Skip(1))
        {
            AreNeighbors(current.Permutation, next.Permutation).Should().BeTrue();
            if (next.Value < current.Value)
                current = next;
        }

        current.Value.Should().Be(0);
    }

    // TST-17, TST-19
    [TestMethod]
    public async Task RunAsync_ReportsOutcomeOfEachJumpAndKeepsMinimumUnlessImproved()
    {
        var table = TestFunctions.Table(otherwise: 100, new() { ["0,1,2,3"] = 10, ["3,2,1,0"] = 50, ["3,0,1,2"] = 5 });
        var landings = new Queue<int[]>([[1, 0, 2, 3], [3, 2, 1, 0], [3, 0, 1, 2], [3, 0, 1, 2]]);
        var jumps = new List<(string Origin, int Steps)>();
        var mutation = new DelegateMutation((parent, steps) =>
        {
            jumps.Add((TestFunctions.Key(parent), steps));
            return landings.Dequeue();
        });
        int evaluations = 0, evaluationsBefore = 4;
        var actualCounts = new List<int>();
        PermutationOptimizer<int> optimizer = null!;
        var jumpStrength = new RecordingJumpStrength(steps: 42, _ =>
        {
            actualCounts.Add(evaluations - evaluationsBefore);
            evaluationsBefore = evaluations;
            if (landings.Count == 0)
                optimizer.Stop();
        });
        optimizer = new PermutationOptimizer<int>(Options(1, mutation: mutation, jumpStrength: jumpStrength));

        await optimizer.RunAsync([0, 1, 2, 3], (p, ct) => { evaluations++; return table(p, ct); }).WaitAsync(SafetyTimeout);

        jumps.Should().Equal(("0,1,2,3", 42), ("0,1,2,3", 42), ("0,1,2,3", 42), ("3,0,1,2", 42));
        jumpStrength.Results.Select(r => r.Outcome).Should().Equal(
            JumpOutcome.ReturnedToSameMinimum,
            JumpOutcome.ReachedOtherMinimum,
            JumpOutcome.Improved,
            JumpOutcome.ReturnedToSameMinimum);
        jumpStrength.Results.Select(r => (int)r.EvaluationCount).Should().Equal(actualCounts);
        // Landing on the current minimum again is answered from the cache completely.
        actualCounts.Last().Should().Be(0);
    }

    // TST-20
    [TestMethod]
    public async Task RunAsync_InvalidJumpStrength_ThrowsInvalidOperationException()
    {
        var noStrategy = Options() with { CreateJumpStrength = _ => null! };
        var zeroSteps = Options(jumpStrength: new RecordingJumpStrength(steps: 0));

        foreach (var options in new[] { noStrategy, zeroSteps })
        {
            await FluentActions.Awaiting(() => new PermutationOptimizer<int>(options)
                    .RunAsync([0, 1, 2, 3], TestFunctions.Inversions).WaitAsync(SafetyTimeout))
                .Should().ThrowAsync<InvalidOperationException>();
        }
    }

    // TST-20
    [TestMethod]
    public async Task RunAsync_SharedOptions_CreatesOneJumpStrengthPerRun()
    {
        var itemCounts = new List<int>();
        var options = Options() with
        {
            CreateJumpStrength = itemCount =>
            {
                itemCounts.Add(itemCount);
                return AdaptiveJumpStrength.ForItemCount(itemCount);
            },
        };

        foreach (int itemCount in new[] { 5, 6 })
        {
            var optimizer = new PermutationOptimizer<int>(options);
            await optimizer.RunAsync(
                Enumerable.Range(0, itemCount).ToArray(), TestFunctions.Inversions, StopAfterRounds(optimizer, 4));
        }

        itemCounts.Should().Equal(5, 6);
    }

    // TST-22
    [TestMethod]
    public async Task RunAsync_SynchronousEvaluation_DoesNotBlockCaller()
    {
        var optimizer = new PermutationOptimizer<int>(Options());
        using var callerContinued = new ManualResetEventSlim();
        bool wasReleasedByCaller = false;

        var run = optimizer.RunAsync([0, 1, 2], (_, _) =>
        {
            wasReleasedByCaller = callerContinued.Wait(TimeSpan.FromSeconds(10));
            return Task.FromResult(1.0);
        });
        optimizer.Stop();
        callerContinued.Set();
        await run.WaitAsync(SafetyTimeout);

        wasReleasedByCaller.Should().BeTrue();
    }

    // TST-23
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public async Task RunAsync_RoundTripStartingInLocalMinimum_FindsGlobalOptimum(int parallelism)
    {
        var roundTrip = new RoundTrip(cityCount: 8, seed: 1);
        double optimum = roundTrip.AllTours.Min(roundTrip.Length);
        // The worst local minimum: a descent alone can never leave it.
        int[] x0 = roundTrip.AllTours.Where(roundTrip.IsLocalMinimum).MaxBy(roundTrip.Length)!;
        roundTrip.Length(x0).Should().BeGreaterThan(optimum * 1.05);
        var optimizer = new PermutationOptimizer<int>(Options(parallelism, cacheCapacity: 1000));
        var progress = new SyncProgress<OptimizationProgress<int>>(p =>
        {
            if (p.BestValue <= optimum + 1e-9)
                optimizer.Stop();
        });

        var result = await optimizer.RunAsync(x0, (tour, _) => Task.FromResult(roundTrip.Length(tour)), progress)
            .WaitAsync(SafetyTimeout);

        result.BestValue.Should().BeApproximately(optimum, 1e-9);
    }
}
