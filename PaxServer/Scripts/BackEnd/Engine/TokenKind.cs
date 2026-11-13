public enum TokenKind
{
    Name,
    Number,
    Text,
    NearestHolder,          // @Province, @Actor, ...

    And,
    Or,
    Not,
    In,
    If,
    Else,
    For,
    Lambda,
    True,
    False,
    None,

    Plus,
    Minus,
    Multiply,
    Divide,
    FloorDivide,
    Remainder,
    Power,

    Less,
    Greater,
    LessOrEqual,
    GreaterOrEqual,
    Equal,
    NotEqual,

    OpenBracket,
    CloseBracket,
    OpenSquareBracket,
    CloseSquareBracket,
    Comma,
    Dot,
    Colon,
    NamedArgumentEquals,    // the = in max(xs, key=lambda p: p.gdp)

    End,
}
