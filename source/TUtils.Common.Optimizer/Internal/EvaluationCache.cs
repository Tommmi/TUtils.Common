namespace TUtils.Common.Optimizer.Internal;

/// <summary>
/// Thread-safe LRU cache of evaluations. Concurrent requests for the same permutation share one evaluation.
/// </summary>
internal sealed class EvaluationCache
{
    private readonly int _capacity;
    private readonly object _sync = new();
    private readonly Dictionary<PermutationKey, LinkedListNode<(PermutationKey Key, double Value)>> _completed = new();
    private readonly LinkedList<(PermutationKey Key, double Value)> _lru = new();
    private readonly Dictionary<PermutationKey, Task<double>> _pending = new();

    public EvaluationCache(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
    }

    /// <summary>Number of completed evaluations currently cached.</summary>
    public int Count
    {
        get
        {
            lock (_sync)
                return _completed.Count;
        }
    }

    /// <summary>
    /// Returns the cached or in-flight evaluation of <paramref name="key"/>, or starts <paramref name="evaluate"/>.
    /// </summary>
    /// <param name="key">Permutation to evaluate.</param>
    /// <param name="evaluate">Evaluation used on a cache miss.</param>
    /// <param name="isHit">True if <paramref name="evaluate"/> was not called.</param>
    public Task<double> GetOrEvaluate(PermutationKey key, Func<PermutationKey, Task<double>> evaluate, out bool isHit)
    {
        TaskCompletionSource<double> completion;
        lock (_sync)
        {
            if (_completed.TryGetValue(key, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                isHit = true;
                return Task.FromResult(node.Value.Value);
            }

            if (_pending.TryGetValue(key, out var pending))
            {
                isHit = true;
                return pending;
            }

            completion = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Add(key, completion.Task);
        }

        isHit = false;
        // The evaluation runs outside the lock; its outcome is published through the completion source.
        _ = EvaluateAndStoreAsync(key, evaluate, completion);
        return completion.Task;
    }

    private async Task EvaluateAndStoreAsync(
        PermutationKey key,
        Func<PermutationKey, Task<double>> evaluate,
        TaskCompletionSource<double> completion)
    {
        double value;
        try
        {
            value = await evaluate(key).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            lock (_sync)
                _pending.Remove(key);
            completion.SetException(ex);
            return;
        }

        lock (_sync)
        {
            _pending.Remove(key);
            _completed[key] = _lru.AddFirst((key, value));
            while (_completed.Count > _capacity)
            {
                var last = _lru.Last!;
                _lru.RemoveLast();
                _completed.Remove(last.Value.Key);
            }
        }

        completion.SetResult(value);
    }
}
