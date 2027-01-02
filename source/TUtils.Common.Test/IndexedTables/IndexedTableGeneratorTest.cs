using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TUtils.Common.IndexedTables.Generator;

namespace TUtils.Common.Test.IndexedTables;

[TestClass]
public class IndexedTableGeneratorTest
{
    [TestMethod]
    public void WrongColumnTypesAndFiltersFailCompilation()
    {
        var (compilation, diagnostics) = Compile("""
            using TUtils.Common;

            public record Line(string Name);

            [IndexedTable<Line>]
            public partial class FirstTable { }
            [IndexedTable<Line>]
            public partial class SecondTable { }

            public static class Example
            {
                public static void Run()
                {
                    var table = new FirstTable();
                    table.FindByName(42);
                    table.Find(SecondFilter.ByName("Anna"));
                }
            }
            """);

        Assert.IsFalse(diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Diagnostic[] errors = compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        CollectionAssert.AreEqual(new[] { "CS1503", "CS1503" }, errors.Select(error => error.Id).ToArray(),
            string.Join("\n", errors.AsEnumerable()));
    }

    [TestMethod]
    [DataRow("public record Line(string Name);", "[IndexedTable<Line>] public class TestTable { }", "TUIT001")]
    [DataRow("public record Line;", "[IndexedTable<Line>] public partial class TestTable { }", "TUIT002")]
    public void InvalidDeclarationsProduceDiagnostic(string row, string declaration, string expectedId)
    {
        var (_, diagnostics) = Compile($"using TUtils.Common;\n{row}\n{declaration}");

        Diagnostic error = diagnostics.Single(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual(expectedId, error.Id);
    }

    private static (Compilation Compilation, ImmutableArray<Diagnostic> Diagnostics) Compile(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Append(typeof(IndexedTableAttribute<>).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("IndexedTableGeneratorTest",
            new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new IndexedTableGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var result, out var diagnostics);
        return (result, diagnostics);
    }
}
