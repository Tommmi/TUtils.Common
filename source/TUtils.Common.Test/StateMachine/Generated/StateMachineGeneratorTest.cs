using System;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.StateMachine;
using TUtils.Common.StateMachine.Generator;

namespace TUtils.Common.Test.StateMachine.Generated;

[TestClass]
public class StateMachineGeneratorTest
{
    [TestMethod]
    public async Task GeneratedSignalsDispatchToTheCurrentStateAndAwaitItsTransition()
    {
        var connecting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = new TestConnectorContext(() =>
        {
            connecting.SetResult();
            return release.Task;
        });
        var machine = await TestConnectorStateMachine.CreateAsync(context);
        Assert.AreSame(context.Initial, machine.CurrentState);

        var connect = machine.Trigger(new TestConnectorSignalConnect());
        try
        {
            await connecting.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreSame(context.Connecting, machine.CurrentState);
            Assert.IsFalse(connect.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await connect.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.AreSame(context.Connected, machine.CurrentState);
        await machine.Trigger(new TestConnectorSignalReconnect());
        Assert.AreSame(context.Reconnecting, machine.CurrentState);
        await machine.Trigger(new TestConnectorSignalConnect());
        Assert.AreSame(context.Reconnecting, machine.CurrentState);
    }

    [TestMethod]
    public async Task ASecondMachineCannotReplaceTheContextStates()
    {
        var context = new TestConnectorContext(() => Task.CompletedTask);
        var machine = await TestConnectorStateMachine.CreateAsync(context);
        var initialState = context.Initial;

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => TestConnectorStateMachine.CreateAsync(context));

        Assert.AreSame(initialState, context.Initial);
        Assert.AreSame(initialState, machine.CurrentState);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MissingSignalHandlerFailsCompilation(bool declarePartialState)
    {
        var source = """
            using System.Threading.Tasks;
            using TUtils.Common.StateMachine;

            [GenerateStateMachine(Signals = new[] { "Connect", "Reconnect" }, States = new[] { "Initial" },
                InitialState = "Initial")]
            public sealed partial class ConnectorStateMachine { }
            """;
        if (declarePartialState)
            source += "\n" + """
                public sealed partial class ConnectorStateInitial
                {
                    public override Task OnSignalConnect(ConnectorSignalConnect signal) => Task.CompletedTask;
                }
                """;

        var (compilation, generatorDiagnostics) = Compile(source);
        Assert.IsFalse(generatorDiagnostics.Any(item => item.Severity == DiagnosticSeverity.Error));
        var errors = compilation.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(declarePartialState ? 1 : 2, errors.Length, string.Join("\n", errors.AsEnumerable()));
        Assert.IsTrue(errors.All(item => item.Id == "CS0534"), string.Join("\n", errors.AsEnumerable()));
        Assert.IsTrue(errors.Any(item => item.GetMessage(CultureInfo.InvariantCulture).Contains("OnSignalReconnect")));
    }

    [TestMethod]
    public void InitialStateMustBeDeclared()
    {
        var (_, diagnostics) = Compile("""
            using TUtils.Common.StateMachine;

            [GenerateStateMachine(Signals = new[] { "Connect" }, States = new[] { "Initial" },
                InitialState = "Unknown")]
            public sealed partial class ConnectorStateMachine { }
            """);

        var error = diagnostics.Single(item => item.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual("TUSM002", error.Id);
        StringAssert.Contains(error.GetMessage(CultureInfo.InvariantCulture), "InitialState");
    }

    private static (Compilation Compilation, ImmutableArray<Diagnostic> Diagnostics) Compile(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Append(typeof(GenerateStateMachineAttribute).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GeneratorTest", new[] { CSharpSyntaxTree.ParseText(source) },
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new StateMachineGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var result, out var diagnostics);
        return (result, diagnostics);
    }
}
