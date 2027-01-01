using System;

namespace TUtils.Common.StateMachine;

/// <summary>
/// Generates the typed signals, states, context, and initialization for a partial state machine.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GenerateStateMachineAttribute : Attribute
{
    /// <summary>Gets or sets the short names of the signals, such as <c>Connect</c>.</summary>
    public string[] Signals { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets the short names of the concrete states, such as <c>Connecting</c>.</summary>
    public string[] States { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets the name of the state entered by the generated factory.</summary>
    public string InitialState { get; set; } = string.Empty;
}
