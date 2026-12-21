using IFY.Shimr.SourceGen.Models;
using IFY.Shimr.SourceGen.Models.Bindings;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace IFY.Shimr.SourceGen.CodeAnalysis;

/// <summary>
/// Finds all uses of 'ObjectExtensions.Shim&lt;T&gt;(object)' extension method and 'ObjectExtensions.Create&lt;T&gt;()'.
/// </summary>
internal class ShimResolver(SourceProductionContext context)
{
    public SourceProductionContext Context => context;
    private readonly Dictionary<string, IShimDefinition> _pool = [];
    public IEnumerable<IShimDefinition> Definitions => _pool.Values;

    // TODO: only generate each shim once

    // Identify Shim<T>() and IgnoreMissingMembers<T>() usages.
    public static bool FindShimMethods(SyntaxNode node, CancellationToken cancellationToken)
    {
        return !cancellationToken.IsCancellationRequested
            && node is InvocationExpressionSyntax invokeExpr
            && invokeExpr.Expression is MemberAccessExpressionSyntax membAccessExpr
            && membAccessExpr.Name is GenericNameSyntax name
            && name.TypeArgumentList.Arguments.Count == 1
            && name.Identifier.ValueText is "Shim" or "IgnoreMissingMembers";
    }

    public static bool FindStaticShimDefinitions(SyntaxNode node, CancellationToken cancellationToken)
        => !cancellationToken.IsCancellationRequested && node is InterfaceDeclarationSyntax;

    // Create instance definition from code
    public InstanceShimDefinition? ProcessShimMethods(InvocationExpressionSyntax invokeExpr, SemanticModel semanticModel)
    {
        var membAccessExpr = (MemberAccessExpressionSyntax)invokeExpr.Expression;
        var genericName = (GenericNameSyntax)membAccessExpr.Name;
        var argType = genericName.TypeArgumentList.Arguments[0];

        var memberSymbolInfo = semanticModel.GetSymbolInfo(membAccessExpr.Name);
        if (memberSymbolInfo.Symbol != null
            && memberSymbolInfo.Symbol.ContainingType.ToDisplayString() is not GlobalCodeWriter.EXT_CLASSNAMEFULL
                and not "IFY.Shimr.ShimBuilder"
                and not "IFY.Shimr.Extensions.ShimBuilder")
        {
            return null;
        }

        // Arg type info
        var argTypeInfo = semanticModel.GetTypeInfo(argType).Type;
        if (argTypeInfo?.TypeKind != TypeKind.Interface)
        {
            // TODO: Errors.NonInterfaceError(invokeExpr, argTypeInfo);
            return null;
        }

        if (genericName.Identifier.ValueText == "IgnoreMissingMembers")
        {
            var ignored = GetOrCreateShim(argTypeInfo);
            ignored.IgnoreMissingMembers = true;
            return ignored;
        }

        // Underlying type info
        ITypeSymbol? targetType;
        if (invokeExpr.ArgumentList.Arguments.Count == 1)
        {
            targetType = semanticModel.GetTypeInfo(invokeExpr.ArgumentList.Arguments[0].Expression).Type;
        }
        else
        {
            targetType = semanticModel.GetTypeInfo(membAccessExpr.Expression).Type;
        }
        if (targetType?.ToDisplayString() is null or "object")
        {
            // TODO: Errors.NoTypeWarning(invokeExpr, targetType);
            return null;
        }

        // If calling IEnumerable<object>.Shim<T>() (or before ObjectExtensions.g.cs is emitted),
        // shim the element type instead of the collection itself.
        if (targetType.IsEnumerable(out var elementType) && elementType != null)
        {
            var isEnumerableOverload = memberSymbolInfo.Symbol is IMethodSymbol invokedMethod
                ? (invokedMethod.ReducedFrom ?? invokedMethod).Parameters.FirstOrDefault()?.Type.IsEnumerable(out _) == true
                : !argTypeInfo.IsEnumerable(out _);
            if (isEnumerableOverload)
            {
                if (elementType.ToDisplayString() is null or "object")
                {
                    // TODO: Errors.NoTypeWarning(invokeExpr, elementType);
                    return null;
                }
                targetType = elementType;
            }
        }

        // Register shim type
        if (GetOrCreate(argTypeInfo, false) is not InstanceShimDefinition shim)
        {
            context.FactoryAsInstanceShimError(invokeExpr, argTypeInfo);
            return null;
        }
        shim.AddTarget(targetType);
        return shim;
    }

    public IShimDefinition GetOrCreate(ITypeSymbol interfaceType, bool asFactory)
    {
        var key = interfaceType.ToFullName();
        if (!_pool.TryGetValue(key, out var shim))
        {
            shim = !asFactory
                ? new InstanceShimDefinition(interfaceType)
                : new ShimFactoryDefinition(interfaceType);
            _pool[key] = shim;
        }
        if (!asFactory && shim is not InstanceShimDefinition)
        {
            context.FactoryAsInstanceShimError(interfaceType.GetSyntaxNode(), interfaceType);
        }
        return shim;
    }
    public InstanceShimDefinition GetOrCreateShim(ITypeSymbol interfaceType)
        => (InstanceShimDefinition)GetOrCreate(interfaceType, false);
    public ShimFactoryDefinition GetOrCreateFactory(ITypeSymbol interfaceType)
        => (ShimFactoryDefinition)GetOrCreate(interfaceType, true);

    // StaticShimAttribute(Type)
    public void ProcessStaticShim(InterfaceDeclarationSyntax interfaceDeclaration, SemanticModel semanticModel)
    {
        // Factory interface type
        var factoryType = semanticModel.GetDeclaredSymbol(interfaceDeclaration);
        if (factoryType == null)
        {
            return;
        }

        // Get StaticShimAttribute(Type) on interface (currently only 1)
        var interfaceAttr = factoryType.GetAttribute<StaticShimAttribute>();
        var interfaceTargetType = interfaceAttr != null ? StaticShimAttribute.GetArgument(interfaceAttr) : null;
        if (interfaceAttr != null)
        {
            GetOrCreateFactory(factoryType);
        }

        foreach (var member in factoryType.GetMembers())
        {
            if (member is not (IPropertySymbol or IMethodSymbol))
            {
                continue;
            }

            // Find StaticShimAttribute(Type) on members (currently only 1 per member)
            var memberAttr = member.GetAttribute<StaticShimAttribute>();
            if (memberAttr != null && member.GetAttribute<ConstructorShimAttribute>() == null)
            {
                // Get type argument from attribute
                var typeArg = StaticShimAttribute.GetArgument(memberAttr);
                if (typeArg?.ToDisplayString() is null or "object")
                {
                    // TODO: Errors.NoTypeWarning(interfaceDeclaration, typeArg);
                    continue;
                }
                if (typeArg.TypeKind == TypeKind.Interface)
                {
                    // TODO: Errors.InterfaceUseError(interfaceDeclaration, typeArg);
                    continue;
                }

                GetOrCreateFactory(factoryType)
                    .SetMemberType(member, typeArg);
            }

            // Find ConstructorShimAttribute(Type) on methods (currently only 1 per member)
            if (member is IMethodSymbol methodSymbol)
            {
                var ctorAttr = methodSymbol.GetAttribute<ConstructorShimAttribute>();
                if (ctorAttr != null)
                {
                    // Get type argument from member attribute or StaticShimAttribute on interface
                    var typeArg = ConstructorShimAttribute.GetArgument(ctorAttr) ?? interfaceTargetType;
                    if (typeArg?.ToDisplayString() is null or "object")
                    {
                        // TODO: Errors.NoTypeWarning(interfaceDeclaration, typeArg);
                        continue;
                    }
                    if (typeArg.TypeKind == TypeKind.Interface)
                    {
                        // TODO: Errors.InterfaceUseError(interfaceDeclaration, typeArg);
                        continue;
                    }

                    // Check return type is valid
                    if (methodSymbol.ReturnType == null || (!methodSymbol.ReturnType.IsMatch(typeArg) && methodSymbol.ReturnType.TypeKind != TypeKind.Interface))
                    {
                        // TODO: Errors.InvalidReturnTypeError(...);
                        continue;
                    }

                    // Register shim factory
                    GetOrCreateFactory(factoryType)
                        .SetMemberType(methodSymbol, typeArg);
                }
            }
        }
    }

    /// <summary>
    /// Ensure that all implicit shims in registered shims are resolved.
    /// </summary>
    /// <returns>All current shims.</returns>
    public IList<IBinding> ResolveAllShims()
    {
        var bindings = new List<IBinding>();
        var shimsDone = new List<IShimDefinition>();
        var newShims = _pool.Values.Except(shimsDone).ToArray();
        while (newShims.Any())
        {
            foreach (var shimType in newShims)
            {
                shimType.Resolve(bindings, this);
            }
            shimsDone.AddRange(newShims);
            newShims = _pool.Values.Except(shimsDone).ToArray();
        }

        return bindings;
    }
}
