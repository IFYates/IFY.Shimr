#if SHIMR_SG
using Microsoft.CodeAnalysis;
#endif

namespace IFY.Shimr;

/// <summary>
/// Mark signature type as being automatically shimmed from real implementation type
/// </summary>
/// <example>
/// <code>
/// public interface IClassConverter
/// {
///     IOther Convert([TypeShim(typeof(ConcreteArg))] IArg arg);
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false)]
public class TypeShimAttribute(Type realType) : Attribute
{
    /// <summary>
    /// The underlying type of the parameter.
    /// </summary>
    public Type RealType { get; } = realType;

#if SHIMR_SG
    internal static ITypeSymbol? GetArgument(AttributeData attribute)
    {
        return attribute.ConstructorArguments.Length == 1
            ? (ITypeSymbol)attribute.ConstructorArguments[0].Value!
            : null;
    }
#endif
}
