using FluentAssertions;

namespace TUtils.Common.Optimizer.Test;

[TestClass]
public class AdjacentSwapMutationTests
{
    // TST-13
    [TestMethod]
    public void Mutate_OneStep_SwapsExactlyOneAdjacentPairWithoutWrapAround()
    {
        var mutation = new AdjacentSwapMutation(steps: 1);
        int[] parent = Enumerable.Range(0, 10).ToArray();

        for (int run = 0; run < 1000; run++)
        {
            int[] result = mutation.Mutate(parent);

            int[] changed = Enumerable.Range(0, parent.Length).Where(i => result[i] != parent[i]).ToArray();
            changed.Should().HaveCount(2);
            (changed[1] - changed[0]).Should().Be(1);
            result[changed[0]].Should().Be(parent[changed[1]]);
            result[changed[1]].Should().Be(parent[changed[0]]);
        }

        parent.Should().Equal(Enumerable.Range(0, 10));
    }

    [TestMethod]
    public void Mutate_LessThanTwoElements_ReturnsCopy()
    {
        var mutation = new AdjacentSwapMutation(steps: 3);

        mutation.Mutate([]).Should().BeEmpty();
        mutation.Mutate([7]).Should().Equal(7);
    }
}
