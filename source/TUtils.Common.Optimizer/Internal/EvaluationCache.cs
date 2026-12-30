namespace TUtils.Common.Optimizer.Internal;

/// <summary>Thread-safe LRU cache of evaluations.</summary>
internal sealed class EvaluationCache
{
    private readonly int _capacity;
    private readonly object _sync = new();
    private readonly Dictionary<PermutationKey, LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _lru = new();

    public EvaluationCache(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
    }

    public int Count
    {
        get
        {
            lock (_sync)
                return _entries.Count;
        }
    }

    public bool TryGet(PermutationKey key, out double value)
    {
        lock (_sync)
        {
            if (!_entries.TryGetValue(key, out var node))
            {
                value = default;
                return false;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            value = node.Value.Value;
            return true;
        }
    }

    public void Add(PermutationKey key, double value)
    {
        lock (_sync)
        {
            _entries.Add(key, _lru.AddFirst(new Entry(key, value)));
            if (_entries.Count <= _capacity)
                return;

            Entry leastRecentlyUsed = _lru.Last!.Value;
            _lru.RemoveLast();
            _entries.Remove(leastRecentlyUsed.Key);
        }
    }

    private readonly record struct Entry(PermutationKey Key, double Value);
}
