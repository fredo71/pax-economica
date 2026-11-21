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

        TypeScope scope = new(gameState, value, new Dictionary<string, FormulaType>());
        FormulaType? found = FindNodeType(tree, scope, problems);
        bool bothKnown = declared != null && found != null;
        if (bothKnown && found != declared)
        {
            AddProblem(problems, scope.Value, tree, $"it gives {Describe(found)}, but the value is declared \"{value.Type}\"");
        }
        return problems;
    }

    const string ListPrefix = "list[";
    const string ListSuffix = "]";

    // "list[ref(province)]", spelt as in Python and as formulas write it, reads what is inside the brackets the same way. null when the declared type is not supported yet
    public static FormulaType? ReadDeclaredType(string declaredType)
    {
        bool isList = declaredType.StartsWith(ListPrefix) && declaredType.EndsWith(ListSuffix);
        if (!isList) return DeclaredTypes.GetValueOrDefault(declaredType);

        string elementType = declaredType[ListPrefix.Length..^ListSuffix.Length];
        FormulaType? element = ReadDeclaredType(elementType);
        if (element == null) return null;
        return new ListType(element);
    }

    // the T in list[T](...), read from the tree: it is spelt back as text, then read like a declared Type,
    // so a type has one spelling in the document and in formulas. null when it is not a type
    public static FormulaType? ReadWrittenType(SyntaxNode typePart)
    {
        string? spelling = SpellType(typePart);
        if (spelling == null) return null;
        return ReadDeclaredType(spelling);
    }

    // float, ref(province), list[ref(province)]. null for anything that cannot be part of a type
    static string? SpellType(SyntaxNode typePart)
    {
        if (typePart is NameNode name) return name.Name;
        if (typePart is CallNode { Function: NameNode function, Arguments.Count: 1, NamedArguments.Count: 0 } call)
        {
            string? argument = SpellType(call.Arguments[0]);
            return argument == null ? null : $"{function.Name}({argument})";
        }
        if (typePart is IndexNode { Target: NameNode container } index)
        {
            string? inside = SpellType(index.Index);
            return inside == null ? null : $"{container.Name}[{inside}]";
        }
        return null;
    }

    static FormulaType? FindNodeType(SyntaxNode node, TypeScope scope, List<string> problems)
    {
        if (node is NumberNode) return new NumberType();
        if (node is BooleanNode) return new BooleanType();
        if (node is NameNode or MemberNode) return FindNameType(node, scope, problems);
        if (node is UnaryNode unary) return FindUnaryType(unary, scope, problems);
        if (node is BinaryNode binary) return FindBinaryType(binary, scope, problems);
        if (node is ComparisonNode comparison) return FindComparisonType(comparison, scope, problems);
        if (node is ConditionalNode conditional) return FindConditionalType(conditional, scope, problems);
        if (node is CallNode call) return FindCallType(call, scope, problems);
        if (node is IndexNode index) return FindIndexType(index, scope, problems);
        if (node is ListNode) return AddProblem(problems, scope.Value, node, "a list is written with its type: list[float]([1, 2]), or list[float]() when empty");
        return AddProblem(problems, scope.Value, node, "this is not supported yet");
    }

    static FormulaType? FindCallType(CallNode call, TypeScope scope, List<string> problems)
    {
        bool hasNamedArguments = call.NamedArguments.Count > 0;
        if (hasNamedArguments) return AddProblem(problems, scope.Value, call, "named arguments are not supported yet");
        if (FormulaNames.IsTypedListCall(call)) return FindTypedListType(call, scope, problems);
        bool isLength = call.Function is NameNode { Name: FormulaNames.LengthFunction };
        if (isLength) return FindLengthType(call, scope, problems);
        return AddProblem(problems, scope.Value, call, "only list[T](...) and len(...) can be called yet");
    }

    // list[T]() or list[T]([a, b]): every item must be exactly T
    static FormulaType? FindTypedListType(CallNode call, TypeScope scope, List<string> problems)
    {
        SyntaxNode typePart = ((IndexNode)call.Function).Index;
        FormulaType? element = ReadWrittenType(typePart);
        if (element == null) return AddProblem(problems, scope.Value, typePart, "this is not a type that is supported yet");
        bool isEmpty = call.Arguments.Count == 0;
        if (isEmpty) return new ListType(element);

        bool isOneWrittenList = call.Arguments.Count == 1 && call.Arguments[0] is ListNode;
        if (!isOneWrittenList) return AddProblem(problems, scope.Value, call, "list[T](...) takes nothing, or one list written [a, b]");
        foreach (SyntaxNode item in ((ListNode)call.Arguments[0]).Items)
        {
            FormulaType? itemType = FindNodeType(item, scope, problems);
            bool isWrongType = itemType != null && itemType != element;
            if (isWrongType) AddProblem(problems, scope.Value, item, $"an item of this list must be {Describe(element)}, found {Describe(itemType)}");
        }
        return new ListType(element);
    }

    static FormulaType? FindLengthType(CallNode call, TypeScope scope, List<string> problems)
    {
        bool hasOneArgument = call.Arguments.Count == 1;
        if (!hasOneArgument) return AddProblem(problems, scope.Value, call, "len takes one list");
        FormulaType? argument = FindNodeType(call.Arguments[0], scope, problems);
        bool isWrongType = argument != null && argument is not ListType;
        if (isWrongType) AddProblem(problems, scope.Value, call.Arguments[0], $"len needs a list, found {Describe(argument)}");
        return new NumberType();
    }

    // xs[i] gives what the list holds
    static FormulaType? FindIndexType(IndexNode index, TypeScope scope, List<string> problems)
    {
        FormulaType? target = FindNodeType(index.Target, scope, problems);
        FormulaType? position = FindNodeType(index.Index, scope, problems);
        CheckNumeric(position, "an index", index.Index, scope, problems);
        if (target == null) return null;
        if (target is not ListType list) return AddProblem(problems, scope.Value, index.Target, $"only a list can be indexed, found {Describe(target)}");
        return list.Element;
    }

    // a name's type is the declared Type of the value it points at, or a province when it stops at one (provinces.be_wlx).
    // a chain that is not a path may still step through a ref (FindRefStepType)
    static FormulaType? FindNameType(SyntaxNode node, TypeScope scope, List<string> problems)
    {
        string? path = FormulaNames.FindPath(node, scope.Value);
        if (path != null)
        {
            string? provinceId = scope.GameState.FindProvinceId(path);
            if (provinceId != null) return new ProvinceType();
            Value? named = scope.GameState.FindValue(path);
            if (named != null) return ReadNamedType(named, path, node, scope, problems);
        }

        RefStep? step = FormulaNames.FindRefStep(node);
        if (step != null) return FindRefStepType(step, path, node, scope, problems);
        if (path == null) return AddProblem(problems, scope.Value, node, "only names joined by dots can be read, or a province followed by an institution and a value: p.institution_x.value");
        return AddProblem(problems, scope.Value, node, $"names nothing (looked for {path})");
    }

    static FormulaType? ReadNamedType(Value named, string path, SyntaxNode node, TypeScope scope, List<string> problems)
    {
        FormulaType? namedType = ReadDeclaredType(named.Type);
        if (namedType == null) return AddProblem(problems, scope.Value, node, $"{path} is declared \"{named.Type}\", which is not supported yet");
        return namedType;
    }

    // the province cannot be known at load, so the type is the template's (engineSpec.md §7.3). when the part
    // before the step is no province, the chain was more likely a mistyped path, so that is what is reported
    static FormulaType? FindRefStepType(RefStep step, string? path, SyntaxNode node, TypeScope scope, List<string> problems)
    {
        List<string> provinceProblems = [];
        FormulaType? provinceType = FindNodeType(step.Province, scope, provinceProblems);
        bool isProvince = provinceType is ProvinceType;
        if (!isProvince)
        {
            if (path != null) return AddProblem(problems, scope.Value, node, $"names nothing (looked for {path})");
            problems.AddRange(provinceProblems);
            if (provinceType == null) return null;
            return AddProblem(problems, scope.Value, step.Province, $"only a province can be stepped into, found {Describe(provinceType)}");
        }

        string[] templateSteps = [step.InstitutionName, step.ValueName];
        Value? declared = scope.GameState.FindTemplateValue(templateSteps);
        string stepName = $"{step.InstitutionName}.{step.ValueName}";
        if (declared == null) return AddProblem(problems, scope.Value, node, $"no template declares {stepName}");
        return ReadNamedType(declared, stepName, node, scope, problems);
    }

    static FormulaType? FindUnaryType(UnaryNode unary, TypeScope scope, List<string> problems)
    {
        FormulaType? operand = FindNodeType(unary.Operand, scope, problems);
        bool isNot = unary.Operator == TokenKind.Not;
        if (isNot)
        {
            CheckBoolean(operand, "the operand of not", unary.Operand, scope, problems);
            return new BooleanType();
        }
        CheckNumeric(operand, "the operand of -", unary.Operand, scope, problems);
        return new NumberType();
    }

    static FormulaType? FindBinaryType(BinaryNode binary, TypeScope scope, List<string> problems)
    {
        FormulaType? left = FindNodeType(binary.Left, scope, problems);
        FormulaType? right = FindNodeType(binary.Right, scope, problems);
        string symbol = OperatorSymbols[binary.Operator];
        bool isLogical = binary.Operator is TokenKind.And or TokenKind.Or;
        if (isLogical)
        {
            CheckBoolean(left, $"the left side of {symbol}", binary.Left, scope, problems);
            CheckBoolean(right, $"the right side of {symbol}", binary.Right, scope, problems);
            return new BooleanType();
        }

        bool isNotEvaluatedYet = binary.Operator is TokenKind.FloorDivide or TokenKind.Remainder or TokenKind.Power;
        if (isNotEvaluatedYet) return AddProblem(problems, scope.Value, binary, $"{symbol} is not supported yet");
        CheckNumeric(left, $"the left side of {symbol}", binary.Left, scope, problems);
        CheckNumeric(right, $"the right side of {symbol}", binary.Right, scope, problems);
        return new NumberType();
    }

    // each operator compares the two operands on either side of it. ordering needs numbers;
    // equality needs two things of exactly the same type, and not lists yet (ListResult); in needs a list of the left side's type
    static FormulaType? FindComparisonType(ComparisonNode comparison, TypeScope scope, List<string> problems)
    {
        List<FormulaType?> operandTypes = [];
        foreach (SyntaxNode operand in comparison.Operands)
        {
            operandTypes.Add(FindNodeType(operand, scope, problems));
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
                CheckMembership(left, right, symbol, rightOperand, scope, problems);
            }
            else if (isEquality)
            {
                bool bothKnown = left != null && right != null;
                bool isListEquality = left is ListType;
                if (bothKnown && left != right)
                {
                    AddProblem(problems, scope.Value, rightOperand, $"{symbol} compares {Describe(left)} with {Describe(right)}");
                }
                else if (isListEquality)
                {
                    AddProblem(problems, scope.Value, rightOperand, $"{symbol} between two lists is not supported yet");
                }
            }
            else
            {
                CheckNumeric(left, $"the left side of {symbol}", leftOperand, scope, problems);
                CheckNumeric(right, $"the right side of {symbol}", rightOperand, scope, problems);
            }
        }
        return new BooleanType();
    }

    // x in xs: xs is a list of exactly x's type. a list of lists is refused, since its items would compare by reference (ListResult)
    static void CheckMembership(FormulaType? left, FormulaType? right, string symbol, SyntaxNode rightOperand, TypeScope scope, List<string> problems)
    {
        bool bothKnown = left != null && right != null;
        if (!bothKnown) return;
        if (right is not ListType list)
        {
            AddProblem(problems, scope.Value, rightOperand, $"the right side of {symbol} must be a list, found {Describe(right)}");
            return;
        }
        if (list.Element is ListType)
        {
            AddProblem(problems, scope.Value, rightOperand, $"{symbol} on a list of lists is not supported yet");
            return;
        }
        bool isSameType = left == list.Element;
        if (!isSameType) AddProblem(problems, scope.Value, rightOperand, $"{symbol} looks for {Describe(left)} in {Describe(right)}");
    }

    // both branches must have the same type, which is then the conditional's own
    static FormulaType? FindConditionalType(ConditionalNode conditional, TypeScope scope, List<string> problems)
    {
        FormulaType? condition = FindNodeType(conditional.Condition, scope, problems);
        FormulaType? whenTrue = FindNodeType(conditional.WhenTrue, scope, problems);
        FormulaType? whenFalse = FindNodeType(conditional.WhenFalse, scope, problems);
        CheckBoolean(condition, "the condition after if", conditional.Condition, scope, problems);

        bool bothKnown = whenTrue != null && whenFalse != null;
        if (!bothKnown) return null;
        bool isSameType = whenTrue == whenFalse;
        if (!isSameType) return AddProblem(problems, scope.Value, conditional, $"both branches must have the same type, found {Describe(whenTrue)} and {Describe(whenFalse)}");
        return whenTrue;
    }

    // an unknown type was already reported where it was found, so it is not reported again
    static void CheckBoolean(FormulaType? found, string role, SyntaxNode node, TypeScope scope, List<string> problems)
    {
        bool isWrongType = found != null && found is not BooleanType;
        if (isWrongType) AddProblem(problems, scope.Value, node, $"{role} must be a bool, found {Describe(found)}");
    }

    // a bool is never a number: it only does logic. an unknown type was already reported where it was found,
    // so it is not reported again
    static void CheckNumeric(FormulaType? found, string role, SyntaxNode node, TypeScope scope, List<string> problems)
    {
        bool isWrongType = found != null && found is not NumberType;
        if (isWrongType) AddProblem(problems, scope.Value, node, $"{role} must be a number, found {Describe(found)}");
    }

    static string Describe(FormulaType? type)
    {
        if (type is NumberType) return "a number";
        if (type is BooleanType) return "a bool";
        if (type is ProvinceType) return "a province";
        if (type is ListType list) return $"a list, each item {Describe(list.Element)}";
        return "something unknown";
    }

    // always returns null, so a failing step can return this directly
    static FormulaType? AddProblem(List<string> problems, Value value, SyntaxNode node, string reason)
    {
        problems.Add($"{value.Path}: \"{value.Formula}\" at {node.Position}: {reason}");
        return null;
    }
}
