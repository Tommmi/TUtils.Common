namespace TUtils.Common.Optimizer;

/// <summary>
/// Default mutation: each step swaps two random adjacent positions (i, i+1), starting from the result of
/// the previous step. Positions n-1 and 0 are not adjacent. Steps may cancel each other out.
/// </summary>
public sealed class AdjacentSwapMutation : IMutationStrategy
{
    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="steps"/> is less than 1.</exception>
    public int[] Mutate(ReadOnlySpan<int> parent, int steps)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);

        int[] result = parent.ToArray();
        if (result.Length < 2)
            return result;

        for (int step = 0; step < steps; step++)
        {
            int i = Random.Shared.Next(result.Length - 1);
            (result[i], result[i + 1]) = (result[i + 1], result[i]);
        }

        return result;
    }
}
