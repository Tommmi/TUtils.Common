namespace TUtils.Common.Optimizer.Internal;

/// <summary>
/// Lazily enumerates all candidates of one round in depth-first order, so only O(depth * batchSize)
/// permutations are held in memory.
/// </summary>
internal sealed class CandidateTreeEnumerator
{
    private readonly IMutationStrategy _mutation;
    private readonly int _batchSize;
    private readonly int _depth;

    public CandidateTreeEnumerator(IMutationStrategy mutation, int batchSize, int depth)
    {
        _mutation = mutation;
        _batchSize = batchSize;
        _depth = depth;
    }

    public IEnumerable<int[]> EnumerateRound(int[] start)
    {
        var root = new List<int[]>(_batchSize) { start };
        for (int i = 1; i < _batchSize; i++)
            root.Add(CreateMutation(start));

        foreach (int[] candidate in root)
            yield return candidate;

        if (_depth == 0)
            yield break;

        foreach (int[] candidate in root)
        {
            foreach (int[] descendant in EnumerateChildBatch(candidate, 1))
                yield return descendant;
        }
    }

    private IEnumerable<int[]> EnumerateChildBatch(int[] parent, int level)
    {
        // The child batch also contains the parent, but the parent has already been evaluated
        // and expanded, so only the new mutations are yielded and expanded further.
        var children = new int[_batchSize - 1][];
        for (int i = 0; i < children.Length; i++)
            children[i] = CreateMutation(parent);

        foreach (int[] child in children)
            yield return child;

        if (level >= _depth)
            yield break;

        foreach (int[] child in children)
        {
            foreach (int[] descendant in EnumerateChildBatch(child, level + 1))
                yield return descendant;
        }
    }

    private int[] CreateMutation(int[] parent)
    {
        int[]? result = _mutation.Mutate(parent);
        if (result is null || result.Length != parent.Length)
            throw new InvalidOperationException(
                $"Mutation strategy {_mutation.GetType().Name} returned a permutation of invalid length.");

        var seen = new bool[result.Length];
        foreach (int index in result)
        {
            if ((uint)index >= (uint)seen.Length || seen[index])
                throw new InvalidOperationException(
                    $"Mutation strategy {_mutation.GetType().Name} returned an invalid permutation.");
            seen[index] = true;
        }

        return result;
    }
}
