namespace Fmverify.Annotations.Analyzers.Parsing;

public enum TokenKind
{
    Identifier,
    Number,
    Real,
    True,
    False,
    Null,
    String,
    Old,
    LParen,
    RParen,
    Bang,
    AndAnd,
    OrOr,
    Lt,
    Le,
    Gt,
    Ge,
    EqEq,
    BangEq,
    Plus,
    Minus,
    Dot,
    Comma,
    All,
    Any,
    In,
    Forall,
    Exists,
    Imply,
    Colon,
    DoubleColon,
    LBracket,
    RBracket,
    End,
}

public readonly struct PredicateToken
{
    public PredicateToken(TokenKind kind, string text, int position)
    {
        Kind = kind;
        Text = text;
        Position = position;
        RealValue = 0;
        IsSingle = false;
    }

    /// <summary>A decimal literal (#1): its value, read once by the tokenizer, and whether it is a <c>float</c>.</summary>
    public PredicateToken(TokenKind kind, string text, int position, double realValue, bool isSingle)
    {
        Kind = kind;
        Text = text;
        Position = position;
        RealValue = realValue;
        IsSingle = isSingle;
    }

    public TokenKind Kind { get; }
    public string Text { get; }
    public int Position { get; }

    /// <summary>The value of a <see cref="TokenKind.Real"/> token; a <c>float</c> widened to <c>double</c>.</summary>
    public double RealValue { get; }

    /// <summary>Whether a <see cref="TokenKind.Real"/> token is a <c>float</c> literal.</summary>
    public bool IsSingle { get; }
}
