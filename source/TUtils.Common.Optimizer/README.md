# TUtils.Common.Optimizer

Searches an order (permutation) of a set of unique objects that minimizes a black-box function `f(x) → double`.

Specification: `documentation\TUtils.Common.Optimizer\spezifikation.md`

## Algorithm

1. Root batch: start permutation + `BatchSize − 1` mutations; all are evaluated.
2. Every candidate is expanded into a child batch (parent + `BatchSize − 1` mutations) down to `Depth` levels.
3. The global best permutation becomes the start of the next round.
4. Repeats until `Stop()` is called (returns the result) or the cancellation token fires (throws).

Evaluations are cached (LRU, `CacheCapacity`) and run with up to `MaxDegreeOfParallelism` concurrent calls.
The number of candidates per round grows roughly with `BatchSize^(Depth+1)`.

## Usage

```csharp
var optimizer = new PermutationOptimizer<City>(new PermutationOptimizerOptions
{
    BatchSize = 10,
    Depth = 2,
    MaxDegreeOfParallelism = 4,
    Mutation = new AdjacentSwapMutation(steps: 2),
});

var progress = new Progress<OptimizationProgress<City>>(p =>
    Console.WriteLine($"{p.Reason}: round {p.Round}, best {p.BestValue}, evaluations {p.Statistics.EvaluationCount}"));

var run = optimizer.RunAsync(
    cities,
    async (tour, ct) => await ComputeTourLengthAsync(tour, ct),
    progress);

await Task.Delay(TimeSpan.FromMinutes(1));
optimizer.Stop();
OptimizationResult<City> result = await run;
```

## Notes

- `f` must be deterministic and, with `MaxDegreeOfParallelism > 1`, thread-safe. `NaN` counts as +∞.
- A custom mutation implements `IMutationStrategy` and works on index permutations (`int[]`).
- One optimizer instance runs exactly once.
- If all permutations have been evaluated (small sets), a `SearchSpaceExhausted` progress is reported and the
  optimizer waits for `Stop()`.
