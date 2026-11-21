// one record per kind of node in a formula's tree. a node's fields are its children, so an
// addition cannot exist without both sides. Position is where its text starts, for error messages
public abstract record SyntaxNode(int Position);

// IsWhole: written without a decimal point, so it is an int (3), not a float (3.0)
public record NumberNode(double Figure, bool IsWhole, int Position) : SyntaxNode(Position);

public record TextNode(string Text, int Position) : SyntaxNode(Position);

public record BooleanNode(bool IsTrue, int Position) : SyntaxNode(Position);

public record NoneNode(int Position) : SyntaxNode(Position);

public record NameNode(string Name, int Position) : SyntaxNode(Position);

// @Province: up to the nearest containing holder of that kind
public record NearestHolderNode(string HolderKind, int Position) : SyntaxNode(Position);

// target.name: one step down, as in @Entity.location or prev.base
public record MemberNode(SyntaxNode Target, string MemberName, int Position) : SyntaxNode(Position);

// target[index]
public record IndexNode(SyntaxNode Target, SyntaxNode Index, int Position) : SyntaxNode(Position);

// -x and not x
public record UnaryNode(TokenKind Operator, SyntaxNode Operand, int Position) : SyntaxNode(Position);

// arithmetic, and, or
public record BinaryNode(TokenKind Operator, SyntaxNode Left, SyntaxNode Right, int Position) : SyntaxNode(Position);

// 0 < x < 10 holds operands [0, x, 10] and operators [Less, Less]: each operator sits between
// the two operands around it, and a middle operand is read once, as in Python
public record ComparisonNode(IReadOnlyList<SyntaxNode> Operands, IReadOnlyList<ComparisonOperator> Operators, int Position) : SyntaxNode(Position);

public enum ComparisonOperator
{
    Less,
    Greater,
    LessOrEqual,
    GreaterOrEqual,
    Equal,
    NotEqual,
    In,
    NotIn,
}

// whenTrue if condition else whenFalse
public record ConditionalNode(SyntaxNode WhenTrue, SyntaxNode Condition, SyntaxNode WhenFalse, int Position) : SyntaxNode(Position);

// Function is a node so that both sum(xs) and @Actor.get(cost) fit. NamedArguments holds key=...
public record CallNode(SyntaxNode Function, IReadOnlyList<SyntaxNode> Arguments, IReadOnlyDictionary<string, SyntaxNode> NamedArguments, int Position) : SyntaxNode(Position);

// [a, b, c]
public record ListNode(IReadOnlyList<SyntaxNode> Items, int Position) : SyntaxNode(Position);

// result for names in source if filter. several names when each element is a pair:
// for rival, is_at_war in at_war.items(). Filter is null when there is no if
public record ComprehensionNode(SyntaxNode Result, IReadOnlyList<string> VariableNames, SyntaxNode Source, SyntaxNode? Filter, int Position) : SyntaxNode(Position);

// lambda p: body, only ever as a key=
public record LambdaNode(string ParameterName, SyntaxNode Body, int Position) : SyntaxNode(Position);
