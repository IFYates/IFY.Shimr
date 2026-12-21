using IFY.Shimr.SourceGen.CodeAnalysis;
using IFY.Shimr.SourceGen.Models.Members;
using Microsoft.CodeAnalysis;

namespace IFY.Shimr.SourceGen.Models.Bindings;

/// <summary>
/// A binding between a <see cref="ShimMember"/> and a proxy member instead of an actual <paramref name="target"/> member.
/// </summary>
/// <param name="shimMember">The shim that this proxy is a member of.</param>
/// <param name="target">The shim target.</param>
/// <param name="proxyMember">The proxy implementation to use.</param>
/// <param name="targetMember">The overridden member of the <see cref="ShimTarget"/>.</param>
internal class ShimMemberProxyBinding(ShimMember shimMember, ShimTarget target, TargetMember proxyMember, TargetMember? targetMember)
    : ShimMemberBinding(shimMember, proxyMember, target)
{
    private const string PROXY_MEMBER_RECURSIVE_CS = @"            [System.ThreadStatic]
            private static bool _isRecursing_{14};
            public {0} {1}{15}({2}){16}
            {{
                if (_isRecursing_{14})
                {{
                    {10}(({9})((IShim)this).Unshim()).{12}{15}({13}){8};{11}
                }}
                _isRecursing_{14} = true;
                try
                {{
                    {10}{3}.{4}{15}({5}{6}{7}){8};
                }}
                finally
                {{
                    _isRecursing_{14} = false;
                }}
            }}";
    private const string PROXY_MEMBER_CS = @"            public {0} {1}{15}({2}){16} => {3}.{4}{15}({5}{6}{7}){8};";

    public override void GenerateCode(ICodeWriter writer)
    {
        var code = new StringBuilder();
        switch (ShimMember)
        {
            case ShimMember.ShimMethodMember methodMember:
                writeMethod(code, methodMember);
                break;
            case ShimMember.ShimPropertyMember:
                ShimMember.GenerateCode(code, this);
                break;
            default:
                code.AppendLine("// TODO: ShimMemberProxyBinding.GenerateCode " + ShimMember.Type);
                break;
        }
        writer.Append(code.ToString());
    }

    private void writeMethod(StringBuilder code, ShimMember.ShimMethodMember methodMember)
    {
        var proxyMethod = (IParameterisedMember)TargetMember;
        var hasThisParam = methodMember.FirstParameterIsInstance(proxyMethod);
        var proxyParams = hasThisParam ? proxyMethod.Parameters.Skip(1).ToArray() : proxyMethod.Parameters;
        var isVoid = ShimMember.ReturnType?.ToDisplayString() is null or "void";
        var methodSymbol = methodMember.Symbol as IMethodSymbol;
        var defTypeArgs = methodSymbol is { IsGenericMethod: true } ? methodSymbol.TypeParameters.ToTypeParameterList() : null;
        var whereClause = methodSymbol is { IsGenericMethod: true } ? methodSymbol.TypeParameters.ToWhereClause() : null;
        var recursionFieldSuffix = methodMember.Symbol.GetMemberUniqueName().Hash();

        var proxyArgs = string.Join(", ", methodMember.Parameters.Select((p, idx) =>
            idx < proxyParams.Length ? p.GetTargetArgumentCode() : p.Name));
        var targetArgs = string.Join(", ", methodMember.Parameters.Select(p => p.GetTargetArgumentCode()));

        var codeArgs = new[]
        {
            !isVoid ? ShimMember.ReturnType.ToTypeName() : "void",
            ShimMember.Name,
            string.Join(", ", methodMember.Parameters.Select(p => p.ToString())),
            GetMemberCallee(methodMember),
            TargetMember.Name,
            hasThisParam ? "this" : null,
            hasThisParam && proxyParams.Length > 0 ? ", " : null,
            proxyArgs,
            methodMember.GetShimCode(TargetMember),
            Target.FullTypeName,
            !isVoid ? "return " : null,
            isVoid ? " return;" : null,
            targetMember?.Name ?? ShimMember.Name,
            targetArgs,
            recursionFieldSuffix,
            defTypeArgs,
            whereClause
        };

        // TODO: ICodeWriter.HasStackTraceHiddenAttribute
        //code.AppendLine("            [System.Diagnostics.StackTraceHiddenAttribute]");

        if (ShimMember.Proxy!.Value.Behaviour is ProxyBehaviour.Graceful or ProxyBehaviour.Override
            && targetMember != null && hasThisParam
            && targetMember.IsShimmableReturnType(TargetMember))
        {
            code.AppendFormat(PROXY_MEMBER_RECURSIVE_CS, codeArgs)
                .AppendLine();
        }
        else
        {
            code.AppendFormat(PROXY_MEMBER_CS, codeArgs)
                .AppendLine();
        }
    }
}
