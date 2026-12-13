namespace Fmverify.Annotations.Analyzers;

using System;
using System.Collections.Immutable;
using System.Linq;
using Fmverify.Annotations.Analyzers.Parsing;
using Fmverify.Annotations.Analyzers.Semantic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PredicateExpressionAnalyzer : DiagnosticAnalyzer
{
    private const string AnnotationsNamespace = "Fmverify.Annotations";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            Diagnostics.FMV0001,
            Diagnostics.FMV0002,
            Diagnostics.FMV0003,
            Diagnostics.FMV0004,
            Diagnostics.FMV0005,
            Diagnostics.FMV0006,
            Diagnostics.FMV0007,
            Diagnostics.FMV0008,
            Diagnostics.FMV0009);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeAttribute, SyntaxKind.Attribute);
    }

    private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context)
    {
        var attributeSyntax = (AttributeSyntax)context.Node;

        var attrShortName = GetAttributeShortName(context, attributeSyntax);
        if (attrShortName is not ("Invariant" or "Measure" or "Requires" or "Ensures"))
            return;

        var argumentList = attributeSyntax.ArgumentList;
        if (argumentList == null || argumentList.Arguments.Count == 0)
            return;

        var firstArg = argumentList.Arguments[0];
        var exprSyntax = firstArg.Expression;

        string? exprText = null;
        var constant = context.SemanticModel.GetConstantValue(exprSyntax, context.CancellationToken);
        if (constant.HasValue && constant.Value is string s)
        {
            exprText = s;
        }
        else if (exprSyntax is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            exprText = literal.Token.ValueText;
        }

        if (exprText == null)
            return;

        if (!PredicateParser.TryParse(exprText, out var root, out var error))
        {
            // One character at the error: the parser knows where it stopped, not how far the
            // mistake reaches. An escape there is underlined whole.
            var location = PredicateLocation.Get(attributeSyntax, firstArg, error?.Position ?? 0, 1);
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.FMV0001,
                location,
                exprText,
                error?.Message ?? "unknown error"));
            return;
        }

        if (root == null)
            return;

        var oldNodes = PredicateParser.FindOldNodes(root).ToList();
        if (oldNodes.Count > 0 && attrShortName != "Ensures")
        {
            foreach (var oldNode in oldNodes)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.FMV0002,
                    PredicateLocation.Get(
                        attributeSyntax, firstArg, oldNode.Position, oldNode.End - oldNode.Position),
                    OldOperandText(exprText, oldNode),
                    attrShortName));
            }
            return;
        }

        // Binder scoping is purely syntactic — a name bound twice is wrong regardless of what any
        // name resolves to — so it runs for every attribute, including [Requires] and [Ensures],
        // and cannot false-positive the way member resolution would.
        PredicateSemanticValidator.ValidateBinderScoping(
            context, attributeSyntax, firstArg, exprText, root);

        // [Requires] and [Ensures] are receiver-independent, so the validator resolves only the
        // calls whose receiver names a type. See PredicateSemanticValidator.Validate.
        PredicateSemanticValidator.Validate(context, attributeSyntax, firstArg, exprText, root, attrShortName);
    }

    private static string? GetAttributeShortName(SyntaxNodeAnalysisContext context, AttributeSyntax attributeSyntax)
    {
        var typeInfo = context.SemanticModel.GetTypeInfo(attributeSyntax, context.CancellationToken);
        string? name = null;
        if (typeInfo.Type is INamedTypeSymbol attributeType && attributeType.TypeKind != TypeKind.Error)
        {
            // The checker matches attribute types by full type name, so a resolved attribute from
            // any other namespace is not ours, however its short name reads. Only an attribute that
            // does not resolve at all (mid-edit, missing reference) falls back to the syntax below.
            if (attributeType.ContainingNamespace?.ToDisplayString() != AnnotationsNamespace)
                return null;

            name = attributeType.Name;
        }
        else
        {
            name = attributeSyntax.Name switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                QualifiedNameSyntax q => q.Right.Identifier.ValueText,
                AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
                _ => attributeSyntax.Name.ToString(),
            };
        }

        if (name != null && name.EndsWith("Attribute", StringComparison.Ordinal))
        {
            name = name.Substring(0, name.Length - "Attribute".Length);
        }

        return name;
    }

    /// <summary>
    /// The operand of an <c>old(...)</c> call as the user wrote it, between its parentheses, so
    /// FMV0002 quotes <c>old(Queue.Count)</c> rather than a reconstruction of it.
    /// </summary>
    private static string OldOperandText(string exprText, PredicateNode.Old oldNode)
    {
        var open = exprText.IndexOf('(', oldNode.Position);
        return exprText.Substring(open + 1, oldNode.End - 1 - (open + 1)).Trim();
    }
}
