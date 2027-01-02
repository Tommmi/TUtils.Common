using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TUtils.Common.IndexedTables.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class IndexedTableGenerator : IIncrementalGenerator
{
    private const string AttributeName = "TUtils.Common.IndexedTableAttribute`1";

    private static readonly SymbolDisplayFormat QualifiedType = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly DiagnosticDescriptor InvalidDeclaration = new(
        "TUIT001", "Invalid indexed table declaration",
        "'{0}' must be a top-level, non-generic, non-static partial class",
        "IndexedTable", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidSchema = new(
        "TUIT002", "Invalid indexed table schema", "Indexed table '{0}': {1}",
        "IndexedTable", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var definitions = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (input, _) => ReadDefinition(input));

        context.RegisterSourceOutput(definitions, static (output, result) =>
        {
            var (table, diagnostic) = result;
            if (diagnostic is not null)
            {
                output.ReportDiagnostic(diagnostic);
            }
            else if (table is not null)
            {
                var source = SourceText.From(IndexedTableSource.Render(table), Encoding.UTF8);
                output.AddSource(table.HintName, source);
            }
        });
    }

    private static (IndexedTableDefinition? Definition, Diagnostic? Error) ReadDefinition(
        GeneratorAttributeSyntaxContext input)
    {
        var table = (INamedTypeSymbol)input.TargetSymbol;
        Location location = input.TargetNode.GetLocation();
        if (!IsSupportedDeclaration(table, input.TargetNode))
        {
            return (null, Diagnostic.Create(InvalidDeclaration, location, table.Name));
        }

        INamedTypeSymbol? attribute = input.Attributes[0].AttributeClass;
        if (attribute is null || attribute.TypeArguments[0].TypeKind == TypeKind.Error)
        {
            return default;
        }

        if (attribute.TypeArguments[0] is not INamedTypeSymbol row || !IsSupportedRowType(row))
        {
            return (null, Diagnostic.Create(InvalidSchema, location, table.Name,
                "the row type must be a non-nullable class or struct"));
        }

        string filterName = GetFilterName(table.Name);
        ImmutableArray<IPropertySymbol> columns = GetColumns(row).ToImmutableArray();
        string? error = ValidateSchema(table, attribute, filterName, columns);
        if (error is not null)
        {
            return (null, Diagnostic.Create(InvalidSchema, location, table.Name, error));
        }

        string namespaceName = table.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : table.ContainingNamespace.ToDisplayString(
                QualifiedType.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted));
        string accessibility = table.DeclaredAccessibility == Accessibility.Public ? "public" : "internal";
        var definition = new IndexedTableDefinition(
            namespaceName,
            table.Name,
            filterName,
            accessibility,
            row.ToDisplayString(QualifiedType),
            columns.Select(static column => new IndexedTableColumn(
                column.Name, column.Type.ToDisplayString(QualifiedType))).ToImmutableArray());
        return (definition, null);
    }

    private static bool IsSupportedDeclaration(INamedTypeSymbol table, SyntaxNode declaration)
    {
        if (declaration is not ClassDeclarationSyntax classDeclaration)
        {
            return false;
        }

        bool isPartial = classDeclaration.Modifiers.Any(SyntaxKind.PartialKeyword);
        bool isTopLevel = table.ContainingType is null && !table.IsFileLocal;
        return isPartial && isTopLevel && !table.IsGenericType && !table.IsStatic;
    }

    private static string GetFilterName(string tableName)
    {
        const string suffix = "Table";
        if (tableName.Length > suffix.Length && tableName.EndsWith(suffix, StringComparison.Ordinal))
        {
            return tableName.Substring(0, tableName.Length - suffix.Length) + "Filter";
        }

        return tableName + "Filter";
    }

    private static bool IsSupportedRowType(INamedTypeSymbol row)
    {
        return row.TypeKind is TypeKind.Class or TypeKind.Struct
            && !row.IsRefLikeType
            && row.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T;
    }

    private static IEnumerable<IPropertySymbol> GetColumns(INamedTypeSymbol row)
    {
        var memberNames = new HashSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? type = row; type is not null; type = type.BaseType)
        {
            foreach (ISymbol member in type.GetMembers())
            {
                if (!memberNames.Add(member.Name))
                {
                    continue;
                }

                if (member is IPropertySymbol
                    {
                        IsStatic: false,
                        IsIndexer: false,
                        GetMethod.DeclaredAccessibility: Accessibility.Public
                    } property)
                {
                    yield return property;
                }
            }
        }
    }

    private static string? ValidateSchema(
        INamedTypeSymbol table,
        INamedTypeSymbol attribute,
        string filterName,
        ImmutableArray<IPropertySymbol> columns)
    {
        bool hasSingleSchema = table.GetAttributes().Count(item => SymbolEqualityComparer.Default.Equals(
            item.AttributeClass?.OriginalDefinition, attribute.OriginalDefinition)) == 1;
        if (!hasSingleSchema)
        {
            return "declare exactly one row type";
        }

        if (columns.IsEmpty)
        {
            return "the row type must have at least one publicly readable instance property";
        }

        if (table.ContainingNamespace.GetTypeMembers(filterName, 0).Length > 0)
        {
            return $"a type named '{filterName}' already exists in this namespace";
        }

        IPropertySymbol? unsupported = columns.FirstOrDefault(static column =>
            column.Type.IsRefLikeType
            || column.Type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer or TypeKind.Dynamic);
        return unsupported is null ? null : $"property '{unsupported.Name}' cannot be used as an indexed column";
    }
}

internal sealed class IndexedTableDefinition(
    string namespaceName,
    string name,
    string filterName,
    string accessibility,
    string rowType,
    ImmutableArray<IndexedTableColumn> columns)
{
    public string NamespaceName { get; } = namespaceName;
    public string Name { get; } = name;
    public string FilterName { get; } = filterName;
    public string Accessibility { get; } = accessibility;
    public string RowType { get; } = rowType;
    public ImmutableArray<IndexedTableColumn> Columns { get; } = columns;

    public string HintName => string.IsNullOrEmpty(NamespaceName)
        ? $"{Name}.IndexedTable.g.cs"
        : $"{NamespaceName}.{Name}.IndexedTable.g.cs";
}

internal readonly struct IndexedTableColumn(string name, string type)
{
    public string Name { get; } = name;
    public string Type { get; } = type;
    public string ParameterName => char.ToLowerInvariant(Name[0]) + Name.Substring(1);
}
