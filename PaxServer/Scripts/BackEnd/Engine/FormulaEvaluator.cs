// works out a value's figure from its formula, reading only the previous game state.
// a formula that cannot be read, or that uses something not supported yet, gives the default figure and logs.
// the type check has already passed when the game was created, so a reading of the wrong kind is a bug in it, and throws
public static class FormulaEvaluator
{
    const double DefaultFigure = 0;
    const double NearZero = 1e-9;                 // DIV_EPSILON (§2, §15): left to the scenario's scale
    const double LargestFigure = 1e12;            // MAX_VALUE (§2, §15)
    const double TrueFigure = 1;                  // §2: a bool counts as a number
    const double FalseFigure = 0;

    // value is the one being calculated: its path is where names start from.
    // CalculatedValue is still a double, so a bool is stored as 1 or 0
    public static double Evaluate(GameState prevGameState, Value value)
    {
        SyntaxNode? tree = BuildTree(value);
        if (tree == null) return DefaultFigure;
        Reading? reading = EvaluateNode(tree, prevGameState, value);
        if (reading == null) return DefaultFigure;
        return ReadAsNumber(reading);
    }

    // the token reader and the tree builder print what went wrong; this adds which value it was
    static SyntaxNode? BuildTree(Value value)
    {
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula);
        if (tree == null) Console.WriteLine($"{value.Path}: \"{value.Formula}\" cannot be read, so it gives {DefaultFigure}");
        return tree;
    }

    static Reading? EvaluateNode(SyntaxNode node, GameState prevGameState, Value value)
    {
        if (node is NumberNode number) return new NumberReading(Saturate(number.Figure));
        if (node is BooleanNode boolean) return new BooleanReading(boolean.IsTrue);
        if (node is NameNode or MemberNode) return FindReading(node, prevGameState, value);
        if (node is UnaryNode unary) return EvaluateUnary(unary, prevGameState, value);
        if (node is BinaryNode binary) return EvaluateBinary(binary, prevGameState, value);
        if (node is ComparisonNode comparison) return EvaluateComparison(comparison, prevGameState, value);
        if (node is ConditionalNode conditional) return EvaluateConditional(conditional, prevGameState, value);
        return ReportProblem(node, value, "this is not supported yet");
    }

    // a name, or names joined by dots: growth, prev.base, world.technology.tech
    static Reading? FindReading(SyntaxNode node, GameState prevGameState, Value value)
    {
        string? path = FormulaNames.FindPath(node, value);
        if (path == null) return ReportProblem(node, value, "only names joined by dots are supported yet");
        Value? found = prevGameState.FindValue(path);
        if (found == null) return ReportProblem(node, value, $"names nothing (looked for {path})");

        FormulaType? foundType = FormulaTypeChecker.ReadDeclaredType(found.Type);
        bool isBoolean = foundType is BooleanType;
        if (isBoolean) return new BooleanReading(found.CalculatedValue != FalseFigure);
        return new NumberReading(found.CalculatedValue);
    }

    static Reading? EvaluateUnary(UnaryNode unary, GameState prevGameState, Value value)
    {
        Reading? operand = EvaluateNode(unary.Operand, prevGameState, value);
        if (operand == null) return null;
        bool isNot = unary.Operator == TokenKind.Not;
        if (isNot) return new BooleanReading(!ReadAsBoolean(operand));
        return new NumberReading(-ReadAsNumber(operand));
    }

    static Reading? EvaluateBinary(BinaryNode binary, GameState prevGameState, Value value)
    {
        bool isLogical = binary.Operator is TokenKind.And or TokenKind.Or;
        if (isLogical) return EvaluateLogical(binary, prevGameState, value);
        return EvaluateArithmetic(binary, prevGameState, value);
    }

    // the right side is only evaluated when the left side does not already decide, as in Python
    static Reading? EvaluateLogical(BinaryNode binary, GameState prevGameState, Value value)
    {
        Reading? left = EvaluateNode(binary.Left, prevGameState, value);
        if (left == null) return null;
        bool leftIsTrue = ReadAsBoolean(left);
        bool isAnd = binary.Operator == TokenKind.And;
        bool leftDecides = isAnd ? !leftIsTrue : leftIsTrue;
        if (leftDecides) return new BooleanReading(leftIsTrue);

        Reading? right = EvaluateNode(binary.Right, prevGameState, value);
        if (right == null) return null;
        return new BooleanReading(ReadAsBoolean(right));
    }

    // stops at the first side that fails, so a problem is printed once
    static Reading? EvaluateArithmetic(BinaryNode binary, GameState prevGameState, Value value)
    {
        Reading? left = EvaluateNode(binary.Left, prevGameState, value);
        if (left == null) return null;
        Reading? right = EvaluateNode(binary.Right, prevGameState, value);
        if (right == null) return null;
        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);

        if (binary.Operator == TokenKind.Plus) return new NumberReading(Saturate(leftFigure + rightFigure));
        if (binary.Operator == TokenKind.Minus) return new NumberReading(Saturate(leftFigure - rightFigure));
        if (binary.Operator == TokenKind.Multiply) return new NumberReading(Saturate(leftFigure * rightFigure));
        if (binary.Operator == TokenKind.Divide) return new NumberReading(Divide(leftFigure, rightFigure));
        return ReportProblem(binary, value, "this is not supported yet");
    }

    // a chain stops at the first pair that is false, as in Python: the operands after it are never evaluated
    static Reading? EvaluateComparison(ComparisonNode comparison, GameState prevGameState, Value value)
    {
        Reading? left = EvaluateNode(comparison.Operands[0], prevGameState, value);
        if (left == null) return null;
        for (int index = 0; index < comparison.Operators.Count; index++)
        {
            Reading? right = EvaluateNode(comparison.Operands[index + 1], prevGameState, value);
            if (right == null) return null;
            ComparisonOperator comparisonOperator = comparison.Operators[index];
            bool pairIsTrue = IsComparisonTrue(comparisonOperator, left, right);
            if (!pairIsTrue) return new BooleanReading(false);
            left = right;
        }
        return new BooleanReading(true);
    }

    // every reading is a number or a bool so far, and a bool compares as 1 or 0
    static bool IsComparisonTrue(ComparisonOperator comparisonOperator, Reading left, Reading right)
    {
        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);
        if (comparisonOperator == ComparisonOperator.Less) return leftFigure < rightFigure;
        if (comparisonOperator == ComparisonOperator.Greater) return leftFigure > rightFigure;
        if (comparisonOperator == ComparisonOperator.LessOrEqual) return leftFigure <= rightFigure;
        if (comparisonOperator == ComparisonOperator.GreaterOrEqual) return leftFigure >= rightFigure;
        if (comparisonOperator == ComparisonOperator.Equal) return leftFigure == rightFigure;
        if (comparisonOperator == ComparisonOperator.NotEqual) return leftFigure != rightFigure;
        throw new InvalidOperationException($"{comparisonOperator} reached evaluation: the type check refuses it until lists exist");
    }

    // only the chosen branch is evaluated
    static Reading? EvaluateConditional(ConditionalNode conditional, GameState prevGameState, Value value)
    {
        Reading? condition = EvaluateNode(conditional.Condition, prevGameState, value);
        if (condition == null) return null;
        bool conditionIsTrue = ReadAsBoolean(condition);
        SyntaxNode chosen = conditionIsTrue ? conditional.WhenTrue : conditional.WhenFalse;
        return EvaluateNode(chosen, prevGameState, value);
    }

    // §2: a bool counts as a number, 1 or 0
    static double ReadAsNumber(Reading reading)
    {
        if (reading is NumberReading number) return number.Figure;
        if (reading is BooleanReading boolean) return boolean.IsTrue ? TrueFigure : FalseFigure;
        throw new InvalidOperationException($"expected a number, got {reading}: the type check let this through");
    }

    // a number is never a bool (§2)
    static bool ReadAsBoolean(Reading reading)
    {
        if (reading is BooleanReading boolean) return boolean.IsTrue;
        throw new InvalidOperationException($"expected a bool, got {reading}: the type check let this through");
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
    static Reading? ReportProblem(SyntaxNode node, Value value, string reason)
    {
        Console.WriteLine($"{value.Path}: cannot evaluate \"{value.Formula}\" at {node.Position}: {reason}");
        return null;
    }
}
