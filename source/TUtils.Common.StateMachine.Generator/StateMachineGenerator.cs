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
            var (definition, error) = result;
            if (error is not null)
            {
                output.ReportDiagnostic(error);
                return;
            }

            if (definition is not null)
            {
                var source = SourceText.From(StateMachineSource.Render(definition), Encoding.UTF8);
                output.AddSource(definition.HintName, source);
            }
        });
    }

    private static (StateMachineDefinition? Definition, Diagnostic? Error) ReadDefinition(
        GeneratorAttributeSyntaxContext input, CancellationToken cancellationToken)
    {
        var type = (INamedTypeSymbol)input.TargetSymbol;
        var attribute = input.Attributes[0];
        bool hasSingleAttribute = type.GetAttributes().Count(
            item => SymbolEqualityComparer.Default.Equals(item.AttributeClass, attribute.AttributeClass)) == 1;
        if (!hasSingleAttribute)
        {
            return default;
        }

        if (!IsSupportedClass(type, input.TargetNode))
        {
            return (null, Diagnostic.Create(InvalidDeclaration, input.TargetNode.GetLocation(), type.Name));
        }

        StateMachineDefinition definition = CreateDefinition(type, attribute);
        string? error = GetConfigurationError(definition);
        if (error is null)
        {
            return (definition, null);
        }

        var location = attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();
        return (null, Diagnostic.Create(InvalidConfiguration, location, type.Name, error));
    }

    private static StateMachineDefinition CreateDefinition(INamedTypeSymbol type, AttributeData attribute)
    {
        string machinePrefix = type.Name.Substring(0, type.Name.Length - StateMachineDefinition.MachineSuffix.Length);
        string access = type.DeclaredAccessibility == Accessibility.Public ? "public" : "internal";
        string initialState = GetArgument(attribute, "InitialState").Value as string ?? string.Empty;
        return new StateMachineDefinition(
            GetNamespace(type),
            machinePrefix,
            access,
            ReadNames(attribute, "Signals"),
            ReadNames(attribute, "States"),
            initialState);
    }

    private static bool IsSupportedClass(INamedTypeSymbol type, SyntaxNode declaration)
    {
        if (declaration is not ClassDeclarationSyntax classDeclaration)
        {
            return false;
        }

        bool isPartial = classDeclaration.Modifiers.Any(SyntaxKind.PartialKeyword);
        bool isTopLevel = type.ContainingType is null && !type.IsFileLocal;
        bool canSupplyBaseClass = type.BaseType?.SpecialType == SpecialType.System_Object;
        bool canInstantiate = !type.IsGenericType
            && !type.IsStatic
            && !type.IsAbstract;
        bool hasMachineName = type.Name.Length > StateMachineDefinition.MachineSuffix.Length
            && type.Name.EndsWith(StateMachineDefinition.MachineSuffix, StringComparison.Ordinal);
        return isPartial && isTopLevel && canSupplyBaseClass && canInstantiate && hasMachineName;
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
        string? signalError = ValidateNames(definition.Signals, "Signals", "Base");
        if (signalError is not null)
        {
            return signalError;
        }

        string? stateError = ValidateNames(
            definition.States,
            "States",
            "Base",
            "Machine",
            definition.ContextName,
            StateMachineDefinition.InitializeStatesMethod,
            StateMachineDefinition.InitializedField);
        if (stateError is not null)
        {
            return stateError;
        }

        if (definition.States.IsEmpty)
        {
            return "declare at least one state in States";
        }

        if (!definition.States.Contains(definition.InitialState))
        {
            return "InitialState must name one of the declared states";
        }

        return null;
    }

    private static string? ValidateNames(ImmutableArray<string> names, string property, params string[] reserved)
    {
        if (names.IsDefault)
            return $"{property} must not be null";

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (!IsValidShortName(name))
                return $"'{name}' is not a valid short name in {property}";
            if (reserved.Contains(name))
                return $"'{name}' is reserved in {property}";
            if (!seen.Add(name))
                return $"'{name}' is declared more than once in {property}";
        }

        return null;
    }

    private static bool IsValidShortName(string name)
    {
        return name.Length > 0
            && name[0] != '@'
            && SyntaxFacts.IsValidIdentifier(name)
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;
    }
}

internal sealed class StateMachineDefinition(
    string @namespace,
    string prefix,
    string access,
    ImmutableArray<string> signals,
    ImmutableArray<string> states,
    string initialState)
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
    public string FrameworkTypeArguments => $"{StateBase}, {SignalBase}, {ContextName}, {ExecuterName}";
    public string HintName => (Namespace.Length == 0 ? MachineName : Namespace.Replace("@", "") + "." + MachineName)
        + ".g.cs";

    public string StateType(string name) => Prefix + "State" + name;
    public string SignalType(string name) => Prefix + "Signal" + name;
    public static string Handler(string name) => "OnSignal" + name;
}
