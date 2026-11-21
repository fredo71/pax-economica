// works out a value's result from its formula, reading only the previous game state.
// the type check passed every formula when the game was created, so nothing here can fail on good code:
// a formula that cannot be read or evaluated, or a result of the wrong kind, is a bug in the type check, and throws
public static class FormulaEvaluator
{
    const double NearZero = 1e-9;                 // DIV_EPSILON (§2, §15): left to the scenario's scale
    const double LargestFigure = 1e12;            // MAX_VALUE (§2, §15)
    const double DefaultFigure = 0;               // a number's default (§3)

    // value is the one being calculated: its path is where names start from
    public static Result Evaluate(GameState previousGameState, Value value)
    {
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula);
        if (tree == null) throw new InvalidOperationException($"{value.Path}: \"{value.Formula}\" cannot be read, yet it passed the type check");
        return EvaluateNode(tree, previousGameState, value);
    }

    static Result EvaluateNode(SyntaxNode node, GameState previousGameState, Value value)
    {
        if (node is NumberNode number) return new NumberResult(Saturate(number.Figure));
        if (node is BooleanNode boolean) return new BooleanResult(boolean.IsTrue);
        if (node is NameNode or MemberNode) return FindResult(node, previousGameState, value);
        if (node is UnaryNode unary) return EvaluateUnary(unary, previousGameState, value);
        if (node is BinaryNode binary) return EvaluateBinary(binary, previousGameState, value);
        if (node is ComparisonNode comparison) return EvaluateComparison(comparison, previousGameState, value);
        if (node is ConditionalNode conditional) return EvaluateConditional(conditional, previousGameState, value);
        if (node is CallNode call) return EvaluateCall(call, previousGameState, value);
        if (node is IndexNode index) return EvaluateIndex(index, previousGameState, value);
        throw DescribeTypeCheckBug(node, value, "this is not supported yet");
    }

    static Result EvaluateCall(CallNode call, GameState previousGameState, Value value)
    {
        if (FormulaNames.IsTypedListCall(call)) return EvaluateTypedList(call, previousGameState, value);
        bool isLength = call.Function is NameNode { Name: FormulaNames.LengthFunction };
        if (!isLength) throw DescribeTypeCheckBug(call, value, "only list[T](...) and len(...) can be called yet");
        Result argument = EvaluateNode(call.Arguments[0], previousGameState, value);
        return new NumberResult(ReadAsList(argument).Items.Count);
    }

    // list[T]() or list[T]([a, b]): the list carries T, so it knows its default even when empty
    static Result EvaluateTypedList(CallNode call, GameState previousGameState, Value value)
    {
        FormulaType? element = FormulaTypeChecker.ReadWrittenType(((IndexNode)call.Function).Index);
        if (element == null) throw DescribeTypeCheckBug(call, value, "the type in list[...] is not a type");

        List<Result> items = [];
        bool hasWrittenList = call.Arguments.Count == 1;
        if (hasWrittenList)
        {
            foreach (SyntaxNode item in ((ListNode)call.Arguments[0]).Items)
            {
                items.Add(EvaluateNode(item, previousGameState, value));
            }
        }
        return new ListResult(element, items);
    }

    // §2: an empty list gives its element type's default, and logs; past either end, the nearest item, and logs
    static Result EvaluateIndex(IndexNode index, GameState previousGameState, Value value)
    {
        ListResult list = ReadAsList(EvaluateNode(index.Target, previousGameState, value));
        double position = ReadAsNumber(EvaluateNode(index.Index, previousGameState, value));
        bool isEmpty = list.Items.Count == 0;
        if (isEmpty)
        {
            PrintNotice(index, value, "indexes an empty list, so it gives the default");
            return FindDefault(list.Element);
        }
        int itemIndex = FindItemIndex(position, list.Items.Count, index, value);
        return list.Items[itemIndex];
    }

    // truncated toward zero, counted from the end when negative (as in Python), then clamped. the clamp comes before
    // the cast to int, so a saturated figure (1e12) cannot overflow it
    static int FindItemIndex(double position, int itemCount, IndexNode index, Value value)
    {
        double truncated = Math.Truncate(position);
        double fromStart = truncated < 0 ? truncated + itemCount : truncated;
        double clamped = Math.Clamp(fromStart, 0, itemCount - 1);
        bool isOutOfRange = clamped != fromStart;
        if (isOutOfRange) PrintNotice(index, value, $"index {position} is past the end of a list of {itemCount}, so it reads item {clamped}");
        return (int)clamped;
    }

    // nowhere is an id naming no province (§3)
    static Result FindDefault(FormulaType type)
    {
        if (type is NumberType) return new NumberResult(DefaultFigure);
        if (type is BooleanType) return new BooleanResult(false);
        if (type is ProvinceType) return new ProvinceResult(GameState.NowhereId);
        if (type is ListType list) return new ListResult(list.Element, []);
        throw new InvalidOperationException($"{type} has no default yet");
    }

    // a name, or names joined by dots: growth, prev.base, world.technology.tech, or a province: provinces.be_wlx.
    // tried as a path first, then as a step through a ref, in the same order as the type check
    static Result FindResult(SyntaxNode node, GameState previousGameState, Value value)
    {
        string? path = FormulaNames.FindPath(node, value);
        if (path != null)
        {
            string? provinceId = previousGameState.FindProvinceId(path);
            if (provinceId != null) return new ProvinceResult(provinceId);
            Value? found = previousGameState.FindValue(path);
            if (found != null) return found.CalculatedValue;
        }

        RefStep? step = FormulaNames.FindRefStep(node);
        if (step == null) throw DescribeTypeCheckBug(node, value, $"names nothing (looked for {path})");
        return StepThroughRef(step, previousGameState, value);
    }

    // prev.base.institution_geography.neighbors: the province is only known now, and the value is read on it,
    // or on its template when it does not carry it (nowhere never does)
    static Result StepThroughRef(RefStep step, GameState previousGameState, Value value)
    {
        Result province = EvaluateNode(step.Province, previousGameState, value);
        string provinceId = ReadAsProvince(province);
        Value? reached = previousGameState.FindProvinceValue(provinceId, step.InstitutionName, step.ValueName);
        if (reached == null) throw DescribeTypeCheckBug(step.Province, value, $"{provinceId} has no {step.InstitutionName}.{step.ValueName}, nor its template");
        return reached.CalculatedValue;
    }

    static Result EvaluateUnary(UnaryNode unary, GameState previousGameState, Value value)
    {
        Result operand = EvaluateNode(unary.Operand, previousGameState, value);
        bool isNot = unary.Operator == TokenKind.Not;
        if (isNot) return new BooleanResult(!ReadAsBoolean(operand));
        return new NumberResult(-ReadAsNumber(operand));
    }

    static Result EvaluateBinary(BinaryNode binary, GameState previousGameState, Value value)
    {
        bool isLogical = binary.Operator is TokenKind.And or TokenKind.Or;
        if (isLogical) return EvaluateLogical(binary, previousGameState, value);
        return EvaluateArithmetic(binary, previousGameState, value);
    }

    // the right side is only evaluated when the left side does not already decide, as in Python
    static Result EvaluateLogical(BinaryNode binary, GameState previousGameState, Value value)
    {
        Result left = EvaluateNode(binary.Left, previousGameState, value);
        bool leftIsTrue = ReadAsBoolean(left);
        bool isAnd = binary.Operator == TokenKind.And;
        bool leftDecides = isAnd ? !leftIsTrue : leftIsTrue;
        if (leftDecides) return new BooleanResult(leftIsTrue);

        Result right = EvaluateNode(binary.Right, previousGameState, value);
        return new BooleanResult(ReadAsBoolean(right));
    }

    static Result EvaluateArithmetic(BinaryNode binary, GameState previousGameState, Value value)
    {
        Result left = EvaluateNode(binary.Left, previousGameState, value);
        Result right = EvaluateNode(binary.Right, previousGameState, value);
        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);

        if (binary.Operator == TokenKind.Plus) return new NumberResult(Saturate(leftFigure + rightFigure));
        if (binary.Operator == TokenKind.Minus) return new NumberResult(Saturate(leftFigure - rightFigure));
        if (binary.Operator == TokenKind.Multiply) return new NumberResult(Saturate(leftFigure * rightFigure));
        if (binary.Operator == TokenKind.Divide) return new NumberResult(Divide(leftFigure, rightFigure));
        throw DescribeTypeCheckBug(binary, value, "this is not supported yet");
    }

    // a chain stops at the first pair that is false, as in Python: the operands after it are never evaluated
    static Result EvaluateComparison(ComparisonNode comparison, GameState previousGameState, Value value)
    {
        Result left = EvaluateNode(comparison.Operands[0], previousGameState, value);
        for (int index = 0; index < comparison.Operators.Count; index++)
        {
            Result right = EvaluateNode(comparison.Operands[index + 1], previousGameState, value);
            ComparisonOperator comparisonOperator = comparison.Operators[index];
            bool pairIsTrue = IsComparisonTrue(comparisonOperator, left, right);
            if (!pairIsTrue) return new BooleanResult(false);
            left = right;
        }
        return new BooleanResult(true);
    }

    // the type check only lets two results of the same type meet in == and !=, and only a list of left's type in `in`;
    // records compare by content, and lists are kept out of both
    static bool IsComparisonTrue(ComparisonOperator comparisonOperator, Result left, Result right)
    {
        if (comparisonOperator == ComparisonOperator.Equal) return left == right;
        if (comparisonOperator == ComparisonOperator.NotEqual) return left != right;
        if (comparisonOperator == ComparisonOperator.In) return ReadAsList(right).Items.Contains(left);
        if (comparisonOperator == ComparisonOperator.NotIn) return !ReadAsList(right).Items.Contains(left);

        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);
        if (comparisonOperator == ComparisonOperator.Less) return leftFigure < rightFigure;
        if (comparisonOperator == ComparisonOperator.Greater) return leftFigure > rightFigure;
        if (comparisonOperator == ComparisonOperator.LessOrEqual) return leftFigure <= rightFigure;
        if (comparisonOperator == ComparisonOperator.GreaterOrEqual) return leftFigure >= rightFigure;
        throw new InvalidOperationException($"{comparisonOperator} is a comparison with no evaluation yet");
    }

    // only the chosen branch is evaluated
    static Result EvaluateConditional(ConditionalNode conditional, GameState previousGameState, Value value)
    {
        Result condition = EvaluateNode(conditional.Condition, previousGameState, value);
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

    static string ReadAsProvince(Result result)
    {
        if (result is ProvinceResult province) return province.ProvinceId;
        throw new InvalidOperationException($"expected a province, got {result}: the type check let this through");
    }

    static ListResult ReadAsList(Result result)
    {
        if (result is ListResult list) return list;
        throw new InvalidOperationException($"expected a list, got {result}: the type check let this through");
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

    // what the evaluator answered instead of failing (§2: where Python would raise, this language answers and logs)
    static void PrintNotice(SyntaxNode node, Value value, string notice)
    {
        Console.WriteLine($"{value.Path}: \"{value.Formula}\" at {node.Position}: {notice}");
    }

    // returned rather than thrown here, so the caller's `throw` shows the compiler that the path ends
    static InvalidOperationException DescribeTypeCheckBug(SyntaxNode node, Value value, string reason)
    {
        return new InvalidOperationException($"{value.Path}: cannot evaluate \"{value.Formula}\" at {node.Position}: {reason}, yet it passed the type check");
    }
}
