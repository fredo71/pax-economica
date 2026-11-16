// works out a value's figure from its formula, reading only the previous game state.
// a formula that cannot be read, or that uses something not supported yet, gives the default figure and logs
public static class FormulaEvaluator
{
    const double DefaultFigure = 0;
    const double NearZero = 1e-9;                 // DIV_EPSILON (§2, §15): left to the scenario's scale
    const double LargestFigure = 1e12;            // MAX_VALUE (§2, §15)

    // value is the one being calculated: its path is where names start from
    public static double Evaluate(GameState prevGameState, Value value)
    {
        SyntaxNode? tree = BuildTree(value);
        if (tree == null) return DefaultFigure;
        double? figure = EvaluateNode(tree, prevGameState, value);
        return figure ?? DefaultFigure;
    }

    // the token reader and the tree builder print what went wrong; this adds which value it was
    static SyntaxNode? BuildTree(Value value)
    {
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula);
        if (tree == null) Console.WriteLine($"{value.Path}: \"{value.Formula}\" cannot be read, so it gives {DefaultFigure}");
        return tree;
    }

    static double? EvaluateNode(SyntaxNode node, GameState prevGameState, Value value) => node switch
    {
        NumberNode number => Saturate(number.Figure),
        NameNode or MemberNode => FindFigure(node, prevGameState, value),
        UnaryNode { Operator: TokenKind.Minus } negation => -EvaluateNode(negation.Operand, prevGameState, value),
        BinaryNode binary => EvaluateArithmetic(binary, prevGameState, value),
        _ => ReportProblem(node, value, "this is not supported yet"),
    };

    // a name, or names joined by dots: growth, prev.base, world.technology.tech
    static double? FindFigure(SyntaxNode node, GameState prevGameState, Value value)
    {
        string? path = FormulaNames.FindPath(node, value);
        if (path == null) return ReportProblem(node, value, "only names joined by dots are supported yet");
        Value? found = prevGameState.FindValue(path);
        if (found == null) return ReportProblem(node, value, $"names nothing (looked for {path})");
        return found.CalculatedValue;
    }

    // stops at the first side that fails, so a problem is printed once
    static double? EvaluateArithmetic(BinaryNode binary, GameState prevGameState, Value value)
    {
        double? left = EvaluateNode(binary.Left, prevGameState, value);
        if (left == null) return null;
        double? right = EvaluateNode(binary.Right, prevGameState, value);
        if (right == null) return null;

        return binary.Operator switch
        {
            TokenKind.Plus => Saturate(left.Value + right.Value),
            TokenKind.Minus => Saturate(left.Value - right.Value),
            TokenKind.Multiply => Saturate(left.Value * right.Value),
            TokenKind.Divide => Divide(left.Value, right.Value),
            _ => ReportProblem(binary, value, "this is not supported yet"),
        };
    }

    // §2: nothing over nothing is 0, anything else over nothing saturates, keeping its sign
    static double Divide(double dividend, double divisor)
    {
        bool divisorIsZero = Math.Abs(divisor) < NearZero;
        bool dividendIsZero = Math.Abs(dividend) < NearZero;
        if (divisorIsZero && dividendIsZero) return 0;
        if (divisorIsZero) return Math.Sign(dividend) * LargestFigure;
        return Saturate(dividend / divisor);
    }

    // capping every step keeps figures finite, which the CalculatedValue setter requires
    static double Saturate(double figure)
    {
        return Math.Clamp(figure, -LargestFigure, LargestFigure);
    }

    // always returns null, so a failing step can return this directly
    static double? ReportProblem(SyntaxNode node, Value value, string reason)
    {
        Console.WriteLine($"{value.Path}: cannot evaluate \"{value.Formula}\" at {node.Position}: {reason}");
        return null;
    }
}
