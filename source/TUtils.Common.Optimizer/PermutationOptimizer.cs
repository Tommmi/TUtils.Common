using TUtils.Common.Optimizer.Internal;

namespace TUtils.Common.Optimizer;

/// <summary>
/// Searches a permutation of a set of objects that minimizes a black-box evaluation function, using an
/// iterated local search: descend to a local minimum by swapping adjacent objects, jump out of it, descend
/// again and continue from the new minimum only if it is strictly better.
/// The run continues until <see cref="Stop"/> is called or the cancellation token is triggered.
/// </summary>
/// <remarks>An instance executes exactly one run.</remarks>
/// <typeparam name="T">Type of the objects to order.</typeparam>
public sealed class PermutationOptimizer<T>
{
    private readonly PermutationOptimizerOptions _options;
    private readonly IEqualityComparer<T> _comparer;
    private readonly StopSignal _stopSignal = new();
    private int _started;

    /// <summary>Creates an optimizer.</summary>
    /// <param name="options">Configuration; validated immediately.</param>
    /// <param name="comparer">Comparer used to detect duplicate objects in x0; defaults to <see cref="EqualityComparer{T}.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or one of its strategies is null.</exception>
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
    public void Stop() => _stopSignal.Request();

    /// <summary>Runs the optimization until <see cref="Stop"/> is called.</summary>
    /// <param name="x0">Start permutation; objects must be unique. The list is not modified.</param>
    /// <param name="evaluate">
    /// Deterministic evaluation function; smaller is better. Must be thread-safe if
    /// <see cref="PermutationOptimizerOptions.MaxDegreeOfParallelism"/> is greater than 1. NaN is treated as +infinity.
    /// Called on thread pool threads.
    /// </param>
    /// <param name="progress">Optional receiver of progress snapshots. Reports are sent synchronously; keep handlers short.</param>
    /// <param name="cancellationToken">Hard cancellation; ends the run with <see cref="OperationCanceledException"/>.</param>
    /// <returns>The best permutation found and run statistics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="x0"/> or <paramref name="evaluate"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="x0"/> contains duplicate objects.</exception>
    /// <exception cref="InvalidOperationException">
    /// The instance was already run, the mutation strategy returned an invalid permutation, no jump strength
    /// strategy was created or it returned a strength below 1.
    /// </exception>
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
        var search = CreateSearch(items, start, evaluate, progress);

        // Without Task.Run a synchronous evaluation function would block the caller, who could then never call Stop().
        // The token is not passed to Task.Run because the search itself has to report the cancellation.
        return await Task.Run(() => search.RunAsync(start, cancellationToken), CancellationToken.None)
            .ConfigureAwait(false);
    }

    private IteratedLocalSearch<T> CreateSearch(
        T[] items,
        int[] start,
        Func<IReadOnlyList<T>, CancellationToken, Task<double>> evaluate,
        IProgress<OptimizationProgress<T>>? progress)
    {
        IJumpStrengthStrategy? jumpStrength = _options.CreateJumpStrength(items.Length);
        if (jumpStrength is null)
            throw new InvalidOperationException(
                $"{nameof(PermutationOptimizerOptions.CreateJumpStrength)} returned null.");

        var state = new RunState<T>(items, start, progress);
        var cache = new EvaluationCache(_options.CacheCapacity);
        var evaluator = new Evaluator<T>(
            items, evaluate, _options.MaxDegreeOfParallelism, cache, state, _stopSignal);
        var descent = new LocalDescent<T>(evaluator, _stopSignal);
        return new IteratedLocalSearch<T>(
            evaluator, descent, _options.JumpMutation, jumpStrength, state, _stopSignal);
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
}
