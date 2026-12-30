namespace TUtils.Common.Optimizer.Test;

internal sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}

internal sealed class DelegateMutation(Func<int[], int, int[]> mutate) : IMutationStrategy
{
    public int[] Mutate(ReadOnlySpan<int> parent, int steps) => mutate(parent.ToArray(), steps);
}

/// <summary>Fixed strength that records every result it receives.</summary>
internal sealed class RecordingJumpStrength(int steps, Action<JumpResult>? onAdapt = null) : IJumpStrengthStrategy
{
    public int Steps => steps;

    public List<JumpResult> Results { get; } = [];

    public void Adapt(JumpResult result)
    {
        Results.Add(result);
        onAdapt?.Invoke(result);
    }
}

internal static class TestFunctions
{
    public static Task<double> Inversions(IReadOnlyList<int> permutation, CancellationToken _)
    {
        int count = 0;
        for (int i = 0; i < permutation.Count; i++)
        for (int j = i + 1; j < permutation.Count; j++)
            if (permutation[i] > permutation[j])
                count++;
        return Task.FromResult((double)count);
    }

    /// <summary>Function that is defined by a few special permutations; all others get <paramref name="otherwise"/>.</summary>
    public static Func<IReadOnlyList<int>, CancellationToken, Task<double>> Table(
        double otherwise, Dictionary<string, double> values) =>
        (permutation, _) => Task.FromResult(values.GetValueOrDefault(Key(permutation), otherwise));

    public static string Key(IReadOnlyList<int> permutation) => string.Join(",", permutation);
}

/// <summary>Round trip through random points; small enough to determine all minima by brute force.</summary>
internal sealed class RoundTrip
{
    private readonly double[,] _distances;

    public RoundTrip(int cityCount, int seed)
    {
        var random = new Random(seed);
        var points = Enumerable.Range(0, cityCount).Select(_ => (X: random.NextDouble(), Y: random.NextDouble())).ToArray();
        _distances = new double[cityCount, cityCount];
        for (int a = 0; a < cityCount; a++)
        for (int b = 0; b < cityCount; b++)
            _distances[a, b] = Math.Sqrt(Math.Pow(points[a].X - points[b].X, 2) + Math.Pow(points[a].Y - points[b].Y, 2));

        AllTours = CreatePermutations(cityCount).ToList();
    }

    public IReadOnlyList<int[]> AllTours { get; }

    public double Length(IReadOnlyList<int> tour)
    {
        double sum = 0;
        for (int i = 0; i < tour.Count; i++)
            sum += _distances[tour[i], tour[(i + 1) % tour.Count]];
        return sum;
    }

    public bool IsLocalMinimum(int[] tour) =>
        Enumerable.Range(0, tour.Length - 1).All(i =>
        {
            var neighbor = (int[])tour.Clone();
            (neighbor[i], neighbor[i + 1]) = (neighbor[i + 1], neighbor[i]);
            return Length(neighbor) >= Length(tour);
        });

    private static IEnumerable<int[]> CreatePermutations(int count)
    {
        if (count == 0)
            return [[]];
        return CreatePermutations(count - 1).SelectMany(shorter =>
            Enumerable.Range(0, count).Select(position => (int[])[.. shorter[..position], count - 1, .. shorter[position..]]));
    }
}
