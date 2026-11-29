namespace Fmverify.Annotations.Analyzers;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Turns a span of the predicate's <em>value</em> (what the parser saw) into a source location.
///
/// <para>The two differ wherever the literal is not a one-to-one copy of its value: an escape
/// such as <c>\t</c> is two source characters for one value character, a verbatim string's
/// doubled quote likewise, and a raw string opens with three or more quotes. Adding the value
/// offset to the opening quote would underline the wrong characters after the first escape, so
/// every value character is mapped to where it starts in the source.</para>
///
/// <para>When the literal cannot be mapped — a constant or <c>nameof</c> argument, a multi-line
/// raw string with its indentation stripping, or anything whose mapping does not reproduce the
/// value — the whole argument is underlined instead, which is never wrong, only coarse.</para>
/// </summary>
internal static class PredicateLocation
{
    private const char Backslash = (char)92;
    private const char Quote = '"';

    public static Location Get(
        AttributeSyntax attributeSyntax,
        AttributeArgumentSyntax argSyntax,
        int position,
        int length)
    {
        if (argSyntax.Expression is LiteralExpressionSyntax literal &&
            TryMapValueToSource(literal.Token) is { } starts)
        {
            // starts has one entry per value character plus one for the closing delimiter.
            var valueLength = starts.Length - 1;
            if (valueLength > 0)
            {
                // A position at or past the end (an expression that ended too early) underlines
                // the last character rather than the closing quote.
                var first = Math.Min(Math.Max(0, position), valueLength - 1);
                var last = Math.Min(first + Math.Max(1, length), valueLength);
                return Location.Create(
                    attributeSyntax.SyntaxTree,
                    TextSpan.FromBounds(starts[first], starts[last]));
            }
        }

        return argSyntax.GetLocation();
    }

    /// <summary>
    /// For each value character, the absolute source position where it starts, followed by the
    /// position of the closing delimiter; or null when the token is not a literal this maps.
    /// </summary>
    private static int[]? TryMapValueToSource(SyntaxToken token)
    {
        var text = token.Text;
        var value = token.ValueText;
        var starts = new int[value.Length + 1];
        var count = 0;
        int i, end;

        if (token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken))
        {
            var quotes = 0;
            while (quotes < text.Length && text[quotes] == Quote) quotes++;
            i = quotes;
            end = text.Length - quotes;
            for (; i < end && count < value.Length; i++) starts[count++] = i;
        }
        else if (token.IsKind(SyntaxKind.StringLiteralToken) && text.StartsWith("@\"", StringComparison.Ordinal))
        {
            i = 2;
            end = text.Length - 1;
            while (i < end && count < value.Length)
            {
                starts[count++] = i;
                i += text[i] == Quote && i + 1 < end && text[i + 1] == Quote ? 2 : 1;
            }
        }
        else if (token.IsKind(SyntaxKind.StringLiteralToken) && text.Length >= 2 && text[0] == Quote)
        {
            i = 1;
            end = text.Length - 1;
            while (i < end && count < value.Length)
            {
                int width, produces;
                if (text[i] == Backslash)
                {
                    width = EscapeWidth(text, i, end, out produces);
                }
                else
                {
                    width = 1;
                    produces = 1;
                }

                // A \U escape above the BMP produces a surrogate pair; both halves start where
                // the escape does.
                for (var k = 0; k < produces && count < value.Length; k++) starts[count++] = i;
                i += width;
            }
        }
        else
        {
            return null;
        }

        // The walk must account for exactly the value the parser saw, or the map is not trusted.
        if (count != value.Length || i != end) return null;

        starts[count] = i;
        for (var k = 0; k <= count; k++) starts[k] += token.SpanStart;
        return starts;
    }

    /// <summary>
    /// The number of source characters in the escape that starts at <paramref name="at"/>, and
    /// how many UTF-16 value characters it produces.
    /// </summary>
    private static int EscapeWidth(string text, int at, int end, out int produces)
    {
        produces = 1;
        if (at + 1 >= end) return 1;

        switch (text[at + 1])
        {
            case 'u':
                return 6;

            case 'U':
            {
                if (at + 10 <= end &&
                    int.TryParse(text.Substring(at + 2, 8), System.Globalization.NumberStyles.HexNumber, null, out var codePoint) &&
                    codePoint > 0xFFFF)
                {
                    produces = 2;
                }

                return 10;
            }

            case 'x':
            {
                // One to four hex digits, greedily.
                var digits = 0;
                while (digits < 4 && at + 2 + digits < end && Uri.IsHexDigit(text[at + 2 + digits])) digits++;
                return 2 + digits;
            }

            default:
                return 2;
        }
    }
}
