using FluentAssertions;

namespace TUtils.Common.Optimizer.Test;

// TST-21
[TestClass]
public class AdaptiveJumpStrengthTests
{
    private static void Adapt(IJumpStrengthStrategy strategy, JumpOutcome outcome, int times = 1)
    {
        for (int i = 0; i < times; i++)
            strategy.Adapt(new JumpResult(outcome, EvaluationCount: 1));
    }

    [TestMethod]
    public void Adapt_ThreeConsecutiveReturns_GrowsByFactorUpToLimit()
    {
        var strategy = new AdaptiveJumpStrength(maxSteps: 10);
        strategy.Steps.Should().Be(3);

        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 2);
        strategy.Steps.Should().Be(3);

        var observed = new List<int>();
        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum);
        observed.Add(strategy.Steps);
        for (int i = 0; i < 3; i++)
        {
            Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 3);
            observed.Add(strategy.Steps);
        }

        observed.Should().Equal(5, 8, 10, 10);
    }

    [TestMethod]
    public void Adapt_OtherMinimum_InterruptsSeriesOfReturns()
    {
        var strategy = new AdaptiveJumpStrength(maxSteps: 100);

        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 2);
        Adapt(strategy, JumpOutcome.ReachedOtherMinimum);
        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 2);

        strategy.Steps.Should().Be(3);
    }

    [TestMethod]
    public void Adapt_TenFailures_IncrementsByOneAndRestartsCounting()
    {
        var strategy = new AdaptiveJumpStrength(maxSteps: 100);

        Adapt(strategy, JumpOutcome.ReachedOtherMinimum, times: 9);
        strategy.Steps.Should().Be(3);
        Adapt(strategy, JumpOutcome.ReachedOtherMinimum);
        strategy.Steps.Should().Be(4);
        Adapt(strategy, JumpOutcome.ReachedOtherMinimum, times: 9);
        strategy.Steps.Should().Be(4);
    }

    [TestMethod]
    public void Adapt_BothRulesApply_GrowsByFactorOnly()
    {
        var strategy = new AdaptiveJumpStrength(maxSteps: 100);

        Adapt(strategy, JumpOutcome.ReachedOtherMinimum, times: 7);
        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 3);

        strategy.Steps.Should().Be(5);
    }

    [TestMethod]
    public void Adapt_Improvement_ResetsStrengthAndCounters()
    {
        var strategy = new AdaptiveJumpStrength(maxSteps: 100);
        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 5);
        strategy.Steps.Should().Be(5);

        Adapt(strategy, JumpOutcome.Improved);
        strategy.Steps.Should().Be(3);

        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum);
        strategy.Steps.Should().Be(3);
    }

    [TestMethod]
    public void Adapt_HugeStrength_DoesNotOverflow()
    {
        var strategy = new AdaptiveJumpStrength(maxSteps: int.MaxValue, initialSteps: int.MaxValue - 1);

        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 6);

        strategy.Steps.Should().Be(int.MaxValue);
    }

    [TestMethod]
    [DataRow(0, 3)]
    [DataRow(10, 40)]
    [DataRow(int.MaxValue, int.MaxValue)]
    public void ForItemCount_LimitsStrengthToFourStepsPerItem(int itemCount, int expectedLimit)
    {
        var strategy = AdaptiveJumpStrength.ForItemCount(itemCount);

        Adapt(strategy, JumpOutcome.ReturnedToSameMinimum, times: 300);

        strategy.Steps.Should().Be(expectedLimit);
    }

    [TestMethod]
    public void Constructor_InvalidArguments_Throw()
    {
        Action[] invalid =
        [
            () => new AdaptiveJumpStrength(maxSteps: 5, initialSteps: 0),
            () => new AdaptiveJumpStrength(maxSteps: 2, initialSteps: 3),
            () => new AdaptiveJumpStrength(maxSteps: 5, returnsBeforeGrowth: 0),
            () => new AdaptiveJumpStrength(maxSteps: 5, growthFactor: 1),
            () => new AdaptiveJumpStrength(maxSteps: 5, growthFactor: double.NaN),
            () => new AdaptiveJumpStrength(maxSteps: 5, failuresBeforeIncrement: 0),
        ];

        foreach (Action create in invalid)
            create.Should().Throw<ArgumentOutOfRangeException>();
    }
}
