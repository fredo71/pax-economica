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
        EvaluationScope scope = new(previousGameState, value, new Dictionary<string, Result>());
        return Evaluate(scope);
    }

    // the same for a formula with names of its own, such as an action's parameters: they are the scope's locals
    public static Result Evaluate(EvaluationScope scope)
    {
        Value value = scope.Value;
        List<string> readingProblems = [];
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(value.Formula!, readingProblems);
        if (tree == null) throw new InvalidOperationException($"{value.Path}: \"{value.Formula}\" {string.Join("; ", readingProblems)}, yet it passed the type check");
        return EvaluateNode(tree, scope);
    }

    // public for FunctionRunner, which evaluates each expression of a function's statements here
    public static Result EvaluateNode(SyntaxNode node, EvaluationScope scope)
    {
        if (node is NumberNode number) return new NumberResult(Saturate(number.Figure));
        if (node is BooleanNode boolean) return new BooleanResult(boolean.IsTrue);
        if (node is TextNode text) return new TextResult(text.Text);
        if (node is NameNode or MemberNode) return FindResult(node, scope);
        if (node is UnaryNode unary) return EvaluateUnary(unary, scope);
        if (node is BinaryNode binary) return EvaluateBinary(binary, scope);
        if (node is ComparisonNode comparison) return EvaluateComparison(comparison, scope);
        if (node is ConditionalNode conditional) return EvaluateConditional(conditional, scope);
        if (node is CallNode call) return EvaluateCall(call, scope);
        if (node is IndexNode index) return EvaluateIndex(index, scope);
        if (node is NearestHolderNode nearest) return FindNearestHolder(nearest, scope);
        throw DescribeTypeCheckBug(node, scope.Value, "this is not supported yet");
    }

    static Result EvaluateCall(CallNode call, EvaluationScope scope)
    {
        if (FormulaNames.IsTypedListCall(call)) return EvaluateTypedList(call, scope);
        if (FormulaNames.IsNumberFunctionCall(call)) return EvaluateNumberFunction(call, ((NameNode)call.Function).Name, scope);
        if (call.Function is not NameNode function) throw DescribeTypeCheckBug(call, scope.Value, "only list[T](...) and the built-in functions can be called yet");
        if (scope.GameState.Functions.ContainsKey(function.Name)) return EvaluateScenarioCall(call, function.Name, scope);
        if (FormulaNames.ChanceFunctions.Contains(function.Name)) return EvaluateChance(call, function.Name, scope);
        if (function.Name == FormulaNames.HasAttributeFunction) return EvaluateHasAttribute(call, scope);
        if (function.Name == FormulaNames.FlattenFunction) return EvaluateFlatten(call, scope);
        bool hasKey = call.NamedArguments.ContainsKey(FormulaNames.KeyArgument);
        if (hasKey) return EvaluateChooser(call, function.Name, scope);

        List<Result> items = ReadItems(call.Arguments[0], scope);
        if (function.Name == FormulaNames.LengthFunction) return new NumberResult(items.Count);
        if (FormulaNames.NumberReducers.Contains(function.Name)) return new NumberResult(ReduceNumbers(function.Name, items));
        if (FormulaNames.BooleanReducers.Contains(function.Name)) return new BooleanResult(ReduceBooleans(function.Name, items));
        throw DescribeTypeCheckBug(call, scope.Value, $"{function.Name} is not a function that is supported yet");
    }

    // the function is read again for every call, the plain version: reading a few lines costs nothing next to a tick
    static Result EvaluateScenarioCall(CallNode call, string functionName, EvaluationScope scope)
    {
        List<string> readingProblems = [];
        ScenarioFunction? function = FunctionReader.ReadFunction(functionName, scope.GameState.Functions[functionName], readingProblems);
        if (function == null) throw DescribeTypeCheckBug(call, scope.Value, $"function {functionName} cannot be read");
        List<Result> arguments = [];
        foreach (SyntaxNode argument in call.Arguments)
        {
            arguments.Add(EvaluateNode(argument, scope));
        }
        string calledFrom = FormulaChance.DescribePlace(scope.CalledFrom, scope.Value.Path, call.Position, scope.Locals);
        return FunctionRunner.Run(function, arguments, scope.GameState, calledFrom);
    }

    // only what the holder itself carries counts, not what its template would give
    static Result EvaluateHasAttribute(CallNode call, EvaluationScope scope)
    {
        Result holder = EvaluateNode(call.Arguments[0], scope);
        string[] steps = ((TextNode)call.Arguments[1]).Text.Split('.');
        return new BooleanResult(scope.GameState.IsCarriedBy(holder, steps));
    }

    static Result EvaluateFlatten(CallNode call, EvaluationScope scope)
    {
        ListResult lists = ReadAsList(EvaluateNode(call.Arguments[0], scope));
        List<Result> items = [];
        foreach (Result inner in lists.Items)
        {
            items.AddRange(ReadAsList(inner).Items);
        }
        ListType innerType = (ListType)lists.Element;
        return new ListResult(innerType.Element, items);
    }

    // §2 Chance: total on every input. uniform(5, 5) is 5; reversed bounds give a rather than failing; randint includes
    // both ends; choice of an empty list gives its element type's default, and logs
    static Result EvaluateChance(CallNode call, string function, EvaluationScope scope)
    {
        string place = FormulaChance.DescribePlace(scope.CalledFrom, scope.Value.Path, call.Position, scope.Locals);
        double draw = FormulaChance.Draw(scope.GameState.Seed, scope.GameState.Turn, place);
        if (function == FormulaNames.RandomFunction) return new NumberResult(draw);
        if (function == FormulaNames.ChoiceFunction) return Choose(call, draw, scope);

        double low = ReadAsNumber(EvaluateNode(call.Arguments[0], scope));
        double high = ReadAsNumber(EvaluateNode(call.Arguments[1], scope));
        bool isReversed = low > high;
        if (isReversed) return new NumberResult(low);
        if (function == FormulaNames.UniformFunction) return new NumberResult(low + (high - low) * draw);
        if (function == FormulaNames.RandomIntegerFunction) return new NumberResult(low + Math.Floor(draw * (high - low + 1)));
        throw DescribeTypeCheckBug(call, scope.Value, $"{function} is a chance function with no evaluation yet");
    }

    // each item equally likely
    static Result Choose(CallNode call, double draw, EvaluationScope scope)
    {
        ListResult list = ReadAsList(EvaluateNode(call.Arguments[0], scope));
        bool isEmpty = list.Items.Count == 0;
        if (isEmpty)
        {
            PrintNotice(call, scope.Value, "choice of an empty list, so it gives the default");
            return FindDefault(list.Element);
        }
        int itemIndex = (int)Math.Floor(draw * list.Items.Count);
        return list.Items[itemIndex];
    }

    // §2: int(x) drops the fraction toward zero and round(x) rounds half to even, both as in Python. clamp with its
    // bounds reversed gives low rather than failing, as uniform does (§2 Chance)
    static Result EvaluateNumberFunction(CallNode call, string function, EvaluationScope scope)
    {
        List<double> figures = [];
        foreach (SyntaxNode argument in call.Arguments)
        {
            figures.Add(ReadAsNumber(EvaluateNode(argument, scope)));
        }

        double first = figures[0];
        if (function == FormulaNames.AbsoluteFunction) return new NumberResult(Math.Abs(first));
        if (function == FormulaNames.SignFunction) return new NumberResult(Math.Sign(first));
        if (function == FormulaNames.RoundFunction) return new NumberResult(Math.Round(first, MidpointRounding.ToEven));
        if (function == FormulaNames.IntegerFunction) return new NumberResult(Math.Truncate(first));
        if (function == FormulaNames.MinimumFunction) return new NumberResult(figures.Min());
        if (function == FormulaNames.MaximumFunction) return new NumberResult(figures.Max());
        if (function == FormulaNames.ClampFunction) return new NumberResult(Clamp(first, figures[1], figures[2]));
        throw DescribeTypeCheckBug(call, scope.Value, $"{function} is a number function with no evaluation yet");
    }

    static double Clamp(double figure, double low, double high)
    {
        bool isReversed = low > high;
        if (isReversed) return low;
        return Math.Clamp(figure, low, high);
    }

    // max(xs, key=lambda p: e): the item whose e is highest (min: lowest). a tie keeps the earliest item, which in a list
    // sorted by id is the lowest id (§2). an empty list gives its element type's default, and logs
    static Result EvaluateChooser(CallNode call, string chooser, EvaluationScope scope)
    {
        LambdaNode key = (LambdaNode)call.NamedArguments[FormulaNames.KeyArgument];
        ListResult list = ReadAsList(EvaluateNode(call.Arguments[0], scope));
        bool isEmpty = list.Items.Count == 0;
        if (isEmpty)
        {
            PrintNotice(call, scope.Value, $"{chooser} of an empty list, so it gives the default");
            return FindDefault(list.Element);
        }

        bool wantsHighest = chooser == FormulaNames.MaximumFunction;
        Result chosen = list.Items[0];
        double chosenFigure = ReadKey(key, chosen, scope);
        foreach (Result item in list.Items.Skip(1))
        {
            double figure = ReadKey(key, item, scope);
            bool isBetter = wantsHighest ? figure > chosenFigure : figure < chosenFigure;
            if (!isBetter) continue;
            chosen = item;
            chosenFigure = figure;
        }
        return chosen;
    }

    // the lambda's body, with its parameter holding the item
    static double ReadKey(LambdaNode key, Result item, EvaluationScope scope)
    {
        EvaluationScope inside = scope.WithLocal(key.ParameterName, item);
        return ReadAsNumber(EvaluateNode(key.Body, inside));
    }

    // list[T](), list[T]([a, b]) or list[T](e for x in xs): the list carries T, so it knows its default even when empty
    static Result EvaluateTypedList(CallNode call, EvaluationScope scope)
    {
        FormulaType? element = FormulaTypeChecker.ReadWrittenType(((IndexNode)call.Function).Index);
        if (element == null) throw DescribeTypeCheckBug(call, scope.Value, "the type in list[...] is not a type");
        bool isEmpty = call.Arguments.Count == 0;
        if (isEmpty) return new ListResult(element, []);

        SyntaxNode argument = call.Arguments[0];
        if (argument is ComprehensionNode comprehension) return new ListResult(element, EvaluateComprehension(comprehension, scope));
        if (argument is not ListNode)
        {
            Result copiedResult = EvaluateNode(argument, scope);
            ListResult copied = ReadAsList(copiedResult);
            return new ListResult(element, [.. copied.Items]);
        }
        List<Result> items = [];
        foreach (SyntaxNode item in ((ListNode)argument).Items)
        {
            items.Add(EvaluateNode(item, scope));
        }
        return new ListResult(element, items);
    }

    // the items a list or a comprehension gives, for len and the reducers
    static List<Result> ReadItems(SyntaxNode argument, EvaluationScope scope)
    {
        if (argument is ComprehensionNode comprehension) return EvaluateComprehension(comprehension, scope);
        Result list = EvaluateNode(argument, scope);
        return [.. ReadAsList(list).Items];
    }

    // e for x in xs if c: each item of xs in turn is the local name x, kept when c holds, and turned into e
    static List<Result> EvaluateComprehension(ComprehensionNode comprehension, EvaluationScope scope)
    {
        string itemName = comprehension.VariableNames[0];
        ListResult source = ReadAsList(EvaluateNode(comprehension.Source, scope));
        List<Result> built = [];
        foreach (Result item in source.Items)
        {
            EvaluationScope inside = scope.WithLocal(itemName, item);
            bool isKept = comprehension.Filter == null || ReadAsBoolean(EvaluateNode(comprehension.Filter, inside));
            if (!isKept) continue;
            built.Add(EvaluateNode(comprehension.Result, inside));
        }
        return built;
    }

    // §2: every reducer is defined on the empty list, so a formula written for conditions that never occur gives 0
    static double ReduceNumbers(string reducer, List<Result> items)
    {
        List<double> figures = [];
        foreach (Result item in items)
        {
            figures.Add(ReadAsNumber(item));
        }
        bool isEmpty = figures.Count == 0;
        if (isEmpty) return DefaultFigure;

        if (reducer == FormulaNames.MinimumFunction) return figures.Min();
        if (reducer == FormulaNames.MaximumFunction) return figures.Max();
        double total = AddUp(figures);
        if (reducer == FormulaNames.SumFunction) return total;
        if (reducer == FormulaNames.AverageFunction) return Divide(total, figures.Count);
        throw new InvalidOperationException($"{reducer} is a number reducer with no evaluation yet");
    }

    // saturated at every step, as every other sum is, so the total stays finite
    static double AddUp(List<double> figures)
    {
        double total = 0;
        foreach (double figure in figures)
        {
            total = Saturate(total + figure);
        }
        return total;
    }

    // any of nothing is False and all of nothing is True, as in Python
    static bool ReduceBooleans(string reducer, List<Result> items)
    {
        List<bool> truths = [];
        foreach (Result item in items)
        {
            truths.Add(ReadAsBoolean(item));
        }
        if (reducer == FormulaNames.AnyFunction) return truths.Contains(true);
        if (reducer == FormulaNames.AllFunction) return !truths.Contains(false);
        throw new InvalidOperationException($"{reducer} is a bool reducer with no evaluation yet");
    }

    // §2: an empty list gives its element type's default, and logs; past either end, the nearest item, and logs
    static Result EvaluateIndex(IndexNode index, EvaluationScope scope)
    {
        ListResult list = ReadAsList(EvaluateNode(index.Target, scope));
        double position = ReadAsNumber(EvaluateNode(index.Index, scope));
        bool isEmpty = list.Items.Count == 0;
        if (isEmpty)
        {
            PrintNotice(index, scope.Value, "indexes an empty list, so it gives the default");
            return FindDefault(list.Element);
        }
        int itemIndex = FindItemIndex(position, list.Items.Count, index, scope.Value);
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
        if (isOutOfRange) PrintNotice(index, value, FormattableString.Invariant($"index {position} is past the end of a list of {itemCount}, so it reads item {clamped}"));
        return (int)clamped;
    }

    // nowhere is an id naming no province (§3)
    public static Result FindDefault(FormulaType type)
    {
        if (type is IntegerType or FloatType) return new NumberResult(DefaultFigure);
        if (type is BooleanType) return new BooleanResult(false);
        if (type is TextType) return new TextResult("");
        if (type is ProvinceType) return new ProvinceResult(GameState.NowhereId);
        if (type is ActorType) return new ActorResult(GameState.NobodyTag);
        if (type is EntityType) return new EntityResult(GameState.NothingId);
        if (type is ListType list) return new ListResult(list.Element, []);
        throw new InvalidOperationException($"{type} has no default yet");
    }

    // a name, or names joined by dots: growth, prev.base, world.technology.tech, or a province: provinces.be_wlx.
    // tried as a path first, then as a step through a ref, in the same order as the type check
    static Result FindResult(SyntaxNode node, EvaluationScope scope)
    {
        if (node is NameNode local && scope.Locals.TryGetValue(local.Name, out Result? localResult)) return localResult;
        bool isProvincesRoot = node is NameNode { Name: GameState.ProvincesPathRoot };
        if (isProvincesRoot) return ListProvinces(scope.GameState);
        bool isActorsRoot = node is NameNode { Name: GameState.ActorsPathRoot };
        if (isActorsRoot) return ListActors(scope.GameState);
        bool isEntitiesRoot = node is NameNode { Name: GameState.EntitiesPathRoot };
        if (isEntitiesRoot) return ListEntities(scope.GameState);

        string? path = FormulaNames.FindPath(node, scope.Value);
        if (path != null)
        {
            string? provinceId = scope.GameState.FindProvinceId(path);
            if (provinceId != null) return new ProvinceResult(provinceId);
            string? actorTag = scope.GameState.FindActorTag(path);
            if (actorTag != null) return new ActorResult(actorTag);
            string? entityId = scope.GameState.FindEntityId(path);
            if (entityId != null) return new EntityResult(entityId);
            Value? found = scope.GameState.FindValue(path);
            if (found != null) return found.CalculatedValue;
        }

        FieldStep? field = FormulaNames.FindFieldStep(node, scope.GameState, scope.Value);
        if (field != null) return ReadField(field, scope);
        RefStep? step = FormulaNames.FindRefStep(node);
        if (step == null) throw DescribeTypeCheckBug(node, scope.Value, $"names nothing (looked for {path})");
        return StepThroughRef(step, scope);
    }

    // the root provinces: every province, sorted by id
    static ListResult ListProvinces(GameState gameState)
    {
        List<Result> provinces = [];
        foreach (string provinceId in gameState.ListProvinceIds())
        {
            provinces.Add(new ProvinceResult(provinceId));
        }
        return new ListResult(new ProvinceType(), provinces);
    }

    // the root actors: every actor, sorted by tag
    static ListResult ListActors(GameState gameState)
    {
        List<Result> actors = [];
        foreach (string actorTag in gameState.ListActorTags())
        {
            actors.Add(new ActorResult(actorTag));
        }
        return new ListResult(new ActorType(), actors);
    }

    // the root entities: every entity, sorted by id
    static ListResult ListEntities(GameState gameState)
    {
        List<Result> entities = [];
        foreach (string entityId in gameState.ListEntityIds())
        {
            entities.Add(new EntityResult(entityId));
        }
        return new ListResult(new EntityType(), entities);
    }

    // p.owner, e.owner, e.location: the engine's own fields
    static Result ReadField(FieldStep field, EvaluationScope scope)
    {
        Result holder = EvaluateNode(field.Holder, scope);
        if (holder is EntityResult entity && field.FieldName == FormulaNames.LocationField) return scope.GameState.FindEntityLocation(entity.EntityId);
        if (holder is EntityResult owned) return new ActorResult(scope.GameState.FindEntityOwner(owned.EntityId));
        string provinceId = ReadAsProvince(holder);
        return scope.GameState.FindProvinceOwner(provinceId);
    }

    // prev.base.institution_geography.neighbors: the province is only known now, and the value is read on it,
    // or on its template when it does not carry it (nowhere never does)
    static Result StepThroughRef(RefStep step, EvaluationScope scope)
    {
        Result holder = EvaluateNode(step.Holder, scope);
        Value? reached;
        if (holder is ActorResult actor) reached = scope.GameState.FindActorValue(actor.ActorTag, step.InstitutionName, step.ValueName);
        else if (holder is EntityResult entity) reached = scope.GameState.FindEntityValue(entity.EntityId, [step.InstitutionName, step.ValueName]);
        else reached = scope.GameState.FindProvinceValue(ReadAsProvince(holder), [step.InstitutionName, step.ValueName]);
        if (reached == null) throw DescribeTypeCheckBug(step.Holder, scope.Value, $"{holder} has no {step.InstitutionName}.{step.ValueName}, nor its template");
        return reached.CalculatedValue;
    }

    // @Province, @Actor: the holder the value sits on
    static Result FindNearestHolder(NearestHolderNode nearest, EvaluationScope scope)
    {
        Result? holder = FormulaNames.FindNearestHolder(nearest.HolderKind, scope.Value);
        if (holder == null) throw DescribeTypeCheckBug(nearest, scope.Value, $"{scope.Value.Path} does not sit on a {nearest.HolderKind}");
        return holder;
    }

    static Result EvaluateUnary(UnaryNode unary, EvaluationScope scope)
    {
        Result operand = EvaluateNode(unary.Operand, scope);
        bool isNot = unary.Operator == TokenKind.Not;
        if (isNot) return new BooleanResult(!ReadAsBoolean(operand));
        bool isMinus = unary.Operator == TokenKind.Minus;
        if (isMinus) return new NumberResult(-ReadAsNumber(operand));
        throw new InvalidOperationException($"{unary.Operator} is a unary operator with no evaluation yet");
    }

    static Result EvaluateBinary(BinaryNode binary, EvaluationScope scope)
    {
        bool isLogical = binary.Operator is TokenKind.And or TokenKind.Or;
        if (isLogical) return EvaluateLogical(binary, scope);
        return EvaluateArithmetic(binary, scope);
    }

    // both sides are always evaluated, unlike Python: the answer is the same, but a right side that falls back to a
    // default logs its notice even when the left side already decided (§2)
    static Result EvaluateLogical(BinaryNode binary, EvaluationScope scope)
    {
        Result left = EvaluateNode(binary.Left, scope);
        Result right = EvaluateNode(binary.Right, scope);
        bool leftIsTrue = ReadAsBoolean(left);
        bool rightIsTrue = ReadAsBoolean(right);

        if (binary.Operator == TokenKind.And) return new BooleanResult(leftIsTrue && rightIsTrue);
        if (binary.Operator == TokenKind.Or) return new BooleanResult(leftIsTrue || rightIsTrue);
        throw DescribeTypeCheckBug(binary, scope.Value, "this is not supported yet");
    }

    static Result EvaluateArithmetic(BinaryNode binary, EvaluationScope scope)
    {
        Result left = EvaluateNode(binary.Left, scope);
        Result right = EvaluateNode(binary.Right, scope);
        double leftFigure = ReadAsNumber(left);
        double rightFigure = ReadAsNumber(right);

        double answer = binary.Operator switch
        {
            TokenKind.Plus => Saturate(leftFigure + rightFigure),
            TokenKind.Minus => Saturate(leftFigure - rightFigure),
            TokenKind.Multiply => Saturate(leftFigure * rightFigure),
            TokenKind.Divide => Divide(leftFigure, rightFigure),
            TokenKind.FloorDivide => FloorDivide(leftFigure, rightFigure),
            TokenKind.Remainder => Remainder(leftFigure, rightFigure),
            TokenKind.Power => Power(leftFigure, rightFigure, binary, scope.Value),
            _ => throw DescribeTypeCheckBug(binary, scope.Value, "this is not supported yet"),
        };

        bool isDivision = binary.Operator is TokenKind.Divide or TokenKind.FloorDivide or TokenKind.Remainder;
        bool dividesByZero = isDivision && Math.Abs(rightFigure) < NearZero;
        if (dividesByZero) PrintNotice(binary, scope.Value, FormattableString.Invariant($"divides by zero, so it gives {answer}"));
        return new NumberResult(answer);
    }

    // a chain stops at the first pair that is false, as in Python: the operands after it are never evaluated
    static Result EvaluateComparison(ComparisonNode comparison, EvaluationScope scope)
    {
        Result left = EvaluateNode(comparison.Operands[0], scope);
        for (int index = 0; index < comparison.Operators.Count; index++)
        {
            Result right = EvaluateNode(comparison.Operands[index + 1], scope);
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
    static Result EvaluateConditional(ConditionalNode conditional, EvaluationScope scope)
    {
        Result condition = EvaluateNode(conditional.Condition, scope);
        bool conditionIsTrue = ReadAsBoolean(condition);
        SyntaxNode chosen = conditionIsTrue ? conditional.WhenTrue : conditional.WhenFalse;
        return EvaluateNode(chosen, scope);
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

    // §2: floors, as in Python, so -7 // 2 is -4; anything over nothing is 0. two ints give a whole figure,
    // so the result is still an int
    static double FloorDivide(double dividend, double divisor)
    {
        bool divisorIsZero = Math.Abs(divisor) < NearZero;
        if (divisorIsZero) return 0;
        return Saturate(Math.Floor(dividend / divisor));
    }

    // §2: the sign follows the divisor, as in Python (-7 % 3 is 2), so a == (a // b) * b + a % b holds.
    // modulo by nothing is 0, the limit as the divisor shrinks
    static double Remainder(double dividend, double divisor)
    {
        bool divisorIsZero = Math.Abs(divisor) < NearZero;
        if (divisorIsZero) return 0;
        double quotient = Math.Floor(dividend / divisor);
        return Saturate(dividend - divisor * quotient);
    }

    // the exponent is an int (the type check), so there is always a real answer. a negative one would turn an int
    // result into a fraction: it gives 0 and logs
    static double Power(double baseFigure, double exponent, BinaryNode power, Value value)
    {
        bool isNegativeExponent = exponent < 0;
        if (isNegativeExponent)
        {
            PrintNotice(power, value, FormattableString.Invariant($"{baseFigure} ** {exponent} has a negative exponent, so it gives {DefaultFigure}"));
            return DefaultFigure;
        }
        double raised = Math.Pow(baseFigure, exponent);
        return Saturate(raised);
    }

    // capping every step keeps figures finite, which the CalculatedValue setter requires
    static double Saturate(double figure)
    {
        return Math.Clamp(figure, -LargestFigure, LargestFigure);
    }

    // what the evaluator answered instead of failing (§2: where Python would raise, this language answers and logs)
    static void PrintNotice(SyntaxNode node, Value value, string notice)
    {
        NoticeLog.Write($"{value.Path}: \"{value.Formula}\" at {node.Position}: {notice}");
    }

    // returned rather than thrown here, so the caller's `throw` shows the compiler that the path ends
    static InvalidOperationException DescribeTypeCheckBug(SyntaxNode node, Value value, string reason)
    {
        return new InvalidOperationException($"{value.Path}: cannot evaluate \"{value.Formula}\" at {node.Position}: {reason}, yet it passed the type check");
    }
}
