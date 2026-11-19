// works out a value's result from its formula, reading only the previous game state.
// a formula that cannot be read, or that uses something not supported yet, logs and gives FindResultOnFailure's result.
// the type check has already passed when the game was created, so a result of the wrong kind is a bug in it, and throws
public static class FormulaEvaluator
{
    const double DefaultFigure = 0;
    const double NearZero = 1e-9;                 // DIV_EPSILON (§2, §15): left to the scenario's scale
    const double LargestFigure = 1e12;            // MAX_VALUE (§2, §15)

    // value is the one being calculated: its path is where names start from
    public static Result Evaluate(GameState previousGameState, Value value)
    {
        SyntaxNode? tree = BuildTree(value);
        if (tree == null) return FindResultOnFailure(value);
        Result? result = EvaluateNode(tree, previousGameState, value);
        if (result == null) return FindResultOnFailure(value);
        return result;
    }

    // the token reader and the tree builder print what went wrong; this adds which value it was
    static SyntaxNode? BuildTree(Value value)
    {
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula);
        if (tree == null) Console.WriteLine($"{value.Path}: \"{value.Formula}\" cannot be read");
        return tree;
    }

    // a number falls to 0 and a bool to False. a province has no default that could be stored, so it keeps last
    // turn's result: value is still the copy of last turn's value (TickRunner fills a copy of the previous state)
    static Result FindResultOnFailure(Value value)
    {
        FormulaType? declared = FormulaTypeChecker.ReadDeclaredType(value.Type);
        if (declared is ProvinceType) return value.CalculatedValue;
        if (declared is BooleanType) return new BooleanResult(false);
        return new NumberResult(DefaultFigure);
    }

    static Result? EvaluateNode(SyntaxNode node, GameState previousGameState, Value value)
    {
        if (node is NumberNode number) return new NumberResult(Saturate(number.Figure));
        if (node is BooleanNode boolean) return new BooleanResult(boolean.IsTrue);
        if (node is NameNode or MemberNode) return FindResult(node, previousGameState, value);
        if (node is UnaryNode unary) return EvaluateUnary(unary, previousGameState, value);
        if (node is BinaryNode binary) return EvaluateBinary(binary, previousGameState, value);
        if (node is ComparisonNode comparison) return EvaluateComparison(comparison, previousGameState, value);
        if (node is ConditionalNode conditional) return EvaluateConditional(conditional, previousGameState, value);
        return ReportProblem(node, value, "this is not supported yet");
    }

    // a name, or names joined by dots: growth, prev.base, world.technology.tech, or a province: provinces.be_wlx
    static Result? FindResult(SyntaxNode node, GameState previousGameState, Value value)
    {
        string? path = FormulaNames.FindPath(node, value);
        if (path == null) return ReportProblem(node, value, "only names joined by dots are supported yet");
        string? provinceId = previousGameState.FindProvinceId(path);
        if (provinceId != null) return new ProvinceResult(provinceId);
        Value? found = previousGameState.FindValue(path);
        if (found == null) return ReportProblem(node, value, $"names nothing (looked for {path})");
        return found.CalculatedValue;
    }

    static Result? EvaluateUnary(UnaryNode unary, GameState previousGameState, Value value)
    {
        Result? operand = EvaluateNode(unary.Operand, previousGameState, value);
        if (operand == null) return null;
        bool isNot = unary.Operator == TokenKind.Not;
        if (isNot) return new BooleanResult(!ReadAsBoolean(operand));
        return new NumberResult(-ReadAsNumber(operand));
    }

    static Result? EvaluateBinary(BinaryNode binary, GameState previousGameState, Value value)
    {
        bool isLogical = binary.Operator is TokenKind.And or TokenKind.Or;
        if (isLogical) return EvaluateLogical(binary, previousGameState, value);
        return EvaluateArithmetic(binary, previousGameState, value);
    }

    // the right side is only evaluated when the left side does not already decide, as in Python
    static Result? EvaluateLogical(BinaryNode binary, GameState previousGameState, Value value)
    {
        Result? left = EvaluateNode(binary.Left, previousGameState, value);
        if (left == null) return null;
        bool leftIsTrue = ReadAsBoolean(left);
        bool isAnd = binary.Operator == TokenKind.And;
        bool leftDecides = isAnd ? !leftIsTrue : leftIsTrue;
        if (leftDecides) return new BooleanResult(leftIsTrue);

        Result? right = EvaluateNode(binary.Right, previousGameState, value);
        if (right == null) return null;
        return new BooleanResult(ReadAsBoolean(right));
    }

    // stops at the first side that fails, so a problem is printed once
    static Result? EvaluateArithmetic(BinaryNode binary, GameState previousGameState, Value value)
    {
        Result? left = EvaluateNode(binary.Left, previousGameState, value);
        if (left == null) return null;
        Result? right = EvaluateNode(binary.Right, previousGameState, value);
        if (right == null) return null;
        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);

        if (binary.Operator == TokenKind.Plus) return new NumberResult(Saturate(leftFigure + rightFigure));
        if (binary.Operator == TokenKind.Minus) return new NumberResult(Saturate(leftFigure - rightFigure));
        if (binary.Operator == TokenKind.Multiply) return new NumberResult(Saturate(leftFigure * rightFigure));
        if (binary.Operator == TokenKind.Divide) return new NumberResult(Divide(leftFigure, rightFigure));
        return ReportProblem(binary, value, "this is not supported yet");
    }

    // a chain stops at the first pair that is false, as in Python: the operands after it are never evaluated
    static Result? EvaluateComparison(ComparisonNode comparison, GameState previousGameState, Value value)
    {
        Result? left = EvaluateNode(comparison.Operands[0], previousGameState, value);
        if (left == null) return null;
        for (int index = 0; index < comparison.Operators.Count; index++)
        {
            Result? right = EvaluateNode(comparison.Operands[index + 1], previousGameState, value);
            if (right == null) return null;
            ComparisonOperator comparisonOperator = comparison.Operators[index];
            bool pairIsTrue = IsComparisonTrue(comparisonOperator, left, right);
            if (!pairIsTrue) return new BooleanResult(false);
            left = right;
        }
        return new BooleanResult(true);
    }

    // the type check only lets two results of the same type meet in == and !=, and records compare by content
    static bool IsComparisonTrue(ComparisonOperator comparisonOperator, Result left, Result right)
    {
        if (comparisonOperator == ComparisonOperator.Equal) return left == right;
        if (comparisonOperator == ComparisonOperator.NotEqual) return left != right;

        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);
        if (comparisonOperator == ComparisonOperator.Less) return leftFigure < rightFigure;
        if (comparisonOperator == ComparisonOperator.Greater) return leftFigure > rightFigure;
        if (comparisonOperator == ComparisonOperator.LessOrEqual) return leftFigure <= rightFigure;
        if (comparisonOperator == ComparisonOperator.GreaterOrEqual) return leftFigure >= rightFigure;
        throw new InvalidOperationException($"{comparisonOperator} reached evaluation: the type check refuses it until lists exist");
    }

    // only the chosen branch is evaluated
    static Result? EvaluateConditional(ConditionalNode conditional, GameState previousGameState, Value value)
    {
        Result? condition = EvaluateNode(conditional.Condition, previousGameState, value);
        if (condition == null) return null;
        bool conditionIsTrue = ReadAsBoolean(condition);
        SyntaxNode chosen = conditionIsTrue ? conditional.WhenTrue : conditional.WhenFalse;
        return EvaluateNode(chosen, previousGameState, value);
    }

    // a bool is never a number (§2)
    static double ReadAsNumber(Result result)
    {
        if (result is NumberResult number) return number.Figure;
        throw new InvalidOperationException($"expected a number, got {result}: the type check let this through");
    }

    // a number is never a bool (§2)
    static bool ReadAsBoolean(Result result)
    {
        if (result is BooleanResult boolean) return boolean.IsTrue;
        throw new InvalidOperationException($"expected a bool, got {result}: the type check let this through");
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
    static Result? ReportProblem(SyntaxNode node, Value value, string reason)
    {
        Console.WriteLine($"{value.Path}: cannot evaluate \"{value.Formula}\" at {node.Position}: {reason}");
        return null;
    }
}
