#if SHIMR_SG
using Microsoft.CodeAnalysis;
#endif

namespace IFY.Shimr;

/// <summary>
/// Mark individual properties/fields or methods as being static within another type, or the entire interface.
/// </summary>
/// <example>
/// <code>
/// [StaticShim(typeof(DateTime))]
/// public interface IDateTimeFactory
/// {
///     IDateTime Now { get; }
/// }
/// var factory = ShimBuilder.Create&lt;IDateTimeFactory&gt;();
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Interface | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false)]
public class StaticShimAttribute(Type targetType) : Attribute
{
    /// <summary>
    /// The type that implements this member.
    /// </summary>
    public Type? TargetType { get; } = targetType;
    /// <summary>
    /// True if this member calls a constructor on the target type.
    /// </summary>
    public bool IsConstructor { get; internal set; }

#if SHIMR_SG
    internal static ITypeSymbol? GetArgument(AttributeData attribute)
    {
        return attribute.ConstructorArguments.Length == 1
            ? attribute.ConstructorArguments[0].Value as ITypeSymbol
            : null;
    }
#endif
}
