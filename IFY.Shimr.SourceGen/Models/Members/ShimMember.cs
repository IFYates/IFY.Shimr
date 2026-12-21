using IFY.Shimr.SourceGen.CodeAnalysis;
using IFY.Shimr.SourceGen.Models.Bindings;
using Microsoft.CodeAnalysis;

namespace IFY.Shimr.SourceGen.Models.Members;

/// <summary>
/// A shim member.
/// </summary>
internal abstract class ShimMember : IMember
{
    public sealed class ShimConstructorMember(IShimDefinition shim, IMethodSymbol symbol)
        : ShimMethodMember(shim, symbol, MemberType.Constructor), IParameterisedMember
    {
        protected override void AddInvocationCode(StringBuilder code, ShimMemberBinding binding, string? defTypeArgs)
        {
            code.Append($"new {binding.GetMemberCallee(this)}");
        }

        public override bool IsMatch(IMember member)
        {
            return member.Symbol is IMethodSymbol method
                && method.MethodKind == MethodKind.Constructor
                && ((IMethodSymbol)Symbol).AllParameterTypesMatch(method.Parameters);
        }
    }

    public sealed class ShimEventMember(IShimDefinition shim, IEventSymbol symbol)
        : ShimMember(shim, symbol, MemberType.Event)
    {
        private const string EVENT_CS = "            {0}event {1} {2}{3} {{"
            + " add {{ {4}.{5} += value; }}"
            + " remove {{ {4}.{5} -= value; }}"
            + " }}";

        public override ITypeSymbol? ReturnType { get; } = symbol.Type;

        public override void GenerateCode(StringBuilder code, ShimMemberBinding binding)
        {
            var callee = binding.GetMemberCallee(this);
            code.AppendFormat(
                EVENT_CS,
                !IsExplicit ? "public " : null,
                ReturnType.ToTypeName(),
                IsExplicit ? ContainingType.ToFullName() + "." : null,
                Name,
                callee,
                TargetName);
            code.AppendLine();
        }
    }

    public sealed class ShimIndexerMember(IShimDefinition shim, IPropertySymbol symbol)
        : ShimPropertyMember(shim, symbol, MemberType.Indexer)
    {
        public MemberParameter[] IndexerParameters { get; }
            = symbol.Parameters.Select(p => new MemberParameter(p)).ToArray();

        public string IndexerArgSignature => string.Join(", ", IndexerParameters.Select(p => p.ToString()));
        public string IndexerArgNames => string.Join(", ", IndexerParameters.Select(p => p.GetTargetArgumentCode()));

        public override bool IsMatch(IMember member)
        {
            return member.Symbol is IPropertySymbol { IsIndexer: true } indexer
                && (TargetName == Name || TargetName == indexer.MetadataName)
                && IndexerParameters.Length == indexer.Parameters.Length
                && IndexerParameters.Select((p, idx) => (p.UnderlyingType ?? p.Type).IsMatch(indexer.Parameters[idx].Type)).All(v => v);
        }

        public override void GenerateCode(StringBuilder code, ShimMemberBinding binding)
        {
            var codeArgs = new[]
            {
                !IsExplicit ? "public " : null,
                ReturnType.ToTypeName(),
                IsExplicit ? Symbol.ContainingType.ToFullName() + "." : null,
                $"this[{IndexerArgSignature}]",
                $"{binding.GetMemberCallee(this)}[{IndexerArgNames}]",
                GetShimCode(binding.TargetMember),
                GetUnshimCode("value", binding.TargetMember),
            };
            code.AppendFormat(PROP_CS, codeArgs);
            if (IsGet)
            {
                code.AppendFormat(PROP_GET_CS, codeArgs);
            }
            if (IsSet)
            {
                code.AppendFormat(PROP_SET_CS, codeArgs);
            }
            if (IsInit)
            {
                code.AppendFormat(PROP_INIT_CS, codeArgs);
            }
            code.AppendLine(" }");
        }
    }

    public class ShimMethodMember(IShimDefinition shim, IMethodSymbol symbol, MemberType type = MemberType.Method)
        : ShimMember(shim, symbol, type), IParameterisedMember
    {
        public MemberParameter[] Parameters { get; }
            = symbol.Parameters.Select(p => new MemberParameter(p)).ToArray();

        public override ITypeSymbol? ReturnType { get; } = symbol.ReturnType;

        public override void GenerateCode(StringBuilder code, ShimMemberBinding binding)
        {
            // Check if explicit implementation
            var name = IsExplicit ? $"{ContainingType.ToFullName()}.{Name}" : Name;
            code.Append("            ");
            if (!IsExplicit)
            {
                code.Append("public ");
            }

            if (!IsExplicit
                && Parameters.Length == 0
                && Name is nameof(ToString) or nameof(GetHashCode))
            {
                code.Append("override ");
            }

            string? defTypeArgs = null, whereClause = null;
            if (symbol.IsGenericMethod)
            {
                defTypeArgs = symbol.TypeParameters.ToTypeParameterList();
                whereClause = symbol.TypeParameters.ToWhereClause();
            }

            code.Append($"{ReturnType.ToTypeName()} {name}{defTypeArgs}(")
                .Append(string.Join(", ", Parameters.Select(p => p.ToString())))
                .Append($"){whereClause} => ");
            AddInvocationCode(code, binding, defTypeArgs);
            code.Append("(")
                .Append(string.Join(", ", Parameters.Select(p => p.GetTargetArgumentCode())))
                .Append($")")
                .Append(GetShimCode(binding.TargetMember))
                .AppendLine(";");
        }
        protected virtual void AddInvocationCode(StringBuilder code, ShimMemberBinding binding, string? defTypeArgs)
        {
            code.Append($"{binding.GetMemberCallee(this)}.{binding.TargetMember.Name}{defTypeArgs}");
        }

        public bool FirstParameterIsInstance(IParameterisedMember targetMethod)
        {
            return targetMethod.Parameters.Length == Parameters.Length + 1
                && targetMethod.Parameters[0].Type.IsMatchable(ContainingType);
        }

        public override bool IsMatch(IMember member)
        {
            return member.Symbol is IMethodSymbol method
                && method.MethodKind is MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation
                && method.Name == TargetName
                && ((IMethodSymbol)Symbol).AllParameterTypesMatch(method.Parameters);
        }

        public override void ResolveBindings(IList<IBinding> bindings, TargetMember targetMember, ShimResolver shimResolver, ShimTarget? target = null)
        {
            // Resolve parameter overrides
            foreach (var param in Parameters)
            {
                param.RegisterOverride(shimResolver);
            }

            base.ResolveBindings(bindings, targetMember, shimResolver, target);
        }
    }

    public class ShimPropertyMember(IShimDefinition shim, IPropertySymbol symbol, MemberType type = MemberType.Property)
        : ShimMember(shim, symbol, type)
    {
        public override ITypeSymbol? ReturnType { get; } = symbol.Type;

        public bool IsGet { get; }
            = symbol.GetMethod?.DeclaredAccessibility == Accessibility.Public;
        public bool IsSet { get; }
            = symbol.SetMethod?.DeclaredAccessibility == Accessibility.Public
            && symbol.SetMethod?.IsInitOnly == false;
        public bool IsInit { get; }
            = symbol.SetMethod?.DeclaredAccessibility == Accessibility.Public
            && symbol.SetMethod?.IsInitOnly == true;

        protected const string PROP_CS = "            {0}{1} {2}{3} {{";
        protected const string PROP_GET_CS = " get => {4}{5};";
        protected const string PROP_SET_CS = " set => {4} = {6};";
        protected const string PROP_INIT_CS = " init => throw new System.NotSupportedException(\"Init-only properties cannot be assigned on a shim.\");";

        public override void GenerateCode(StringBuilder code, ShimMemberBinding binding)
        {
            var codeArgs = new[]
            {
                !IsExplicit ? "public " : null,
                ReturnType.ToTypeName(),
                IsExplicit ? Symbol.ContainingType.ToFullName() + "." : null,
                Name,
                $"{binding.GetMemberCallee(this)}.{binding.TargetMember.Name}",
                GetShimCode(binding.TargetMember),
                GetUnshimCode("value", binding.TargetMember),
            };
            code.AppendFormat(PROP_CS, codeArgs);
            if (IsGet)
            {
                code.AppendFormat(PROP_GET_CS, codeArgs);
            }
            if (IsSet)
            {
                code.AppendFormat(PROP_SET_CS, codeArgs);
            }
            if (IsInit)
            {
                code.AppendFormat(PROP_INIT_CS, codeArgs);
            }
            code.AppendLine(" }");
        }
    }

    public static ShimMember? Parse(ISymbol symbol, IShimDefinition shim, IEnumerable<ISymbol> shimMembers)
    {
        // Get constructor attribute
        var isConstructor = shim is ShimFactoryDefinition
            && symbol.GetAttribute<ConstructorShimAttribute>() != null;

        // Build member
        ShimMember? member = symbol switch
        {
            ISymbol { IsAbstract: false } => null,
            IEventSymbol eventSymbol => new ShimEventMember(shim, eventSymbol),
            IPropertySymbol { IsIndexer: true } property => new ShimIndexerMember(shim, property),
            IPropertySymbol property => new ShimPropertyMember(shim, property),
            // TODO: property.ExplicitInterfaceImplementations.Any()?
            IMethodSymbol { MethodKind: MethodKind.EventAdd or MethodKind.EventRemove or MethodKind.ExplicitInterfaceImplementation or MethodKind.PropertyGet or MethodKind.PropertySet } => null,
            IMethodSymbol method => !isConstructor
                ? new ShimMethodMember(shim, method)
                : new ShimConstructorMember(shim, method),
            _ => throw new NotSupportedException($"Unhandled symbol type: {symbol.GetType().FullName}"),
        };

        // Check if explicit implementation
        if (member != null)
        {
            var key = symbol.GetMemberUniqueName(false);
            var similar = shimMembers.Where(m => !ReferenceEquals(m, symbol) && m.GetMemberUniqueName(false) == key).ToArray();
            if (similar.Any(m => m.ContainingType.AllInterfaces.Any(symbol.ContainingType.IsMatch)))
            {
                member.IsExplicit = true;
            }
        }

        return member;
    }

    public IShimDefinition Definition { get; }
    public ISymbol Symbol { get; }
    public INamedTypeSymbol ContainingType => Symbol.ContainingType;
    public bool IsFactoryMember { get; }
    public string Name => Symbol.Name;
    public MemberType Type { get; }
    public virtual ITypeSymbol? ReturnType { get; }
    public string TargetName { get; }
    public bool IsExplicit { get; private set; }

    public ShimTarget? TargetType { get; set; }
    public (ITypeSymbol ImplementationType, string? ImplementationName, ProxyBehaviour Behaviour)? Proxy { get; }

    private ShimMember(IShimDefinition shim, ISymbol symbol, MemberType type)
    {
        Definition = shim;
        Symbol = symbol;
        IsFactoryMember = shim is ShimFactoryDefinition;
        Type = type;

        // Check for proxy attribute
        var proxyAttr = Symbol.GetAttribute<ShimProxyAttribute>();
        if (proxyAttr != null)
        {
            Proxy = ShimProxyAttribute.GetArguments(proxyAttr);
        }

        // Check for rename via attribute
        var attr = symbol.GetAttribute<ShimAttribute>();
        if (attr != null)
        {
            var (DefinitionType, ImplementationName) = ShimAttribute.GetArguments(attr);
            TargetName = ImplementationName!;
            if (DefinitionType != null)
            {
                TargetType = new(DefinitionType);
            }
        }
        TargetName ??= Name;
    }

    public abstract void GenerateCode(StringBuilder code, ShimMemberBinding binding);

    public string? GetShimCode(TargetMember targetMember)
    {
        string? str = null;// $"/* {target.ReturnType.ToDisplayString()} */";
        if (ReturnType!.IsMatchable(targetMember.ReturnType))
        {
            return str;
        }

        // Array / enumerable shim
        if (ReturnType!.IsEnumerable(out var returnElementType)
            && targetMember.ReturnType!.IsEnumerable(out var targetElementType)
            && !returnElementType!.IsMatchable(targetElementType))
        {
            var selectCode = $"{str}.Select(e => e.Shim<{returnElementType!.ToFullName()}>())";
            return ReturnType is IArrayTypeSymbol
                ? $"{selectCode}.ToArray()"
                : selectCode;
        }

        // Only shim if it's an interface
        return ReturnType!.TypeKind != TypeKind.Interface ? str : $"{str}.Shim<{ReturnType.ToFullName()}>()";
    }
    public string GetUnshimCode(string name, TargetMember target)
    {
        if (ReturnType?.IsMatchable(target.ReturnType) != false)
        {
            return name;
        }

        if (target.ReturnType!.IsEnumerable(out var targetElement))
        {
            if (target.ReturnType is Microsoft.CodeAnalysis.IArrayTypeSymbol)
            {
                return $"((System.Collections.Generic.IEnumerable<IShim>){name}).Unshim<{targetElement!.ToFullName()}>().ToArray()";
            }
            return $"((System.Collections.Generic.IEnumerable<IShim>){name}).Unshim<{targetElement!.ToFullName()}>()";
        }
        return $"({target.ReturnType!.ToFullName()})((IShim){name}).Unshim()";
    }

    public virtual bool IsMatch(IMember member)
    {
        return member.Name == TargetName;
    }

    public virtual void ResolveBindings(IList<IBinding> bindings, TargetMember targetMember, ShimResolver shimResolver, ShimTarget? target = null)
    {
        var binding = targetMember.Target.GetBinding(this, targetMember, target);
        bindings.Add(binding);

        // Register return shim, if needed
        if (targetMember!.IsShimmableReturnType(this, out var targetElement, out var shimElement))
        {
            if (targetElement != null && shimElement != null)
            {
                binding.IsEnumerableReturnOverride = true;
                safeRegister(shimElement, targetElement);
            }
        }
        else if (ReturnType?.TypeKind == TypeKind.Interface && (targetElement == null || shimElement == null))
        {
            // Optimistic
            safeRegister(ReturnType, targetMember.ReturnType!);
        }
        else
        {
            // Error no matching return type
            shimResolver.Context.InvalidReturnTypeError(
                Symbol.GetSyntaxNode(),
                $"{targetMember.Target.FullTypeName}.{TargetName}",
                targetMember.ReturnType?.ToFullName() ?? "void");
            return;
        }

        void safeRegister(ITypeSymbol shimType, ITypeSymbol targetType)
        {
            var shim = shimResolver.GetOrCreate(shimType, false);
            if (shim is InstanceShimDefinition def)
            {
                def.AddTarget(targetType);
            }
            else
            {
                // TODO: Error for bad use of factory shim as instance shim
                // TODO: errors.CodeGenError(new Exception($"Fetching factory shim as instance shim: {targetMember.ContainingType}, {Symbol}"));
            }
        }
    }
}
