using TUtils.Common.Optimizer.Internal;

namespace TUtils.Common.Optimizer;

/// <summary>
/// Searches a permutation of a set of objects that minimizes a black-box evaluation function.
/// Each round evaluates a tree of batches (start permutation plus mutations, expanded up to
/// <see cref="PermutationOptimizerOptions.Depth"/>); the global best becomes the start of the next round.
/// The run continues until <see cref="Stop"/> is called or the cancellation token is triggered.
/// </summary>
/// <remarks>An instance executes exactly one run.</remarks>
/// <typeparam name="T">Type of the objects to order.</typeparam>
public sealed class PermutationOptimizer<T>
{
    private readonly PermutationOptimizerOptions _options;
    private readonly IEqualityComparer<T> _comparer;
    private readonly TaskCompletionSource _stopSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _started;
    private volatile bool _stopRequested;

    /// <summary>Creates an optimizer.</summary>
    /// <param name="options">Configuration; validated immediately.</param>
    /// <param name="comparer">Comparer used to detect duplicate objects in x0; defaults to <see cref="EqualityComparer{T}.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or its mutation strategy is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is out of range.</exception>
    public PermutationOptimizer(PermutationOptimizerOptions options, IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    /// <summary>
    /// Requests a graceful stop: no new evaluations are started, running evaluations complete and
    /// <see cref="RunAsync"/> returns the best result. Thread-safe and idempotent; may be called before the run.
    /// </summary>
    public void Stop()
    {
        _stopRequested = true;
        _stopSignal.TrySetResult();
    }

    /// <summary>Runs the optimization until <see cref="Stop"/> is called.</summary>
    /// <param name="x0">Start permutation; objects must be unique. The list is not modified.</param>
    /// <param name="evaluate">
    /// Deterministic evaluation function; smaller is better. Must be thread-safe if
    /// <see cref="PermutationOptimizerOptions.MaxDegreeOfParallelism"/> is greater than 1. NaN is treated as +infinity.
    /// </param>
    /// <param name="progress">Optional receiver of progress snapshots. Reports are sent synchronously; keep handlers short.</param>
    /// <param name="cancellationToken">Hard cancellation; ends the run with <see cref="OperationCanceledException"/>.</param>
    /// <returns>The best permutation found and run statistics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="x0"/> or <paramref name="evaluate"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="x0"/> contains duplicate objects.</exception>
    /// <exception cref="InvalidOperationException">The instance was already run, or the mutation strategy returned an invalid permutation.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was triggered.</exception>
    public async Task<OptimizationResult<T>> RunAsync(
        IReadOnlyList<T> x0,
        Func<IReadOnlyList<T>, CancellationToken, Task<double>> evaluate,
        IProgress<OptimizationProgress<T>>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(x0);
        ArgumentNullException.ThrowIfNull(evaluate);
        T[] items = x0.ToArray();
        EnsureUnique(items);
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("A PermutationOptimizer instance can only be run once.");

        int[] start = Enumerable.Range(0, items.Length).ToArray();
        var state = new RunState<T>(items, start, progress);
        var cache = new EvaluationCache(_options.CacheCapacity);
        var evaluator = new Evaluator<T>(items, evaluate, cache, state);
        var tree = new CandidateTreeEnumerator(_options.Mutation, _options.BatchSize, _options.Depth);
        long searchSpaceSize = CountPermutations(items.Length);
        bool canExhaust = searchSpaceSize <= _options.CacheCapacity;

        try
        {
            // x0 is always evaluated so that a result exists even if Stop() was called before the run.
            await evaluator.EvaluateAsync(start, cancellationToken).ConfigureAwait(false);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_stopRequested)
                    break;

                if (canExhaust && cache.Count >= searchSpaceSize)
                {
                    state.Report(ProgressReason.SearchSpaceExhausted);
                    await _stopSignal.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                    break;
                }

                bool completed = await RunRoundAsync(tree, state.BestIndices, evaluator, cancellationToken)
                    .ConfigureAwait(false);
                if (completed)
                    state.CompleteRound();
            }

            cancellationToken.ThrowIfCancellationRequested();
            state.Report(ProgressReason.Stopped);
            return state.CreateResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            state.Report(ProgressReason.Cancelled);
            throw;
        }
    }

    private async Task<bool> RunRoundAsync(
        CandidateTreeEnumerator tree,
        int[] start,
        Evaluator<T> evaluator,
        CancellationToken cancellationToken)
    {
        bool truncated = false;
        var candidates = tree.EnumerateRound(start).TakeWhile(_ =>
        {
            if (!_stopRequested)
                return true;
            truncated = true;
            return false;
        });

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = _options.MaxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(candidates, parallelOptions, evaluator.EvaluateAsync).ConfigureAwait(false);
        return !truncated;
    }

    private void EnsureUnique(T[] items)
    {
        var seen = new HashSet<T>(_comparer);
        foreach (T item in items)
        {
            if (!seen.Add(item))
                throw new ArgumentException("x0 contains duplicate objects.", "x0");
        }
    }

    private static long CountPermutations(int count)
    {
        long result = 1;
        for (int i = 2; i <= count; i++)
        {
            if (result > long.MaxValue / i)
                return long.MaxValue;
            result *= i;
        }

        return result;
    }
}
