using TUtils.Common.StateMachine;

namespace TUtils.Common.Test.StateMachine.Common;

public abstract class TestConnectorSignalBase : Signal<TestConnectorSignalBase, ITestConnectorSignalExecuter>
{
    /// <inheritdoc />
    protected TestConnectorSignalBase(string signalName)
        : base(signalName)
    {
    }
}