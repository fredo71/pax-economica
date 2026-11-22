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

    // the keywords only a function's statements use (engineSpec.md §2, Functions)
    Def,
    Return,
    Elif,
    Break,
    Continue,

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
    NamedArgumentEquals,    // the = in max(xs, key=lambda p: p.gdp), and in an assignment inside a function
    Arrow,                  // the -> before a function's result type

    End,
}
