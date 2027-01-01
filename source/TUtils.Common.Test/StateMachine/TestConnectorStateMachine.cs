using TUtils.Common.StateMachine;
using TUtils.Common.Test.StateMachine.Common;

namespace TUtils.Common.Test.StateMachine;

public class TestConnectorStateMachine : StateMachine<TestConnectorStateBase, TestConnectorSignalBase, TestConnectorContext,ITestConnectorSignalExecuter>
{
    /// <inheritdoc />
    public TestConnectorStateMachine(string stateMachineName)
        : base(stateMachineName)
    {
    }
}