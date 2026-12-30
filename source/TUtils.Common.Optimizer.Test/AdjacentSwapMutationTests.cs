using FluentAssertions;

namespace TUtils.Common.Optimizer.Test;

[TestClass]
public class AdjacentSwapMutationTests
{
    private readonly AdjacentSwapMutation _mutation = new();

    // TST-13
    [TestMethod]
    public void Mutate_OneStep_SwapsExactlyOneAdjacentPairWithoutWrapAround()
    {
        int[] parent = Enumerable.Range(0, 10).ToArray();

        for (int run = 0; run < 1000; run++)
        {
            int[] result = _mutation.Mutate(parent, steps: 1);

            int[] changed = Enumerable.Range(0, parent.Length).Where(i => result[i] != parent[i]).ToArray();
            changed.Should().HaveCount(2);
            (changed[1] - changed[0]).Should().Be(1);
            result[changed[0]].Should().Be(parent[changed[1]]);
            result[changed[1]].Should().Be(parent[changed[0]]);
        }

        parent.Should().Equal(Enumerable.Range(0, 10));
    }

    // Every adjacent swap changes the number of inversions by exactly one.
    [TestMethod]
    public async Task Mutate_SeveralSteps_AppliesThatManySwaps()
    {
        int[] parent = Enumerable.Range(0, 10).ToArray();

        for (int run = 0; run < 200; run++)
        {
            double inversions = await TestFunctions.Inversions(_mutation.Mutate(parent, steps: 5), default);

            inversions.Should().BeLessThanOrEqualTo(5);
            (inversions % 2).Should().Be(1);
        }
    }

    [TestMethod]
    public void Mutate_LessThanTwoElements_ReturnsCopy()
    {
        _mutation.Mutate([], steps: 3).Should().BeEmpty();
        _mutation.Mutate([7], steps: 3).Should().Equal(7);
    }

    [TestMethod]
    public void Mutate_LessThanOneStep_Throws()
    {
        FluentActions.Invoking(() => _mutation.Mutate([0, 1], steps: 0)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
