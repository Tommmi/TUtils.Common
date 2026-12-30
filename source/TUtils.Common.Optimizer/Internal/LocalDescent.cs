namespace TUtils.Common.Optimizer.Internal;

/// <summary>
/// Follows improving neighbors down to the next local minimum. Neighbors differ by one swap of adjacent positions.
/// </summary>
internal sealed class LocalDescent<T>
{
    private readonly Evaluator<T> _evaluator;
    private readonly StopSignal _stopSignal;

    public LocalDescent(Evaluator<T> evaluator, StopSignal stopSignal)
    {
        _evaluator = evaluator;
        _stopSignal = stopSignal;
    }

    /// <summary>Returns the local minimum reached from <paramref name="start"/>, or null if a stop was requested before.</summary>
    public async Task<EvaluatedPermutation?> DescendAsync(EvaluatedPermutation start, CancellationToken cancellationToken)
    {
        EvaluatedPermutation current = start;
        int[] swapPositions = Enumerable.Range(0, Math.Max(0, start.Indices.Length - 1)).ToArray();

        while (true)
        {
            // Random order avoids always preferring improvements at the front of the permutation.
            Random.Shared.Shuffle(swapPositions);
            EvaluatedPermutation? improvement = null;

            foreach (int[] group in swapPositions.Chunk(_evaluator.MaxDegreeOfParallelism))
            {
                if (_stopSignal.IsRequested)
                    return null;

                int[][] neighbors = Array.ConvertAll(group, position => SwapWithNext(current.Indices, position));
                var best = await _evaluator.FindBestAsync(neighbors, cancellationToken).ConfigureAwait(false);

                // The group may be incomplete, so its result proves nothing about a minimum.
                if (_stopSignal.IsRequested)
                    return null;

                if (best.Value < current.Value)
                {
                    improvement = best;
                    break;
                }
            }

            if (improvement is null)
                return current;

            current = improvement;
        }
    }

    private static int[] SwapWithNext(int[] indices, int position)
    {
        var neighbor = (int[])indices.Clone();
        (neighbor[position], neighbor[position + 1]) = (neighbor[position + 1], neighbor[position]);
        return neighbor;
    }
}
