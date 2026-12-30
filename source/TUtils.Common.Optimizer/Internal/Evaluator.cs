namespace TUtils.Common.Optimizer.Internal;

/// <summary>Evaluates index permutations via cache and user function and updates the run state.</summary>
internal sealed class Evaluator<T>
{
    private readonly T[] _items;
    private readonly Func<IReadOnlyList<T>, CancellationToken, Task<double>> _evaluate;
    private readonly EvaluationCache _cache;
    private readonly RunState<T> _state;
    private readonly StopSignal _stopSignal;
    private readonly long _permutationCount;

    public Evaluator(
        T[] items,
        Func<IReadOnlyList<T>, CancellationToken, Task<double>> evaluate,
        int maxDegreeOfParallelism,
        EvaluationCache cache,
        RunState<T> state,
        StopSignal stopSignal)
    {
        _items = items;
        _evaluate = evaluate;
        MaxDegreeOfParallelism = maxDegreeOfParallelism;
        _cache = cache;
        _state = state;
        _stopSignal = stopSignal;
        _permutationCount = CountPermutations(items.Length);
    }

    public int MaxDegreeOfParallelism { get; }

    /// <summary>True if every permutation has been evaluated. Never true if the cache cannot hold all of them.</summary>
    public bool IsSearchSpaceExhausted => _cache.Count >= _permutationCount;

    /// <summary>Evaluates a single permutation, even if a stop has been requested.</summary>
    public async Task<EvaluatedPermutation> EvaluateAsync(int[] candidate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = new PermutationKey(candidate);
        double value = TryGetCached(key, out double cached)
            ? cached
            : await InvokeAsync(key, cancellationToken).ConfigureAwait(false);
        return new EvaluatedPermutation(candidate, value);
    }

    /// <summary>
    /// Evaluates distinct permutations concurrently and returns the best one. After a stop request no further
    /// evaluation is started; permutations skipped for this reason count as +infinity.
    /// </summary>
    public async Task<EvaluatedPermutation> FindBestAsync(
        IReadOnlyList<int[]> candidates, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var values = new double[candidates.Count];
        var missing = new List<(int Position, PermutationKey Key)>();
        for (int i = 0; i < candidates.Count; i++)
        {
            var key = new PermutationKey(candidates[i]);
            if (!TryGetCached(key, out values[i]))
            {
                values[i] = double.PositiveInfinity;
                missing.Add((i, key));
            }
        }

        if (missing.Count > 0)
        {
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxDegreeOfParallelism,
                CancellationToken = cancellationToken,
            };
            await Parallel.ForEachAsync(missing, parallelOptions, async (item, token) =>
            {
                if (!_stopSignal.IsRequested)
                    values[item.Position] = await InvokeAsync(item.Key, token).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }

        int best = 0;
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] < values[best])
                best = i;
        }

        return new EvaluatedPermutation(candidates[best], values[best]);
    }

    private bool TryGetCached(PermutationKey key, out double value)
    {
        bool isHit = _cache.TryGet(key, out value);
        if (isHit)
            _state.RecordCacheHit();
        return isHit;
    }

    private async Task<double> InvokeAsync(PermutationKey key, CancellationToken cancellationToken)
    {
        _state.RecordEvaluation();
        var permutation = PermutationMapper.ToObjects(_items, key.Indices);
        double value = await _evaluate(permutation, cancellationToken).ConfigureAwait(false);
        if (double.IsNaN(value))
            value = double.PositiveInfinity;

        _cache.Add(key, value);
        _state.OfferCandidate(key.Indices, value);
        return value;
    }

    private static long CountPermutations(int itemCount)
    {
        long result = 1;
        for (int i = 2; i <= itemCount; i++)
        {
            if (result > long.MaxValue / i)
                return long.MaxValue;
            result *= i;
        }

        return result;
    }
}
