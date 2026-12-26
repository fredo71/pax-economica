// works out the type of every part of a formula without evaluating it, and lists every problem found.
// a part whose type cannot be worked out gives null and is reported once: the parts above it skip their
// own checks on it, so one mistake does not come back as a problem at every level (engineSpec.md §2)
public static class FormulaTypeChecker
{
    static readonly Dictionary<string, FormulaType> DeclaredTypes = new()
    {
        ["float"] = new FloatType(),
        ["int"] = new IntegerType(),
        ["bool"] = new BooleanType(),
        ["str"] = new TextType(),
        ["ref(province)"] = new ProvinceType(),
        ["ref(actor)"] = new ActorType(),
        ["ref(entity)"] = new EntityType(),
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
        TypeScope scope = new(gameState, value, new Dictionary<string, FormulaType>());
        return CheckFormula(scope);
    }

    // the same for a formula with names of its own, such as an action's parameters: they are the scope's locals
    public static List<string> CheckFormula(TypeScope scope)
    {
        Value value = scope.Value;
        List<string> problems = [];
        FormulaType? declared = ReadDeclaredType(value.Type);
        if (declared == null) problems.Add($"{value.Path}: type \"{value.Type}\" is not supported yet");
        if (value.IsChangeable) return problems;

        List<string> readingProblems = [];
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula!, readingProblems);
        if (tree == null)
        {
            foreach (string readingProblem in readingProblems) problems.Add($"{value.Path}: \"{value.Formula}\" {readingProblem}");
            return problems;
        }

        FormulaType? found = FindNodeType(tree, scope, problems);
        bool bothKnown = declared != null && found != null;
        if (bothKnown && !IsAssignable(found!, declared!))
        {
            AddProblem(problems, scope.Value, tree, $"it gives {Describe(found)}, but the value is declared \"{value.Type}\"");
        }
        return problems;
    }

    const string ListPrefix = "list[";
    const string ListSuffix = "]";
    const string TypedListArguments = "list[T](...) takes nothing, one list written [a, b], a comprehension, or a list to copy";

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

    // public for FunctionChecker, which checks each expression of a function's statements here
    public static FormulaType? FindNodeType(SyntaxNode node, TypeScope scope, List<string> problems)
    {
        if (node is NumberNode number) return number.IsWhole ? new IntegerType() : new FloatType();
        if (node is BooleanNode) return new BooleanType();
        if (node is TextNode) return new TextType();
        if (node is NameNode or MemberNode) return FindNameType(node, scope, problems);
        if (node is UnaryNode unary) return FindUnaryType(unary, scope, problems);
        if (node is BinaryNode binary) return FindBinaryType(binary, scope, problems);
        if (node is ComparisonNode comparison) return FindComparisonType(comparison, scope, problems);
        if (node is ConditionalNode conditional) return FindConditionalType(conditional, scope, problems);
        if (node is CallNode call) return FindCallType(call, scope, problems);
        if (node is IndexNode index) return FindIndexType(index, scope, problems);
        if (node is NoneNode) return AddProblem(problems, scope.Value, node, "None does not exist: every type has its own empty figure, such as 0, False, \"\", list[float]() or provinces.nowhere");
        if (node is ListNode) return AddProblem(problems, scope.Value, node, "a list is written with its type: list[float]([1, 2]), or list[float]() when empty");
        if (node is ComprehensionNode) return AddProblem(problems, scope.Value, node, "a comprehension is written inside list[T](...) or a reducer: list[float](x for x in xs), sum(x for x in xs)");
        if (node is LambdaNode) return AddProblem(problems, scope.Value, node, "a lambda is only written as the key= of min or max");
        if (node is NearestHolderNode nearest) return FindNearestHolderType(nearest, scope, problems);
        return AddProblem(problems, scope.Value, node, "this is not supported yet");
    }

    static FormulaType? FindCallType(CallNode call, TypeScope scope, List<string> problems)
    {
        bool hasNamedArguments = call.NamedArguments.Count > 0;
        if (hasNamedArguments) return FindChooserType(call, scope, problems);
        if (FormulaNames.IsTypedListCall(call)) return FindTypedListType(call, scope, problems);
        if (FormulaNames.IsNumberFunctionCall(call)) return FindNumberFunctionType(call, ((NameNode)call.Function).Name, scope, problems);
        if (call.Function is not NameNode function) return AddProblem(problems, scope.Value, call, "only list[T](...) and the built-in functions can be called yet");
        if (scope.GameState.Functions.ContainsKey(function.Name)) return FindScenarioCallType(call, function.Name, scope, problems);
        if (function.Name == FormulaNames.RangeFunction) return AddProblem(problems, scope.Value, call, "range(n) is only written after for ... in, inside a function");
        if (FormulaNames.ChanceFunctions.Contains(function.Name)) return FindChanceType(call, function.Name, scope, problems);
        if (function.Name == FormulaNames.HasAttributeFunction) return FindHasAttributeType(call, scope, problems);
        if (function.Name == FormulaNames.FlattenFunction) return FindFlattenType(call, scope, problems);

        bool hasOneArgument = call.Arguments.Count == 1;
        if (!hasOneArgument) return AddProblem(problems, scope.Value, call, $"{function.Name} takes one list, or a comprehension");
        if (function.Name == FormulaNames.LengthFunction) return FindLengthType(call, scope, problems);
        if (FormulaNames.NumberReducers.Contains(function.Name)) return FindNumberReducerType(call, function.Name, scope, problems);
        if (FormulaNames.BooleanReducers.Contains(function.Name)) return FindReducerType(call, function.Name, new BooleanType(), scope, problems);
        return AddProblem(problems, scope.Value, call, $"{function.Name} is not a function that is supported yet");
    }

    // max(xs, key=lambda p: e) gives the item of xs whose e is highest, min the lowest: the item, not the figure.
    // xs must be a list, not a bare comprehension, so that an empty one still knows its element type's default
    static FormulaType? FindChooserType(CallNode call, TypeScope scope, List<string> problems)
    {
        bool isChooser = call.Function is NameNode { Name: FormulaNames.MinimumFunction or FormulaNames.MaximumFunction };
        bool hasOnlyKey = call.NamedArguments.Count == 1 && call.NamedArguments.ContainsKey(FormulaNames.KeyArgument);
        if (!isChooser || !hasOnlyKey) return AddProblem(problems, scope.Value, call, "only min and max take a named argument, and only key=");
        bool hasOneList = call.Arguments.Count == 1;
        if (!hasOneList) return AddProblem(problems, scope.Value, call, "min and max with key= take one list");

        SyntaxNode key = call.NamedArguments[FormulaNames.KeyArgument];
        if (key is not LambdaNode lambda) return AddProblem(problems, scope.Value, key, "key= takes a lambda: key=lambda p: ...");
        if (FormulaNames.IsReservedName(lambda.ParameterName)) return AddProblem(problems, scope.Value, lambda, $"{lambda.ParameterName} already means something, so it cannot name each item");

        SyntaxNode source = call.Arguments[0];
        if (source is ComprehensionNode) return AddProblem(problems, scope.Value, source, "write the list with its type, list[T](... for ...), so an empty one still knows its default");
        FormulaType? sourceType = FindNodeType(source, scope, problems);
        if (sourceType == null) return null;
        if (sourceType is not ListType list) return AddProblem(problems, scope.Value, source, $"min and max with key= need a list, found {Describe(sourceType)}");

        TypeScope inside = scope.WithLocal(lambda.ParameterName, list.Element);
        FormulaType? keyType = FindNodeType(lambda.Body, inside, problems);
        CheckNumeric(keyType, "the key", lambda.Body, inside, problems);
        return list.Element;
    }

    // list[T](), list[T]([a, b]) or list[T](e for x in xs): every item must be exactly T
    static FormulaType? FindTypedListType(CallNode call, TypeScope scope, List<string> problems)
    {
        SyntaxNode typePart = ((IndexNode)call.Function).Index;
        FormulaType? element = ReadWrittenType(typePart);
        if (element == null) return AddProblem(problems, scope.Value, typePart, "this is not a type that is supported yet");
        bool isEmpty = call.Arguments.Count == 0;
        if (isEmpty) return new ListType(element);

        bool hasOneArgument = call.Arguments.Count == 1;
        if (!hasOneArgument) return AddProblem(problems, scope.Value, call, TypedListArguments);
        SyntaxNode argument = call.Arguments[0];
        if (argument is ComprehensionNode comprehension)
        {
            FormulaType? built = FindComprehensionType(comprehension, scope, problems);
            bool isWrongBuiltType = built != null && !IsAssignable(built, element);
            if (isWrongBuiltType) AddProblem(problems, scope.Value, comprehension.Result, $"each item of this list must be {Describe(element)}, found {Describe(built)}");
            return new ListType(element);
        }

        if (argument is not ListNode written) return FindCopiedListType(argument, element, scope, problems);
        foreach (SyntaxNode item in written.Items)
        {
            FormulaType? itemType = FindNodeType(item, scope, problems);
            bool isWrongType = itemType != null && !IsAssignable(itemType, element);
            if (isWrongType) AddProblem(problems, scope.Value, item, $"an item of this list must be {Describe(element)}, found {Describe(itemType)}");
        }
        return new ListType(element);
    }

    // list[T](xs) copies xs, as Python's list(xs) does: the only way to give a function's list a second name (§2 Functions)
    static FormulaType? FindCopiedListType(SyntaxNode copied, FormulaType element, TypeScope scope, List<string> problems)
    {
        FormulaType? copiedType = FindNodeType(copied, scope, problems);
        if (copiedType == null) return null;
        if (copiedType is not ListType copiedList) return AddProblem(problems, scope.Value, copied, $"{TypedListArguments}, found {Describe(copiedType)}");
        bool itemsFit = IsAssignable(copiedList.Element, element);
        if (!itemsFit) return AddProblem(problems, scope.Value, copied, $"an item of the copied list must be {Describe(element)}, found {Describe(copiedList.Element)}");
        return new ListType(element);
    }

    static FormulaType? FindLengthType(CallNode call, TypeScope scope, List<string> problems)
    {
        FindItemType(call.Arguments[0], FormulaNames.LengthFunction, scope, problems);
        return new IntegerType();
    }

    // a call to one of the scenario's functions: as many arguments as it has parameters, each of its parameter's type.
    // a function that cannot be read gives null here; its own problems are listed when the functions are checked
    static FormulaType? FindScenarioCallType(CallNode call, string functionName, TypeScope scope, List<string> problems)
    {
        List<string> readingProblems = [];
        ScenarioFunction? function = FunctionReader.ReadFunction(functionName, scope.GameState.Functions[functionName], readingProblems);
        if (function == null) return AddProblem(problems, scope.Value, call, $"function {functionName} cannot be read");
        bool hasRightCount = call.Arguments.Count == function.Parameters.Count;
        if (!hasRightCount) return AddProblem(problems, scope.Value, call, $"{functionName} takes {function.Parameters.Count} arguments, not {call.Arguments.Count}");

        for (int index = 0; index < call.Arguments.Count; index++)
        {
            FunctionParameter parameter = function.Parameters[index];
            FormulaType? expected = ReadWrittenType(parameter.Type);
            FormulaType? found = FindNodeType(call.Arguments[index], scope, problems);
            bool isWrongType = expected != null && found != null && !IsAssignable(found, expected);
            if (isWrongType) AddProblem(problems, scope.Value, call.Arguments[index], $"{parameter.Name} of {functionName} must be {Describe(expected)}, found {Describe(found)}");
        }
        return ReadWrittenType(function.ResultType);
    }

    // hasattr(holder, "institution_x") or hasattr(holder, "institution_x.value"): the name is written, not computed, and a
    // template must declare it, so a misspelt one is refused here instead of reading False forever
    static FormulaType? FindHasAttributeType(CallNode call, TypeScope scope, List<string> problems)
    {
        bool hasTwoArguments = call.Arguments.Count == 2;
        if (!hasTwoArguments) return AddProblem(problems, scope.Value, call, "hasattr takes a holder and a written name: hasattr(p, \"institution_x.value\")");
        FormulaType? holderType = FindNodeType(call.Arguments[0], scope, problems);
        bool isHolder = holderType is null or ProvinceType or ActorType or EntityType;
        if (!isHolder) AddProblem(problems, scope.Value, call.Arguments[0], $"hasattr needs a province, an actor or an entity, found {Describe(holderType)}");
        if (call.Arguments[1] is not TextNode name) return AddProblem(problems, scope.Value, call.Arguments[1], "hasattr's name is written in quotes: \"institution_x.value\"");

        string[] steps = name.Text.Split('.');
        bool hasOneOrTwoSteps = steps.Length is 1 or 2;
        Institution? template = hasOneOrTwoSteps ? scope.GameState.Templates.GetValueOrDefault(steps[0]) : null;
        bool isDeclared = template != null && (steps.Length == 1 || template.Values.ContainsKey(steps[1]));
        if (!isDeclared) AddProblem(problems, scope.Value, name, $"no template declares {name.Text}");
        return new BooleanType();
    }

    // flatten(xs): the items of every inner list, in order, as one list
    static FormulaType? FindFlattenType(CallNode call, TypeScope scope, List<string> problems)
    {
        bool hasOneList = call.Arguments.Count == 1;
        if (!hasOneList) return AddProblem(problems, scope.Value, call, "flatten takes one list of lists");
        FormulaType? sourceType = FindNodeType(call.Arguments[0], scope, problems);
        if (sourceType == null) return null;
        if (sourceType is not ListType { Element: ListType inner }) return AddProblem(problems, scope.Value, call.Arguments[0], $"flatten needs a list of lists, found {Describe(sourceType)}");
        return inner;
    }

    // random() gives a float, uniform(a, b) a float, randint(a, b) an int, choice(xs) an item of xs. choice needs a typed
    // list rather than a bare comprehension, so that an empty one still knows its default (as min and max with key= do)
    static FormulaType? FindChanceType(CallNode call, string function, TypeScope scope, List<string> problems)
    {
        if (function == FormulaNames.RandomFunction)
        {
            bool hasNoArgument = call.Arguments.Count == 0;
            if (!hasNoArgument) return AddProblem(problems, scope.Value, call, "random() takes nothing");
            return new FloatType();
        }

        if (function == FormulaNames.ChoiceFunction)
        {
            bool hasOneList = call.Arguments.Count == 1;
            if (!hasOneList) return AddProblem(problems, scope.Value, call, "choice takes one list");
            SyntaxNode source = call.Arguments[0];
            if (source is ComprehensionNode) return AddProblem(problems, scope.Value, source, "write the list with its type, list[T](... for ...), so an empty one still knows its default");
            FormulaType? sourceType = FindNodeType(source, scope, problems);
            if (sourceType == null) return null;
            if (sourceType is not ListType list) return AddProblem(problems, scope.Value, source, $"choice needs a list, found {Describe(sourceType)}");
            return list.Element;
        }

        bool hasTwoBounds = call.Arguments.Count == 2;
        if (!hasTwoBounds) return AddProblem(problems, scope.Value, call, $"{function} takes two numbers: {function}(a, b)");
        FormulaType? low = FindNodeType(call.Arguments[0], scope, problems);
        FormulaType? high = FindNodeType(call.Arguments[1], scope, problems);
        bool isInteger = function == FormulaNames.RandomIntegerFunction;
        if (isInteger)
        {
            CheckInteger(low, "the lower bound of randint", call.Arguments[0], scope, problems);
            CheckInteger(high, "the upper bound of randint", call.Arguments[1], scope, problems);
            return new IntegerType();
        }
        CheckNumeric(low, "the lower bound of uniform", call.Arguments[0], scope, problems);
        CheckNumeric(high, "the upper bound of uniform", call.Arguments[1], scope, problems);
        return new FloatType();
    }

    // abs, sign, round, int, clamp, and min / max of two numbers or more (§2 selection). round, int and sign give an int;
    // abs, clamp, min and max give an int when every argument is one, and a float otherwise
    static FormulaType? FindNumberFunctionType(CallNode call, string function, TypeScope scope, List<string> problems)
    {
        bool isClamp = function == FormulaNames.ClampFunction;
        bool comparesNumbers = function is FormulaNames.MinimumFunction or FormulaNames.MaximumFunction;
        bool hasRightCount = isClamp ? call.Arguments.Count == 3 : comparesNumbers || call.Arguments.Count == 1;
        string expected = isClamp ? "three numbers: clamp(x, low, high)" : "one number";
        if (!hasRightCount) return AddProblem(problems, scope.Value, call, $"{function} takes {expected}");

        bool allIntegers = true;
        bool hasWrongArgument = false;
        foreach (SyntaxNode argument in call.Arguments)
        {
            FormulaType? argumentType = FindNodeType(argument, scope, problems);
            CheckNumeric(argumentType, $"an argument of {function}", argument, scope, problems);
            if (argumentType is not IntegerType) allIntegers = false;
            if (argumentType == null || !IsNumberType(argumentType)) hasWrongArgument = true;
        }

        if (hasWrongArgument) return null;
        bool alwaysGivesInteger = function is FormulaNames.RoundFunction or FormulaNames.IntegerFunction or FormulaNames.SignFunction;
        if (alwaysGivesInteger || allIntegers) return new IntegerType();
        return new FloatType();
    }

    // sum, min and max keep the items' type, so ints add up to an int; avg always gives a float
    static FormulaType? FindNumberReducerType(CallNode call, string reducer, TypeScope scope, List<string> problems)
    {
        FormulaType? itemType = FindItemType(call.Arguments[0], reducer, scope, problems);
        bool isWrongType = itemType != null && !IsNumberType(itemType);
        if (isWrongType) AddProblem(problems, scope.Value, call.Arguments[0], $"{reducer} needs a number for each item, found {Describe(itemType)}");
        bool isAverage = reducer == FormulaNames.AverageFunction;
        if (itemType == null || isWrongType) return null;
        bool keepsInteger = itemType is IntegerType && !isAverage;
        return keepsInteger ? new IntegerType() : new FloatType();
    }

    // any and all take bools and give a bool
    static FormulaType? FindReducerType(CallNode call, string reducer, FormulaType itemType, TypeScope scope, List<string> problems)
    {
        FormulaType? found = FindItemType(call.Arguments[0], reducer, scope, problems);
        bool isWrongType = found != null && found != itemType;
        if (isWrongType) AddProblem(problems, scope.Value, call.Arguments[0], $"{reducer} needs {Describe(itemType)} for each item, found {Describe(found)}");
        return itemType;
    }

    // the type of each item a list or a comprehension gives. sum([x for x in xs]) and sum(x for x in xs) read the
    // same, since the tree cannot tell the brackets apart and both are valid Python
    static FormulaType? FindItemType(SyntaxNode argument, string function, TypeScope scope, List<string> problems)
    {
        if (argument is ComprehensionNode comprehension) return FindComprehensionType(comprehension, scope, problems);
        FormulaType? argumentType = FindNodeType(argument, scope, problems);
        if (argumentType == null) return null;
        if (argumentType is ListType list) return list.Element;
        return AddProblem(problems, scope.Value, argument, $"{function} needs a list, found {Describe(argumentType)}");
    }

    // e for x in xs if c: x is a local name inside, holding each item of xs in turn. gives the type of e
    static FormulaType? FindComprehensionType(ComprehensionNode comprehension, TypeScope scope, List<string> problems)
    {
        bool hasOneName = comprehension.VariableNames.Count == 1;
        if (!hasOneName) return AddProblem(problems, scope.Value, comprehension, "for a, b in ... needs dictionaries, which are not supported yet");
        string itemName = comprehension.VariableNames[0];
        if (FormulaNames.IsReservedName(itemName)) return AddProblem(problems, scope.Value, comprehension, $"{itemName} already means something, so it cannot name each item");

        FormulaType? source = FindNodeType(comprehension.Source, scope, problems);
        if (source == null) return null;
        if (source is not ListType list) return AddProblem(problems, scope.Value, comprehension.Source, $"for ... in needs a list, found {Describe(source)}");

        TypeScope inside = scope.WithLocal(itemName, list.Element);
        if (comprehension.Filter != null)
        {
            FormulaType? filter = FindNodeType(comprehension.Filter, inside, problems);
            CheckBoolean(filter, "the condition after if", comprehension.Filter, inside, problems);
        }
        return FindNodeType(comprehension.Result, inside, problems);
    }

    // xs[i] gives what the list holds
    static FormulaType? FindIndexType(IndexNode index, TypeScope scope, List<string> problems)
    {
        FormulaType? target = FindNodeType(index.Target, scope, problems);
        FormulaType? position = FindNodeType(index.Index, scope, problems);
        CheckInteger(position, "an index", index.Index, scope, problems);
        if (target == null) return null;
        if (target is not ListType list) return AddProblem(problems, scope.Value, index.Target, $"only a list can be indexed, found {Describe(target)}");
        return list.Element;
    }

    // a local name (an item of a comprehension) comes first, then the root provinces, then the declared Type of the
    // value a name points at, or a province when it stops at one (provinces.be_wlx). a chain that is not a path may
    // still step through a ref (FindRefStepType)
    static FormulaType? FindNameType(SyntaxNode node, TypeScope scope, List<string> problems)
    {
        if (node is NameNode local && scope.Locals.TryGetValue(local.Name, out FormulaType? localType)) return localType;
        bool isProvincesRoot = node is NameNode { Name: GameState.ProvincesPathRoot };
        if (isProvincesRoot) return new ListType(new ProvinceType());
        bool isActorsRoot = node is NameNode { Name: GameState.ActorsPathRoot };
        if (isActorsRoot) return new ListType(new ActorType());
        bool isEntitiesRoot = node is NameNode { Name: GameState.EntitiesPathRoot };
        if (isEntitiesRoot) return new ListType(new EntityType());

        string? path = FormulaNames.FindPath(node, scope.Value);
        if (path != null)
        {
            string? provinceId = scope.GameState.FindProvinceId(path);
            if (provinceId != null) return new ProvinceType();
            string? actorTag = scope.GameState.FindActorTag(path);
            if (actorTag != null) return new ActorType();
            string? entityId = scope.GameState.FindEntityId(path);
            if (entityId != null) return new EntityType();
            Value? named = scope.GameState.FindValue(path);
            if (named != null) return ReadNamedType(named, path, node, scope, problems);
        }

        FieldStep? field = FormulaNames.FindFieldStep(node, scope.GameState, scope.Value);
        if (field != null) return FindFieldType(field, scope, problems);
        RefStep? step = FormulaNames.FindRefStep(node);
        if (step != null) return FindRefStepType(step, path, node, scope, problems);
        bool startsWithNearestHolder = node is MemberNode { Target: NearestHolderNode };
        if (startsWithNearestHolder && FindNodeType(((MemberNode)node).Target, scope, problems) == null) return null;
        if (path == null) return AddProblem(problems, scope.Value, node, "only names joined by dots can be read, or a province followed by an institution and a value: p.institution_x.value");
        if (node is NameNode unknown && scope.FunctionLocalNames != null)
        {
            bool isLocalOutOfReach = scope.FunctionLocalNames.Contains(unknown.Name);
            if (isLocalOutOfReach) return AddProblem(problems, scope.Value, node, $"{unknown.Name} is not a parameter or a local here: a local assigned inside a block (a loop, an if) lives only in that block, so assign it before the block to use it after");
            return AddProblem(problems, scope.Value, node, $"{unknown.Name} is not a parameter or a local: a function sits on no holder, so it reads the game through its parameters or from the roots (provinces, actors, entities, world)");
        }
        return AddProblem(problems, scope.Value, node, $"names nothing (looked for {path})");
    }

    // @Province, @Actor, @Entity: the holder the value sits on. @World and @Institution are refused, since a fixed
    // name already reaches what they would (world.…, or a sibling's name)
    static FormulaType? FindNearestHolderType(NearestHolderNode nearest, TypeScope scope, List<string> problems)
    {
        FormulaType? holderType = FindHolderKindType(nearest.HolderKind);
        if (holderType == null) return AddProblem(problems, scope.Value, nearest, $"@{nearest.HolderKind} is not supported: only @Province, @Actor and @Entity are (for the world, write world.technology.tech; for a value next to this one, its own name)");
        Result? holder = FormulaNames.FindNearestHolder(nearest.HolderKind, scope.Value);
        if (holder == null) return AddProblem(problems, scope.Value, nearest, $"@{nearest.HolderKind}: {scope.Value.Path} does not sit on {Describe(holderType)}");
        return holderType;
    }

    // null for a kind @ does not support
    static FormulaType? FindHolderKindType(string holderKind)
    {
        if (holderKind == FormulaNames.ProvinceKind) return new ProvinceType();
        if (holderKind == FormulaNames.ActorKind) return new ActorType();
        if (holderKind == FormulaNames.EntityKind) return new EntityType();
        return null;
    }

    // p.owner and e.owner are actors, e.location is a province: the engine's own fields (§6, §10.2)
    static FormulaType? FindFieldType(FieldStep step, TypeScope scope, List<string> problems)
    {
        FormulaType? holderType = FindNodeType(step.Holder, scope, problems);
        if (holderType == null) return null;
        bool isOwner = step.FieldName == FormulaNames.OwnerField;
        bool hasField = isOwner ? holderType is ProvinceType or EntityType : holderType is EntityType;
        string holders = isOwner ? "a province or an entity" : "an entity";
        if (!hasField) return AddProblem(problems, scope.Value, step.Holder, $"only {holders} has a {step.FieldName}, found {Describe(holderType)}");
        return isOwner ? new ActorType() : new ProvinceType();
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
        List<string> holderProblems = [];
        FormulaType? holderType = FindNodeType(step.Holder, scope, holderProblems);
        bool isHolder = holderType is ProvinceType or ActorType or EntityType;
        if (!isHolder)
        {
            if (path != null) return AddProblem(problems, scope.Value, node, $"names nothing (looked for {path})");
            problems.AddRange(holderProblems);
            if (holderType == null) return null;
            return AddProblem(problems, scope.Value, step.Holder, $"only a province, an actor or an entity can be stepped into, found {Describe(holderType)}");
        }
        problems.AddRange(holderProblems);

        string[] templateSteps = [step.InstitutionName, step.ValueName];
        Value? declared = scope.GameState.FindTemplateValue(templateSteps);
        string stepName = $"{step.InstitutionName}.{step.ValueName}";
        bool namesMissingEntity = step.InstitutionName == Actor.EntitiesStep && path != null;
        if (declared == null && namesMissingEntity) return AddProblem(problems, scope.Value, node, $"names nothing (looked for {path})");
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
        bool isMinus = unary.Operator == TokenKind.Minus;
        if (!isMinus) throw new InvalidOperationException($"{unary.Operator} is a unary operator with no type check yet");
        CheckNumeric(operand, "the operand of -", unary.Operand, scope, problems);
        bool isNumber = operand != null && IsNumberType(operand);
        if (!isNumber) return null;
        return operand is IntegerType ? new IntegerType() : new FloatType();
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

        CheckNumeric(left, $"the left side of {symbol}", binary.Left, scope, problems);
        bool isPower = binary.Operator == TokenKind.Power;
        if (isPower) CheckInteger(right, "the exponent of **", binary.Right, scope, problems);
        else CheckNumeric(right, $"the right side of {symbol}", binary.Right, scope, problems);
        bool bothNumbers = left != null && right != null && IsNumberType(left) && IsNumberType(right);
        if (!bothNumbers) return null;
        bool exponentIsWrong = isPower && right is not IntegerType;
        if (exponentIsWrong) return null;
        bool alwaysGivesFloat = binary.Operator == TokenKind.Divide;
        if (alwaysGivesFloat) return new FloatType();
        return CombineNumbers(left, right);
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
                if (bothKnown && !IsComparable(left!, right!))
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
        bool isSameType = IsAssignable(left!, list.Element);
        if (!isSameType) AddProblem(problems, scope.Value, rightOperand, $"{symbol} looks for {Describe(left)} in {Describe(right)}");
    }

    // both branches must have the same type, which is then the conditional's own; an int and a float give a float
    static FormulaType? FindConditionalType(ConditionalNode conditional, TypeScope scope, List<string> problems)
    {
        FormulaType? condition = FindNodeType(conditional.Condition, scope, problems);
        FormulaType? whenTrue = FindNodeType(conditional.WhenTrue, scope, problems);
        FormulaType? whenFalse = FindNodeType(conditional.WhenFalse, scope, problems);
        CheckBoolean(condition, "the condition after if", conditional.Condition, scope, problems);

        bool bothKnown = whenTrue != null && whenFalse != null;
        if (!bothKnown) return null;
        if (whenTrue == whenFalse) return whenTrue;
        bool bothNumbers = IsNumberType(whenTrue!) && IsNumberType(whenFalse!);
        if (bothNumbers) return new FloatType();
        return AddProblem(problems, scope.Value, conditional, $"both branches must have the same type, found {Describe(whenTrue)} and {Describe(whenFalse)}");
    }

    // an int counts wherever a float is expected (engineSpec.md §2), never the reverse; every other type must be exactly equal
    public static bool IsAssignable(FormulaType found, FormulaType expected)
    {
        bool isIntegerWidened = found is IntegerType && expected is FloatType;
        return found == expected || isIntegerWidened;
    }

    // == between two things of the same type, or between two numbers, as 1 == 1.0 in Python
    static bool IsComparable(FormulaType left, FormulaType right)
    {
        bool bothNumbers = IsNumberType(left) && IsNumberType(right);
        return left == right || bothNumbers;
    }

    static bool IsNumberType(FormulaType type)
    {
        return type is IntegerType or FloatType;
    }

    // an int with an int stays an int; anything with a float is a float
    static FormulaType CombineNumbers(FormulaType? left, FormulaType? right)
    {
        bool bothIntegers = left is IntegerType && right is IntegerType;
        return bothIntegers ? new IntegerType() : new FloatType();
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
        bool isWrongType = found != null && !IsNumberType(found);
        if (isWrongType) AddProblem(problems, scope.Value, node, $"{role} must be a number, found {Describe(found)}");
    }

    // an unknown type was already reported where it was found, so it is not reported again
    static void CheckInteger(FormulaType? found, string role, SyntaxNode node, TypeScope scope, List<string> problems)
    {
        bool isWrongType = found != null && found is not IntegerType;
        if (isWrongType) AddProblem(problems, scope.Value, node, $"{role} must be an int, found {Describe(found)}");
    }

    // public for FunctionChecker's messages
    public static string Describe(FormulaType? type)
    {
        if (type is IntegerType) return "an int";
        if (type is FloatType) return "a float";
        if (type is BooleanType) return "a bool";
        if (type is TextType) return "a str";
        if (type is ProvinceType) return "a province";
        if (type is ActorType) return "an actor";
        if (type is EntityType) return "an entity";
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
