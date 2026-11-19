// works out the type of every part of a formula without evaluating it, and lists every problem found.
// a part whose type cannot be worked out gives null and is reported once: the parts above it skip their
// own checks on it, so one mistake does not come back as a problem at every level (engineSpec.md §2)
public static class FormulaTypeChecker
{
    static readonly Dictionary<string, FormulaType> DeclaredTypes = new()
    {
        ["float"] = new NumberType(),
        ["int"] = new NumberType(),
        ["bool"] = new BooleanType(),
        ["ref(province)"] = new ProvinceType(),
    };

    static readonly Dictionary<TokenKind, string> OperatorSymbols = new()
    {
        [TokenKind.Plus] = "+",
        [TokenKind.Minus] = "-",
        [TokenKind.Multiply] = "*",
        [TokenKind.Divide] = "/",
        [TokenKind.FloorDivide] = "//",
        [TokenKind.Remainder] = "%",
        [TokenKind.Power] = "**",
        [TokenKind.And] = "and",
        [TokenKind.Or] = "or",
    };

    static readonly Dictionary<ComparisonOperator, string> ComparisonSymbols = new()
    {
        [ComparisonOperator.Less] = "<",
        [ComparisonOperator.Greater] = ">",
        [ComparisonOperator.LessOrEqual] = "<=",
        [ComparisonOperator.GreaterOrEqual] = ">=",
        [ComparisonOperator.Equal] = "==",
        [ComparisonOperator.NotEqual] = "!=",
        [ComparisonOperator.In] = "in",
        [ComparisonOperator.NotIn] = "not in",
    };

    // reads only declared types, never figures. empty when the formula is sound
    public static List<string> CheckFormula(Value value, GameState gameState)
    {
        List<string> problems = [];
        FormulaType? declared = ReadDeclaredType(value.Type);
        if (declared == null) problems.Add($"{value.Path}: type \"{value.Type}\" is not supported yet");

        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula);
        if (tree == null)
        {
            problems.Add($"{value.Path}: \"{value.Formula}\" cannot be read");
            return problems;
        }

        FormulaType? found = FindNodeType(tree, gameState, value, problems);
        bool bothKnown = declared != null && found != null;
        if (bothKnown && !IsStorableAs(found!, declared!))
        {
            AddProblem(problems, value, tree, $"it gives {Describe(found)}, but the value is declared \"{value.Type}\"");
        }
        return problems;
    }

    // the calculated_value written in the document is not a formula, so CheckFormula never sees it.
    // null when it fits the declared type, or when that type is not supported (CheckFormula reports that)
    public static string? FindStoredResultProblem(Value value, GameState gameState)
    {
        FormulaType? declared = ReadDeclaredType(value.Type);
        if (declared == null) return null;
        bool fits = FitsDeclaredType(value.CalculatedValue, declared, gameState);
        if (fits) return null;
        return $"{value.Path}: calculated_value {value.CalculatedValue} does not fit type \"{value.Type}\"";
    }

    // a bool is stored as 1 or 0 (ResultJsonConverter)
    static bool FitsDeclaredType(Result stored, FormulaType declared, GameState gameState)
    {
        if (declared is ProvinceType) return stored is TextResult text && gameState.Provinces.ContainsKey(text.Text);
        return stored is NumberResult;
    }

    // null when the declared type is not supported yet
    public static FormulaType? ReadDeclaredType(string declaredType)
    {
        return DeclaredTypes.GetValueOrDefault(declaredType);
    }

    static FormulaType? FindNodeType(SyntaxNode node, GameState gameState, Value value, List<string> problems)
    {
        if (node is NumberNode) return new NumberType();
        if (node is BooleanNode) return new BooleanType();
        if (node is NameNode or MemberNode) return FindNameType(node, gameState, value, problems);
        if (node is UnaryNode unary) return FindUnaryType(unary, gameState, value, problems);
        if (node is BinaryNode binary) return FindBinaryType(binary, gameState, value, problems);
        if (node is ComparisonNode comparison) return FindComparisonType(comparison, gameState, value, problems);
        if (node is ConditionalNode conditional) return FindConditionalType(conditional, gameState, value, problems);
        return AddProblem(problems, value, node, "this is not supported yet");
    }

    // a name's type is the declared Type of the value it points at, or a province when it stops at one (provinces.be_wlx)
    static FormulaType? FindNameType(SyntaxNode node, GameState gameState, Value value, List<string> problems)
    {
        string? path = FormulaNames.FindPath(node, value);
        if (path == null) return AddProblem(problems, value, node, "only names joined by dots are supported yet");
        string? provinceId = gameState.FindProvinceId(path);
        if (provinceId != null) return new ProvinceType();
        Value? named = gameState.FindValue(path);
        if (named == null) return AddProblem(problems, value, node, $"names nothing (looked for {path})");
        FormulaType? namedType = ReadDeclaredType(named.Type);
        if (namedType == null) return AddProblem(problems, value, node, $"{path} is declared \"{named.Type}\", which is not supported yet");
        return namedType;
    }

    static FormulaType? FindUnaryType(UnaryNode unary, GameState gameState, Value value, List<string> problems)
    {
        FormulaType? operand = FindNodeType(unary.Operand, gameState, value, problems);
        bool isNot = unary.Operator == TokenKind.Not;
        if (isNot)
        {
            CheckBoolean(operand, "the operand of not", unary.Operand, value, problems);
            return new BooleanType();
        }
        CheckNumeric(operand, "the operand of -", unary.Operand, value, problems);
        return new NumberType();
    }

    static FormulaType? FindBinaryType(BinaryNode binary, GameState gameState, Value value, List<string> problems)
    {
        FormulaType? left = FindNodeType(binary.Left, gameState, value, problems);
        FormulaType? right = FindNodeType(binary.Right, gameState, value, problems);
        string symbol = OperatorSymbols[binary.Operator];
        bool isLogical = binary.Operator is TokenKind.And or TokenKind.Or;
        if (isLogical)
        {
            CheckBoolean(left, $"the left side of {symbol}", binary.Left, value, problems);
            CheckBoolean(right, $"the right side of {symbol}", binary.Right, value, problems);
            return new BooleanType();
        }
        CheckNumeric(left, $"the left side of {symbol}", binary.Left, value, problems);
        CheckNumeric(right, $"the right side of {symbol}", binary.Right, value, problems);
        return new NumberType();
    }

    // each operator compares the two operands on either side of it. ordering needs numbers;
    // equality needs two things of the same type, a bool counting as a number; in waits for lists
    static FormulaType? FindComparisonType(ComparisonNode comparison, GameState gameState, Value value, List<string> problems)
    {
        List<FormulaType?> operandTypes = [];
        foreach (SyntaxNode operand in comparison.Operands)
        {
            operandTypes.Add(FindNodeType(operand, gameState, value, problems));
        }

        for (int index = 0; index < comparison.Operators.Count; index++)
        {
            ComparisonOperator comparisonOperator = comparison.Operators[index];
            string symbol = ComparisonSymbols[comparisonOperator];
            SyntaxNode leftOperand = comparison.Operands[index];
            SyntaxNode rightOperand = comparison.Operands[index + 1];
            FormulaType? left = operandTypes[index];
            FormulaType? right = operandTypes[index + 1];

            bool isMembership = comparisonOperator is ComparisonOperator.In or ComparisonOperator.NotIn;
            bool isEquality = comparisonOperator is ComparisonOperator.Equal or ComparisonOperator.NotEqual;
            if (isMembership)
            {
                AddProblem(problems, value, rightOperand, $"{symbol} needs a list, which is not supported yet");
            }
            else if (isEquality)
            {
                bool bothKnown = left != null && right != null;
                if (bothKnown && !IsComparable(left!, right!))
                {
                    AddProblem(problems, value, rightOperand, $"{symbol} compares {Describe(left)} with {Describe(right)}");
                }
            }
            else
            {
                CheckNumeric(left, $"the left side of {symbol}", leftOperand, value, problems);
                CheckNumeric(right, $"the right side of {symbol}", rightOperand, value, problems);
            }
        }
        return new BooleanType();
    }

    // both branches must have the same type, which is then the conditional's own
    static FormulaType? FindConditionalType(ConditionalNode conditional, GameState gameState, Value value, List<string> problems)
    {
        FormulaType? condition = FindNodeType(conditional.Condition, gameState, value, problems);
        FormulaType? whenTrue = FindNodeType(conditional.WhenTrue, gameState, value, problems);
        FormulaType? whenFalse = FindNodeType(conditional.WhenFalse, gameState, value, problems);
        CheckBoolean(condition, "the condition after if", conditional.Condition, value, problems);

        bool bothKnown = whenTrue != null && whenFalse != null;
        if (!bothKnown) return null;
        bool isSameType = whenTrue == whenFalse;
        if (!isSameType) return AddProblem(problems, value, conditional, $"both branches must have the same type, found {Describe(whenTrue)} and {Describe(whenFalse)}");
        return whenTrue;
    }

    // an unknown type was already reported where it was found, so it is not reported again
    static void CheckBoolean(FormulaType? found, string role, SyntaxNode node, Value value, List<string> problems)
    {
        bool isWrongType = found != null && found is not BooleanType;
        if (isWrongType) AddProblem(problems, value, node, $"{role} must be a bool, found {Describe(found)}");
    }

    // an unknown type was already reported where it was found, so it is not reported again
    static void CheckNumeric(FormulaType? found, string role, SyntaxNode node, Value value, List<string> problems)
    {
        bool isWrongType = found != null && !IsNumeric(found);
        if (isWrongType) AddProblem(problems, value, node, $"{role} must be a number, found {Describe(found)}");
    }

    // a bool counts as a number (§2), so it may be stored in a number value; a number is never a bool
    static bool IsStorableAs(FormulaType found, FormulaType declared)
    {
        bool isBoolStoredAsNumber = found is BooleanType && declared is NumberType;
        return found == declared || isBoolStoredAsNumber;
    }

    static bool IsComparable(FormulaType left, FormulaType right)
    {
        bool bothNumeric = IsNumeric(left) && IsNumeric(right);
        return left == right || bothNumeric;
    }

    static bool IsNumeric(FormulaType type) => type is NumberType or BooleanType;

    static string Describe(FormulaType? type)
    {
        if (type is NumberType) return "a number";
        if (type is BooleanType) return "a bool";
        if (type is ProvinceType) return "a province";
        return "something unknown";
    }

    // always returns null, so a failing step can return this directly
    static FormulaType? AddProblem(List<string> problems, Value value, SyntaxNode node, string reason)
    {
        problems.Add($"{value.Path}: \"{value.Formula}\" at {node.Position}: {reason}");
        return null;
    }
}
