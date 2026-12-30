# TUtils.Common.Optimizer

Searches an order (permutation) of a set of unique objects that minimizes a black-box function `f(x) → double`.

NuGet package: `TUtils2.Common.Optimizer` (.NET 10, no dependencies)

Specification (German): [documentation/TUtils.Common.Optimizer](https://github.com/Tommmi/TUtils.Common/tree/master/documentation/TUtils.Common.Optimizer)

## Algorithm

Iterated local search:

1. **Descent:** starting from x0, neighbors (one swap of adjacent objects) are evaluated in random order. The first
   improvement is taken, until no neighbor is better. The result is a local minimum.
2. **Jump:** the current minimum is mutated by several steps at once, even if this makes the value worse.
3. **Descent** from the landing point to the next local minimum.
4. Only now the values are compared: a strictly better minimum becomes the current one, otherwise the next jump
   starts from the old minimum again. Example: minimum 10 → jump to 15 → descent to 7 → continue from 7.
5. Steps 2–4 repeat until `Stop()` is called (returns the result) or the cancellation token fires (throws).

## Jump strength

The number of steps per jump adapts to the search (`AdaptiveJumpStrength`):

| Event | Strength |
|---|---|
| Start, or a better minimum was found | 3 |
| 3 consecutive descents back into the same minimum | × 1.5, rounded up (3 → 5 → 8 → 12) |
| 10 jumps without improvement since the last change | + 1 |
| Upper limit | 4 × number of objects |

All values are constructor parameters. A different strategy implements `IJumpStrengthStrategy`:

```csharp
sealed class FixedJumpStrength(int steps) : IJumpStrengthStrategy
{
    public int Steps => steps;
    public void Adapt(JumpResult result) { }
}
```

## Options

| Option | Default | Meaning |
|---|---|---|
| `MaxDegreeOfParallelism` | number of processors | Concurrent calls of `f`; also the number of neighbors evaluated at once. If several of them are better, the best one is taken. |
| `CacheCapacity` | 1,000,000 | Cached evaluations (LRU). |
| `JumpMutation` | `AdjacentSwapMutation` | How a jump changes the permutation (`IMutationStrategy`). |
| `CreateJumpStrength` | `AdaptiveJumpStrength.ForItemCount` | Creates the jump strength strategy for a run; receives the number of objects. |

## Usage

```csharp
var optimizer = new PermutationOptimizer<City>(new PermutationOptimizerOptions
{
    MaxDegreeOfParallelism = 4,
    CreateJumpStrength = itemCount => new AdaptiveJumpStrength(maxSteps: 2 * itemCount, initialSteps: 2),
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
- The global minimum is not guaranteed.
