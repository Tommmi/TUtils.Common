using System;
using System.Threading.Tasks;
using TUtils.Common.StateMachine;

namespace TUtils.Common.Test.StateMachine.Generated;

[GenerateStateMachine(
    Signals = new[] { "Connect", "Reconnect" },
    States = new[] { "Connecting", "Connected", "Reconnecting", "Initial" },
    InitialState = "Initial")]
internal sealed partial class TestConnectorStateMachine { }

internal partial class TestConnectorContext(Func<Task> connect)
{
    public Task ConnectAsync() => connect();
}

internal sealed partial class TestConnectorStateInitial
{
    public override Task OnSignalConnect(TestConnectorSignalConnect signal)
        => Switch2State(Context.Connecting);

    public override Task OnSignalReconnect(TestConnectorSignalReconnect signal)
        => Switch2State(Context.Connecting);
}

internal sealed partial class TestConnectorStateConnecting
{
    public override async Task OnEntered()
    {
        await Context.ConnectAsync();
        await Switch2State(Context.Connected);
    }

    public override Task OnSignalConnect(TestConnectorSignalConnect signal) => Task.CompletedTask;

    public override Task OnSignalReconnect(TestConnectorSignalReconnect signal) => Task.CompletedTask;
}

internal sealed partial class TestConnectorStateConnected
{
    public override Task OnSignalConnect(TestConnectorSignalConnect signal) => Task.CompletedTask;

    public override Task OnSignalReconnect(TestConnectorSignalReconnect signal)
        => Switch2State(Context.Reconnecting);
}

internal sealed partial class TestConnectorStateReconnecting
{
    public override Task OnSignalConnect(TestConnectorSignalConnect signal) => Task.CompletedTask;

    public override Task OnSignalReconnect(TestConnectorSignalReconnect signal) => Task.CompletedTask;
}
