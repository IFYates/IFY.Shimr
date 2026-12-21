using IFY.Shimr.SourceGen.CodeAnalysis;
using IFY.Shimr.SourceGen.Models.Members;

namespace IFY.Shimr.SourceGen.Models.Bindings;

internal class MissingMemberBinding(IShimDefinition shim, ShimTarget target, ShimMember member)
    : NullBinding(shim, target)
{
    public override void GenerateCode(ICodeWriter writer)
    {
        var access = member.IsExplicit ? string.Empty : "public ";
        var explicitPrefix = member.IsExplicit ? $"{member.ContainingType.ToFullName()}." : string.Empty;
        switch (member)
        {
            case ShimMember.ShimMethodMember method:
                var genericParameters = method.Symbol is Microsoft.CodeAnalysis.IMethodSymbol { IsGenericMethod: true } methodSymbol
                    ? methodSymbol.TypeParameters.ToTypeParameterList()
                    : null;
                var whereClause = method.Symbol is Microsoft.CodeAnalysis.IMethodSymbol { IsGenericMethod: true } genericSymbol
                    ? genericSymbol.TypeParameters.ToWhereClause()
                    : null;
                writer.AppendLine($"            {access}{method.ReturnType.ToTypeName()} {explicitPrefix}{method.Name}{genericParameters}(" +
                    string.Join(", ", method.Parameters.Select(p => p.ToString())) + $"){whereClause} => throw new System.NotImplementedException();");
                break;

            case ShimMember.ShimIndexerMember indexer:
                writer.AppendLine($"            {access}{indexer.ReturnType.ToTypeName()} {explicitPrefix}this[{indexer.IndexerArgSignature}] {{");
                if (indexer.IsGet)
                {
                    writer.AppendLine("                get => throw new System.NotImplementedException();");
                }
                if (indexer.IsSet)
                {
                    writer.AppendLine("                set => throw new System.NotImplementedException();");
                }
                if (indexer.IsInit)
                {
                    writer.AppendLine("                init => throw new System.NotImplementedException();");
                }
                writer.AppendLine("            }");
                break;

            case ShimMember.ShimPropertyMember property:
                writer.AppendLine($"            {access}{property.ReturnType.ToTypeName()} {explicitPrefix}{property.Name} {{");
                if (property.IsGet)
                {
                    writer.AppendLine("                get => throw new System.NotImplementedException();");
                }
                if (property.IsSet)
                {
                    writer.AppendLine("                set => throw new System.NotImplementedException();");
                }
                if (property.IsInit)
                {
                    writer.AppendLine("                init => throw new System.NotImplementedException();");
                }
                writer.AppendLine("            }");
                break;

            case ShimMember.ShimEventMember eventMember:
                writer.AppendLine($"            {access}event {eventMember.ReturnType.ToTypeName()} {explicitPrefix}{eventMember.Name} {{");
                writer.AppendLine("                add => throw new System.NotImplementedException();");
                writer.AppendLine("                remove => throw new System.NotImplementedException();");
                writer.AppendLine("            }");
                break;
        }
    }
}
