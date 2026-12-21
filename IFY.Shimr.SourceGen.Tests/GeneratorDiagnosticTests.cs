using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace IFY.Shimr.SourceGen.Tests;

[TestClass]
public class GeneratorDiagnosticTests
{
    private static IIncrementalGenerator createGenerator()
    {
        var dir = Path.GetDirectoryName(typeof(GeneratorDiagnosticTests).Assembly.Location)!;
        var solutionRoot = Path.GetFullPath(Path.Combine(dir, "..", "..", "..", ".."));
        var dllPath = Path.Combine(solutionRoot, "IFY.Shimr.SourceGen", "bin", "Debug", "netstandard2.0", "IFY.Shimr.SourceGen.dll");
        if (!File.Exists(dllPath))
        {
            dllPath = Path.Combine(solutionRoot, "IFY.Shimr.SourceGen", "bin", "Release", "netstandard2.0", "IFY.Shimr.SourceGen.dll");
        }

        var assembly = Assembly.LoadFrom(dllPath);
        var generatorType = assembly.GetType("IFY.Shimr.SourceGen.ShimrSourceGenerator", throwOnError: true)!;
        return (IIncrementalGenerator)Activator.CreateInstance(generatorType)!;
    }

    private static CSharpCompilation createCompilation(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToArray();

        return CSharpCompilation.Create(
            assemblyName: "TestConsumer",
            syntaxTrees: [syntaxTree],
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    [TestMethod]
    public void Emits_Api_sources_on_empty_compilation()
    {
        var compilation = createCompilation("// empty");
        var driver = CSharpGeneratorDriver.Create(createGenerator())
            .RunGenerators(compilation);

        var runResult = driver.GetRunResult().Results.Single();
        var hintNames = runResult.GeneratedSources.Select(s => s.HintName).ToArray();

        CollectionAssert.Contains(hintNames, "Api.IShim.g.cs");
        CollectionAssert.Contains(hintNames, "Api.ProxyBehaviour.g.cs");
        CollectionAssert.Contains(hintNames, "Api.ShimAttribute.g.cs");
        CollectionAssert.Contains(hintNames, "Api.ShimProxyAttribute.g.cs");
        CollectionAssert.Contains(hintNames, "Api.StaticShimAttribute.g.cs");
        CollectionAssert.Contains(hintNames, "Api.TypeShimAttribute.g.cs");
        CollectionAssert.Contains(hintNames, "Api.ConstructorShimAttribute.g.cs");
    }

    [TestMethod]
    public void Reports_SHIMR203_when_target_is_missing_member()
    {
        const string source = """
            using IFY.Shimr.Extensions;

            namespace Sample;

            public class Target
            {
                public string Existing => "ok";
            }

            public interface ITargetShim
            {
                string Existing { get; }
                void Missing();
            }

            public static class Usage
            {
                public static ITargetShim? Run(Target t) => t.Shim<ITargetShim>();
            }
            """;

        var compilation = createCompilation(source);
        var driver = CSharpGeneratorDriver.Create(createGenerator())
            .RunGenerators(compilation);

        var diagnostics = driver.GetRunResult().Diagnostics;
        Assert.IsTrue(diagnostics.Any(d => d.Id == "SHIMR203"),
            $"Expected SHIMR203 diagnostic, got: {string.Join(", ", diagnostics.Select(d => d.Id))}");
    }

    [TestMethod]
    public void IgnoreMissingMembers_suppresses_SHIMR203_and_emits_NotImplemented_stub()
    {
        const string source = """
            using IFY.Shimr;
            using IFY.Shimr.Extensions;

            namespace Sample;

            public class Target
            {
                public string Existing => "ok";
            }

            public interface ITargetShim
            {
                string Existing { get; }
                void Missing();
            }

            public static class Usage
            {
                public static ITargetShim? Run(Target t)
                {
                    ShimBuilder.IgnoreMissingMembers<ITargetShim>();
                    return t.Shim<ITargetShim>();
                }
            }
            """;

        var compilation = createCompilation(source);
        var driver = CSharpGeneratorDriver.Create(createGenerator())
            .RunGenerators(compilation);

        var result = driver.GetRunResult();
        Assert.IsFalse(result.Diagnostics.Any(d => d.Id == "SHIMR203"),
            $"Did not expect SHIMR203 diagnostic, got: {string.Join(", ", result.Diagnostics.Select(d => d.ToString()))}");

        var shimSource = result.Results.Single().GeneratedSources
            .Single(s => s.HintName.Contains("ITargetShim"))
            .SourceText.ToString();
        StringAssert.Contains(shimSource, "NotImplementedException");
    }

    [TestMethod]
    public void Generator_output_is_deterministic_across_runs()
    {
        const string source = """
            using IFY.Shimr.Extensions;

            namespace Sample;

            public class Target { public string Name => "a"; }
            public interface ITargetShim { string Name { get; } }
            public static class Usage { public static ITargetShim? Run(Target t) => t.Shim<ITargetShim>(); }
            """;

        var compilation = createCompilation(source);
        var run1 = CSharpGeneratorDriver.Create(createGenerator()).RunGenerators(compilation).GetRunResult();
        var run2 = CSharpGeneratorDriver.Create(createGenerator()).RunGenerators(compilation).GetRunResult();

        var sources1 = run1.Results.Single().GeneratedSources.Select(s => (s.HintName, Text: s.SourceText.ToString())).ToArray();
        var sources2 = run2.Results.Single().GeneratedSources.Select(s => (s.HintName, Text: s.SourceText.ToString())).ToArray();

        CollectionAssert.AreEqual(sources1, sources2);
    }

    [TestMethod]
    public void Incremental_rerun_removes_deleted_shim_definitions()
    {
        const string withShim = """
            using IFY.Shimr.Extensions;

            namespace Sample;

            public class Target { public string Name => "a"; }
            public interface IRemovedShim { string Name { get; } }
            public static class Usage { public static IRemovedShim? Run(Target t) => t.Shim<IRemovedShim>(); }
            """;

        const string withoutShim = """
            namespace Sample;

            public class Target { public string Name => "a"; }
            """;

        var tree1 = CSharpSyntaxTree.ParseText(withShim);
        var compilation1 = CSharpCompilation.Create(
            "TestConsumer",
            [tree1],
            AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
                .Select(a => MetadataReference.CreateFromFile(a.Location)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(createGenerator());
        driver = driver.RunGenerators(compilation1);
        Assert.IsTrue(driver.GetRunResult().Results.Single().GeneratedSources.Any(s => s.HintName.Contains("IRemovedShim")));

        var tree2 = CSharpSyntaxTree.ParseText(withoutShim);
        var compilation2 = compilation1.ReplaceSyntaxTree(tree1, tree2);
        driver = driver.RunGenerators(compilation2);
        var afterSources = driver.GetRunResult().Results.Single().GeneratedSources;

        Assert.IsFalse(afterSources.Any(s => s.HintName.Contains("IRemovedShim")),
            "Deleted shim should not remain in generated output after incremental re-run.");
        var extSource = afterSources.Single(s => s.HintName == "ObjectExtensions.g.cs").SourceText.ToString();
        Assert.IsFalse(extSource.Contains("IRemovedShim"),
            "ObjectExtensions.g.cs should not reference deleted shim after incremental re-run.");
    }
}
