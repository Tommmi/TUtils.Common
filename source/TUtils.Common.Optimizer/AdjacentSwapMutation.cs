namespace TUtils.Common.Optimizer;

/// <summary>
/// Default mutation: swaps two random adjacent positions (i, i+1) <see cref="Steps"/> times in a row,
/// each swap starting from the result of the previous one. Positions n-1 and 0 are not adjacent.
/// </summary>
public sealed class AdjacentSwapMutation : IMutationStrategy
{
    /// <summary>Creates the mutation.</summary>
    /// <param name="steps">Number of consecutive adjacent swaps per variant (t &gt;= 1).</param>
    public AdjacentSwapMutation(int steps = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        Steps = steps;
    }

    /// <summary>Number of consecutive adjacent swaps per variant.</summary>
    public int Steps { get; }

    /// <inheritdoc />
    public int[] Mutate(ReadOnlySpan<int> parent)
    {
        int[] result = parent.ToArray();
        if (result.Length < 2)
            return result;

        for (int step = 0; step < Steps; step++)
        {
            int i = Random.Shared.Next(result.Length - 1);
            (result[i], result[i + 1]) = (result[i + 1], result[i]);
        }

        return result;
    }
}
