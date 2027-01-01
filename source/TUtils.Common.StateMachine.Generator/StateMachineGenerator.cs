using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TUtils.Common.StateMachine.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class StateMachineGenerator : IIncrementalGenerator
{
    private const string AttributeName = "TUtils.Common.StateMachine.GenerateStateMachineAttribute";

    private static readonly DiagnosticDescriptor InvalidDeclaration = new(
        "TUSM001", "Invalid state machine declaration",
        "'{0}' must be a top-level, non-generic, non-abstract partial class named XXXStateMachine with no custom base class",
        "StateMachine", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidConfiguration = new(
        "TUSM002", "Invalid state machine configuration",
        "State machine '{0}': {1}", "StateMachine", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var definitions = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (input, cancellationToken) => ReadDefinition(input, cancellationToken));

        context.RegisterSourceOutput(definitions, static (output, result) =>
        {
            if (result.Error is not null)
                output.ReportDiagnostic(result.Error);
            else if (result.Definition is { } definition)
                output.AddSource(definition.HintName, SourceText.From(StateMachineSource.Render(definition), Encoding.UTF8));
        });
    }

    private static (StateMachineDefinition? Definition, Diagnostic? Error) ReadDefinition(
        GeneratorAttributeSyntaxContext input, CancellationToken cancellationToken)
    {
        var type = (INamedTypeSymbol)input.TargetSymbol;
        var attribute = input.Attributes[0];
        if (type.GetAttributes().Count(item => SymbolEqualityComparer.Default.Equals(
                item.AttributeClass, attribute.AttributeClass)) != 1)
            return default;

        if (!IsSupportedClass(type, input.TargetNode))
            return (null, Diagnostic.Create(InvalidDeclaration, input.TargetNode.GetLocation(), type.Name));

        var definition = new StateMachineDefinition(
            GetNamespace(type),
            type.Name.Substring(0, type.Name.Length - StateMachineDefinition.MachineSuffix.Length),
            type.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            ReadNames(attribute, "Signals"),
            ReadNames(attribute, "States"),
            GetArgument(attribute, "InitialState").Value as string ?? string.Empty);
        if (GetConfigurationError(definition) is { } error)
        {
            var location = attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();
            return (null, Diagnostic.Create(InvalidConfiguration, location, type.Name, error));
        }

        return (definition, null);
    }

    private static bool IsSupportedClass(INamedTypeSymbol type, SyntaxNode declaration)
    {
        return declaration is ClassDeclarationSyntax classDeclaration
            && classDeclaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            && type.ContainingType is null
            && !type.IsFileLocal
            && !type.IsGenericType
            && !type.IsStatic
            && !type.IsAbstract
            && type.BaseType?.SpecialType == SpecialType.System_Object
            && type.Name.Length > StateMachineDefinition.MachineSuffix.Length
            && type.Name.EndsWith(StateMachineDefinition.MachineSuffix, StringComparison.Ordinal);
    }

    private static string GetNamespace(INamedTypeSymbol type)
    {
        return type.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : type.ContainingNamespace.ToDisplayString(
                SymbolDisplayFormat.FullyQualifiedFormat.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted));
    }

    private static ImmutableArray<string> ReadNames(AttributeData attribute, string name)
    {
        var argument = GetArgument(attribute, name);
        if (argument.Kind != TypedConstantKind.Array)
            return ImmutableArray<string>.Empty;
        if (argument.IsNull)
            return default;

        return argument.Values.Select(static item => item.Value as string ?? string.Empty).ToImmutableArray();
    }

    private static TypedConstant GetArgument(AttributeData attribute, string name)
        => attribute.NamedArguments.FirstOrDefault(argument => argument.Key == name).Value;

    private static string? GetConfigurationError(StateMachineDefinition definition)
    {
        if (ValidateNames(definition.Signals, "Signals", "Base") is { } signalError)
            return signalError;

        if (ValidateNames(definition.States, "States", "Base", "Machine", definition.ContextName,
                StateMachineDefinition.InitializeStatesMethod, StateMachineDefinition.InitializedField) is { } stateError)
            return stateError;

        if (definition.States.IsEmpty)
            return "declare at least one state in States";
        if (!definition.States.Contains(definition.InitialState))
            return "InitialState must name one of the declared states";

        return null;
    }

    private static string? ValidateNames(ImmutableArray<string> names, string property, params string[] reserved)
    {
        if (names.IsDefault)
            return $"{property} must not be null";

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (name.Length == 0 || name[0] == '@' || !SyntaxFacts.IsValidIdentifier(name)
                || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
                return $"'{name}' is not a valid short name in {property}";
            if (reserved.Contains(name))
                return $"'{name}' is reserved in {property}";
            if (!seen.Add(name))
                return $"'{name}' is declared more than once in {property}";
        }

        return null;
    }
}

internal sealed class StateMachineDefinition(
    string @namespace, string prefix, string access,
    ImmutableArray<string> signals, ImmutableArray<string> states, string initialState)
{
    public const string MachineSuffix = "StateMachine";
    public const string InitializeStatesMethod = "InitializeGeneratedStates";
    public const string InitializedField = "generatedStatesInitialized";

    public string Namespace { get; } = @namespace;
    public string Prefix { get; } = prefix;
    public string Access { get; } = access;
    public ImmutableArray<string> Signals { get; } = signals;
    public ImmutableArray<string> States { get; } = states;
    public string InitialState { get; } = initialState;

    public string MachineName => Prefix + MachineSuffix;
    public string ContextName => Prefix + "Context";
    public string ExecuterName => "I" + Prefix + "SignalExecuter";
    public string StateBase => StateType("Base");
    public string SignalBase => SignalType("Base");
    public string HintName => (Namespace.Length == 0 ? MachineName : Namespace.Replace("@", "") + "." + MachineName)
        + ".g.cs";

    public string StateType(string name) => Prefix + "State" + name;
    public string SignalType(string name) => Prefix + "Signal" + name;
    public static string Handler(string name) => "OnSignal" + name;
}
