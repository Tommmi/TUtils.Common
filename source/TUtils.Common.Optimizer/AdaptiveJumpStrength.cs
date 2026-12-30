namespace TUtils.Common.Optimizer;

/// <summary>
/// Default jump strength: starts small, grows by a factor when jumps repeatedly fall back into the same
/// minimum, grows by one when other minima are reached without improvement, and starts over after an improvement.
/// </summary>
public sealed class AdaptiveJumpStrength : IJumpStrengthStrategy
{
    private const int DefaultInitialSteps = 3;
    private const int DefaultMaxStepsPerItem = 4;

    private readonly int _maxSteps;
    private readonly int _initialSteps;
    private readonly int _returnsBeforeGrowth;
    private readonly double _growthFactor;
    private readonly int _failuresBeforeIncrement;
    private int _consecutiveReturns;
    private int _failures;

    /// <summary>Creates the strategy.</summary>
    /// <param name="maxSteps">Upper limit of the strength. Must be &gt;= <paramref name="initialSteps"/>.</param>
    /// <param name="initialSteps">Strength at the start and after every improvement. Must be &gt;= 1.</param>
    /// <param name="returnsBeforeGrowth">
    /// Number of consecutive returns to the same minimum after which the strength is multiplied. Must be &gt;= 1.
    /// </param>
    /// <param name="growthFactor">Factor of the multiplication; the result is rounded up. Must be &gt; 1.</param>
    /// <param name="failuresBeforeIncrement">
    /// Number of jumps without improvement since the last change after which the strength is increased by one. Must be &gt;= 1.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is out of range.</exception>
    public AdaptiveJumpStrength(
        int maxSteps,
        int initialSteps = DefaultInitialSteps,
        int returnsBeforeGrowth = 3,
        double growthFactor = 1.5,
        int failuresBeforeIncrement = 10)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(initialSteps, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSteps, initialSteps);
        ArgumentOutOfRangeException.ThrowIfLessThan(returnsBeforeGrowth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(failuresBeforeIncrement, 1);
        // Negated comparison also rejects NaN.
        if (!(growthFactor > 1))
            throw new ArgumentOutOfRangeException(nameof(growthFactor), growthFactor, "The factor must be greater than 1.");

        _maxSteps = maxSteps;
        _initialSteps = initialSteps;
        _returnsBeforeGrowth = returnsBeforeGrowth;
        _growthFactor = growthFactor;
        _failuresBeforeIncrement = failuresBeforeIncrement;
        Steps = initialSteps;
    }

    /// <inheritdoc />
    public int Steps { get; private set; }

    /// <summary>Creates the default configuration: at most four steps per object.</summary>
    /// <param name="itemCount">Number of objects to order.</param>
    public static AdaptiveJumpStrength ForItemCount(int itemCount)
    {
        long maxSteps = Math.Clamp((long)itemCount * DefaultMaxStepsPerItem, DefaultInitialSteps, int.MaxValue);
        return new AdaptiveJumpStrength((int)maxSteps);
    }

    /// <inheritdoc />
    public void Adapt(JumpResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Outcome == JumpOutcome.Improved)
        {
            ChangeSteps(_initialSteps);
            return;
        }

        _failures++;
        _consecutiveReturns = result.Outcome == JumpOutcome.ReturnedToSameMinimum ? _consecutiveReturns + 1 : 0;

        if (_consecutiveReturns >= _returnsBeforeGrowth)
            ChangeSteps(Math.Ceiling(Steps * _growthFactor));
        else if (_failures >= _failuresBeforeIncrement)
            ChangeSteps(Steps + 1.0);
    }

    // Takes a double so that large values are limited before the conversion to int can overflow.
    private void ChangeSteps(double steps)
    {
        Steps = (int)Math.Min(steps, _maxSteps);
        _consecutiveReturns = 0;
        _failures = 0;
    }
}
