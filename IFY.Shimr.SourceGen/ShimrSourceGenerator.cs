using IFY.Shimr.SourceGen.CodeAnalysis;
using IFY.Shimr.SourceGen.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace IFY.Shimr.SourceGen;

[Generator]
internal class ShimrSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var shimProvider = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, ct) => ShimResolver.FindShimMethods(node, ct),
            static (ctx, _) => (InvocationExpressionSyntax)ctx.Node);
        var staticProvider = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, ct) => ShimResolver.FindStaticShimDefinitions(node, ct),
            static (ctx, _) => (InterfaceDeclarationSyntax)ctx.Node);

        var combined = context.CompilationProvider
            .Combine(shimProvider.Collect())
            .Combine(staticProvider.Collect());

        context.RegisterSourceOutput(combined, static (productionContext, source) =>
        {
            var ((compilation, shimNodes), staticNodes) = source;
            generateOutput(productionContext, compilation, shimNodes, staticNodes);
        });
    }

    private static void generateOutput(
        SourceProductionContext context,
        Compilation compilation,
        IEnumerable<InvocationExpressionSyntax> shimNodes,
        IEnumerable<InterfaceDeclarationSyntax> staticNodes)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var resolver = new ShimResolver();
            var semanticModels = new Dictionary<SyntaxTree, SemanticModel>();

            SemanticModel getSemanticModel(SyntaxNode node)
            {
                if (!semanticModels.TryGetValue(node.SyntaxTree, out var model))
                {
                    model = compilation.GetSemanticModel(node.SyntaxTree);
                    semanticModels[node.SyntaxTree] = model;
                }
                return model;
            }

            foreach (var shimNode in shimNodes)
            {
                if (context.CancellationToken.IsCancellationRequested)
                {
                    return;
                }
                resolver.ProcessShimMethods(shimNode, getSemanticModel(shimNode));
            }

            foreach (var staticNode in staticNodes)
            {
                if (context.CancellationToken.IsCancellationRequested)
                {
                    return;
                }
                resolver.ProcessStaticShim(staticNode, getSemanticModel(staticNode));
            }

            var bindings = resolver.ResolveAllShims();
            var writer = new GlobalCodeWriter(context, compilation);

            GlobalCodeWriter.WriteExtensionClass(writer, bindings);
            if (!bindings.Any())
            {
                Diag.WriteOutput("// Did not find any uses of Shimr");
                return;
            }

            GlobalCodeWriter.WriteFactoryClass(writer, bindings);

            var bindingsByDefinition = bindings.GroupBy(b => b.Definition).ToArray();
            foreach (var group in bindingsByDefinition)
            {
                group.Key.WriteShimClass(writer, group);
            }
        }
        catch (Exception ex)
        {
            context.CodeGenError(ex);
            throw;
        }
    }
}
