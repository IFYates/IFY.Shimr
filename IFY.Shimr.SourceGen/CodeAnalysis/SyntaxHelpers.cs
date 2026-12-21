using IFY.Shimr.SourceGen.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security.Cryptography;

namespace IFY.Shimr.SourceGen.CodeAnalysis;

// TODO: Review
internal static class SyntaxHelpers
{
    public static bool AllParameterTypesMatch(this IMethodSymbol method, IEnumerable<IParameterSymbol> parameters)
    {
        // TODO: out, ref
        var parameterArray = parameters.ToArray();
        return method.Parameters.Length == parameterArray.Length
            && method.Parameters.Select(isParameterMatch).All(v => v);
        bool isParameterMatch(IParameterSymbol param1, int idx)
            => param1.GetArgumentShimType().IsMatch(parameterArray[idx].GetArgumentShimType());
    }

    /// <summary>
    /// Get all the members of this symbol, including those from base type.
    /// </summary>
    public static IEnumerable<ISymbol> GetAllMembers(this ITypeSymbol symbol)
    {
        if (symbol is INamedTypeSymbol typeSymbol && typeSymbol.IsUnboundGenericType)
        {
            symbol = typeSymbol.ConstructedFrom;
        }

        var members = symbol.GetMembers().Where(isMember).ToDictionary(m => m.GetMemberUniqueName());
        var baseSymbol = symbol.BaseType;
        while (baseSymbol != null)
        {
            foreach (var member in baseSymbol.GetMembers().Where(m => isMember(m) && m is not IMethodSymbol { MethodKind: MethodKind.Constructor }))
            {
                var key = member.GetMemberUniqueName();
                if (!members.TryGetValue(key, out var match))
                {
                    members.Add(key, member);
                }
                else if (!getBaseSymbol(match).Equals(getBaseSymbol(member), SymbolEqualityComparer.Default))
                {
                    members.Add($"{key}.{member.ContainingType.ToFullName()}", member);
                }
            }
            baseSymbol = baseSymbol.BaseType;
        }
        foreach (var member in symbol.AllInterfaces.SelectMany(i => i.GetMembers().Where(isMember)))
        {
            var key = member.GetMemberUniqueName();
            if (!members.TryGetValue(key, out var match))
            {
                members.Add(key, member);
            }
            else if (!getBaseSymbol(match).Equals(getBaseSymbol(member), SymbolEqualityComparer.Default))
            {
                var qualifiedKey = $"{key}.{member.ContainingType.ToFullName()}";
                if (!members.ContainsKey(qualifiedKey))
                {
                    members.Add(qualifiedKey, member);
                }
            }
        }

        return members.Values.ToArray();

        static bool isMember(ISymbol symbol)
            => symbol.Kind is SymbolKind.Event or SymbolKind.Field or SymbolKind.Property or SymbolKind.Method;
        static ISymbol getBaseSymbol(ISymbol symbol) => symbol switch
        {
            IMethodSymbol { IsOverride: true } method => method.OverriddenMethod!,
            IPropertySymbol { IsOverride: true } property => property.OverriddenProperty!,
            _ => symbol
        };
    }

    public static ITypeSymbol GetArgumentShimType(this IParameterSymbol arg, bool nullIfNoOverride = false)
    {
        // Look for TypeShimAttribute(Type) and return constructor arg
        var attr = arg.GetAttributes().SingleOrDefault(a => a.AttributeClass?.IsType<TypeShimAttribute>() == true);
        return attr != null
            ? TypeShimAttribute.GetArgument(attr)!
            : nullIfNoOverride ? null! : arg.Type;
    }

    public static AttributeData? GetAttribute<T>(this ISymbol symbol)
        where T : Attribute
    {
        return symbol?.GetAttributes()
            .FirstOrDefault(a => a.AttributeClass?.IsType<T>() == true);
    }

    public static string GetMemberUniqueName(this ISymbol member, bool includeContainingType = false)
    {
        var containingType = includeContainingType ? getBaseType(member) + "." : null!;
        return member switch
        {
            IEventSymbol => $"E:{containingType}{member.Name}",
            IFieldSymbol => $"F:{containingType}{member.Name}",
            IMethodSymbol method => $"M:{containingType}{member.Name}{(method.Arity > 0 ? $"`{method.Arity}" : null)}({string.Join(", ", method.Parameters.Select(formatParam))})",
            IPropertySymbol { IsIndexer: false } => $"P:{containingType}{member.Name}",
            IPropertySymbol { IsIndexer: true } indexer => $"I:{containingType}{member.Name}[{string.Join(", ", indexer.Parameters.Select(formatParam))}]",
            _ => throw new NotSupportedException($"Unhandled member type: {member.GetType().FullName}"),
        };

        static string formatParam(IParameterSymbol p)
            => p.RefKind == RefKind.None ? p.Type.ToFullName() : $"{p.RefKind}:{p.Type.ToFullName()}";

        static string? getBaseType(ISymbol member) => member switch
        {
            IMethodSymbol { IsOverride: true } method => getBaseType(method.OverriddenMethod!),
            IPropertySymbol { IsOverride: true } property => getBaseType(property.OverriddenProperty!),
            _ => member.ContainingType.ToFullName()
        };
    }

    public static SyntaxNode? GetSyntaxNode(this ISymbol symbol)
        => symbol?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();

    public static bool IsEnumerable(this ITypeSymbol type, out ITypeSymbol? elementType)
    {
        // Ignore string
        if (type.SpecialType == SpecialType.System_String)
        {
            elementType = null;
            return false;
        }

        // Array shim
        if (type is IArrayTypeSymbol arrayType)
        {
            elementType = arrayType.ElementType;
            return true;
        }

        // IEnumerable<> shim
        var candidates = type is INamedTypeSymbol namedType
            ? type.AllInterfaces.Add(namedType)
            : type.AllInterfaces;
        var ienum = candidates
            .Where(i => i.TypeKind == TypeKind.Interface && i.IsGenericType && i.TypeArguments.Length == 1)
            .FirstOrDefault(i => i.ToGenericName() == IENUM_TYPE);
        if (ienum != null)
        {
            elementType = ienum.TypeArguments[0];
            return true;
        }

        elementType = null;
        return false;
    }
    private static readonly string IENUM_TYPE = $"{typeof(IEnumerable<>).Namespace}.{nameof(IEnumerable<int>)}<>";

    public static string Hash(this string input)
    {
        using var md5 = MD5.Create();
        var buffer = Encoding.UTF8.GetBytes(input);
        var hash = md5.ComputeHash(buffer);
        return string.Concat(hash.Select(b => b.ToString("X2")));
    }

    /// <summary>
    /// Are <paramref name="type1"/> and <paramref name="type2"/> referring to the same type.
    /// </summary>
    public static bool IsMatch(this ITypeSymbol type1, ITypeSymbol? type2)
    {
        if (type2 == null)
        {
            return false;
        }
        if (type1 is ITypeParameterSymbol tp1 && type2 is ITypeParameterSymbol tp2)
        {
            return tp1.Ordinal == tp2.Ordinal;
        }
        return type1.Equals(type2, SymbolEqualityComparer.Default)
            || type1.ToFullName() == type2.ToFullName(); // HACK: System.Collections.Generic.IDictionary<T1, T2> comparison failing
    }
    /// <summary>
    /// Can <paramref name="type1"/> be used to refer to the use of <paramref name="type2"/>.
    /// This includes inheritiance.
    /// </summary>
    public static bool IsMatchable(this ITypeSymbol type1, ITypeSymbol? type2)
    {
        if (type2 == null)
        {
            return false;
        }
        if (type1.IsMatch(type2))
        {
            return true;
        }
        if (type1.TypeKind == TypeKind.Interface && type2.AllInterfaces.Any(type1.IsMatch))
        {
            return true;
        }
        var baseType = type2.BaseType;
        while (baseType != null)
        {
            if (type1.IsMatch(baseType))
            {
                return true;
            }
            baseType = baseType.BaseType;
        }
        return false;
    }

    public static bool IsType<T>(this ITypeSymbol symbol)
        => symbol.ToFullName() == typeof(T).FullName;

    private static readonly SymbolDisplayFormat _displayFormatFull = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
    );
    private static readonly SymbolDisplayFormat _displayFormatFullClassname = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.None,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
    );
    private static readonly SymbolDisplayFormat _displayFormatGeneric = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.None,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
    );
    public static string ToFullName(this ITypeSymbol type)
        => type.ToDisplayString(_displayFormatFull);
    public static string ToTypeName(this ITypeSymbol? type)
        => type == null || type.SpecialType == SpecialType.System_Void ? "void" : type.ToFullName();
    public static string ToClassName(this ITypeSymbol type)
        => type.ToDisplayString(_displayFormatFullClassname);
    public static string ToGenericName(this ITypeSymbol type)
        => type.ToDisplayString(_displayFormatGeneric) + GetGenericAritySuffix(type);
    public static string? GetGenericAritySuffix(this ITypeSymbol type)
        => type is INamedTypeSymbol { IsGenericType: true, Arity: > 0 } namedType
            ? $"<{new string(',', namedType.Arity - 1)}>"
            : null;

    public static string ToTypeParameterList(this IEnumerable<ITypeParameterSymbol> typeParameters, bool withAngles = true)
    {
        var args = string.Join(", ", typeParameters.Select(p => p.Name));
        return args.Length > 0 && withAngles ? $"<{args}>" : args;
    }
    public static string ToWhereClause(this IEnumerable<ITypeParameterSymbol> typeParameters)
    {
        // TODO: SymbolDisplayGenericsOptions.IncludeTypeConstraints exists
        var sb = new StringBuilder();
        foreach (var parameter in typeParameters)
        {
            var p = new StringBuilder();
            if (parameter.HasUnmanagedTypeConstraint)
            {
                p.Append(", unmanaged");
            }
            else if (parameter.HasValueTypeConstraint)
            {
                p.Append(", struct");
            }
            else if (parameter.HasReferenceTypeConstraint)
            {
                p.Append(parameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? ", class?" : ", class");
            }
            else if (parameter.HasNotNullConstraint)
            {
                p.Append(", notnull");
            }
            foreach (var classConstraint in parameter.ConstraintTypes.Where(t => t.TypeKind == TypeKind.Class))
            {
                p.Append(", ").Append(classConstraint.ToFullName());
            }
            foreach (var interfaceConstraint in parameter.ConstraintTypes.Where(t => t.TypeKind == TypeKind.Interface))
            {
                p.Append(", ").Append(interfaceConstraint.ToFullName());
            }
            foreach (var typeParamConstraint in parameter.ConstraintTypes.Where(t => t.TypeKind == TypeKind.TypeParameter))
            {
                p.Append(", ").Append(typeParamConstraint.ToFullName());
            }
            if (parameter.HasConstructorConstraint)
            {
                p.Append(", new()");
            }
            if (p.Length > 2)
            {
                sb.Append($" where {parameter.Name} : {p.Remove(0, 2)}");
            }
        }
        return sb.ToString();
    }
}
