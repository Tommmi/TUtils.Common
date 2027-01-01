using System.Threading.Tasks;
using TUtils.Common.StateMachine;
using TUtils.Common.Test.StateMachine.Signals;

namespace TUtils.Common.Test.StateMachine.Common
{
    public abstract class TestConnectorStateBase : State<TestConnectorStateBase, TestConnectorSignalBase, TestConnectorContext,ITestConnectorSignalExecuter>
        ,ITestConnectorSignalExecuter
    {
        /// <inheritdoc />
        protected TestConnectorStateBase(string stateName, TestConnectorContext context, IStateMachine4State<TestConnectorStateBase, TestConnectorSignalBase, ITestConnectorSignalExecuter> stateMachine)
            : base(stateName, context, stateMachine)
        {
        }

        /// <inheritdoc />
        public abstract Task OnSignalReconnect(SignalShouldReconnect signal);

        /// <inheritdoc />
        public abstract Task OnSignalConnect(SignalShouldConnect signal);
    }
}
