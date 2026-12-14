// type-checks the scenario's functions when a game is created (engineSpec.md §2, Functions). every expression in a
// statement is checked by FormulaTypeChecker, in a scope holding the parameters and the locals assigned so far.
// a local keeps the type of its first assignment, and lives only in the block it was first assigned in (unlike Python),
// so it can never be read before it is set. a function may call another, but never itself, even through others
public static class FunctionChecker
{
    // what every statement of one function is checked against: the function, the game it reads, its result's type, and
    // every name it assigns or loops over anywhere
    record FunctionContext(ScenarioFunction Function, GameState GameState, FormulaType? ResultType, IReadOnlySet<string> LocalNames);

    // where a block sits: how many loops it is inside, and which names hold a list Python would share with someone
    // else (a parameter's, or a loop's item). such a list is never changed or returned bare, since Python would change
    // or hand out the original and this language a copy: refusing it keeps every accepted function Python's answer
    record BlockContext(int LoopDepth, IReadOnlySet<string> SharedLists);

    // every problem of every function, reading, types and recursion. empty when all are sound
    public static List<string> CheckFunctions(GameState gameState)
    {
        List<string> problems = [];
        Dictionary<string, ScenarioFunction> functions = [];
        foreach ((string functionName, List<string> sourceLines) in gameState.Functions)
        {
            if (FormulaNames.IsReservedName(functionName)) problems.Add($"{FormulaNames.WriteFunctionPath(functionName)}: the name already means something");
            ScenarioFunction? function = FunctionReader.ReadFunction(functionName, sourceLines, problems);
            if (function == null) continue;
            functions[functionName] = function;
            CheckFunction(function, gameState, problems);
        }
        CheckNoRecursion(functions, problems);
        return problems;
    }

    static void CheckFunction(ScenarioFunction function, GameState gameState, List<string> problems)
    {
        Dictionary<string, FormulaType> locals = [];
        HashSet<string> sharedLists = [];
        foreach (FunctionParameter parameter in function.Parameters)
        {
            FormulaType? parameterType = FormulaTypeChecker.ReadWrittenType(parameter.Type);
            if (parameterType == null) problems.Add($"{FormulaNames.WriteFunctionPath(function.Name)}: the type of {parameter.Name} is not a type that is supported yet");
            if (FormulaNames.IsReservedName(parameter.Name)) problems.Add($"{FormulaNames.WriteFunctionPath(function.Name)}: {parameter.Name} already means something, so it cannot name a parameter");
            if (locals.ContainsKey(parameter.Name)) problems.Add($"{FormulaNames.WriteFunctionPath(function.Name)}: two parameters are called {parameter.Name}");
            if (parameterType != null) locals[parameter.Name] = parameterType;
            if (parameterType is ListType) sharedLists.Add(parameter.Name);
        }

        FormulaType? resultType = FormulaTypeChecker.ReadWrittenType(function.ResultType);
        if (resultType == null) problems.Add($"{FormulaNames.WriteFunctionPath(function.Name)}: the result's type is not a type that is supported yet");
        HashSet<string> localNames = [];
        AddAssignedNames(function.Body, localNames);
        FunctionContext context = new(function, gameState, resultType, localNames);
        const int OutsideAnyLoop = 0;
        BlockContext body = new(OutsideAnyLoop, sharedLists);
        CheckBlock(context, function.Body, locals, body, problems);

        bool endsWithReturn = function.Body.Count > 0 && function.Body[^1] is ReturnStatement;
        if (!endsWithReturn) problems.Add($"{FormulaNames.WriteFunctionPath(function.Name)}: its last statement must be a return, so no path can end without an answer");
    }

    // every name the body assigns or loops over, in any block: one of them that cannot be read is out of reach,
    // not unknown
    static void AddAssignedNames(IReadOnlyList<Statement> statements, HashSet<string> assigned)
    {
        foreach (Statement statement in statements)
        {
            if (statement is AssignStatement assign) assigned.Add(assign.Name);
            if (statement is ForStatement loop)
            {
                assigned.Add(loop.VariableName);
                AddAssignedNames(loop.Body, assigned);
            }
            if (statement is IfStatement choice)
            {
                foreach (IfBranch branch in choice.Branches) AddAssignedNames(branch.Body, assigned);
            }
        }
    }

    // the block sees the locals around it, and any it adds are forgotten at its end
    static void CheckBlock(FunctionContext context, IReadOnlyList<Statement> statements, Dictionary<string, FormulaType> outerLocals, BlockContext block, List<string> problems)
    {
        Dictionary<string, FormulaType> locals = new(outerLocals);
        foreach (Statement statement in statements)
        {
            CheckStatement(context, statement, locals, block, problems);
        }
    }

    static void CheckStatement(FunctionContext context, Statement statement, Dictionary<string, FormulaType> locals, BlockContext block, List<string> problems)
    {
        if (statement is AssignStatement assign) CheckAssign(context, assign, locals, problems);
        else if (statement is ItemAssignStatement itemAssign) CheckListChange(context, itemAssign.ListName, itemAssign.Value, itemAssign.Index, itemAssign.Source, locals, block.SharedLists, problems);
        else if (statement is AppendStatement append) CheckListChange(context, append.ListName, append.Item, null, append.Source, locals, block.SharedLists, problems);
        else if (statement is ReturnStatement returned) CheckReturn(context, returned, locals, block.SharedLists, problems);
        else if (statement is ForStatement loop) CheckFor(context, loop, locals, block, problems);
        else if (statement is IfStatement choice) CheckIf(context, choice, locals, block, problems);
        else if (block.LoopDepth == 0) AddProblem(context, statement.Source, problems, "break and continue are only written inside a for loop");
    }

    // the first assignment sets the local's type, written (x: float = 0) or seen from the value (x = 0 is an int)
    static void CheckAssign(FunctionContext context, AssignStatement assign, Dictionary<string, FormulaType> locals, List<string> problems)
    {
        FormulaType? valueType = FindExpressionType(context, assign.Value, assign.Source, locals, problems);
        // the local still takes its type below, so the lines after it are checked as written
        bool isListNamedTwice = valueType is ListType && assign.Value is not CallNode;
        if (isListNamedTwice) AddProblem(context, assign.Source, problems, $"{assign.Name} would be a second name for a list that already exists, which Python shares and this language copies: to copy it openly, write {assign.Name} = list[T](that list), T being the type of its items");
        bool isKnown = locals.TryGetValue(assign.Name, out FormulaType? knownType);
        if (assign.DeclaredType != null)
        {
            FormulaType? declared = FormulaTypeChecker.ReadWrittenType(assign.DeclaredType);
            if (declared == null)
            {
                AddProblem(context, assign.Source, problems, "this is not a type that is supported yet");
                return;
            }
            if (isKnown && knownType != declared)
            {
                AddProblem(context, assign.Source, problems, $"{assign.Name} is already {FormulaTypeChecker.Describe(knownType)}, and keeps that type");
                return;
            }
            CheckFits(context, valueType, declared, assign.Name, assign.Source, problems);
            locals[assign.Name] = declared;
            return;
        }

        if (isKnown)
        {
            CheckFits(context, valueType, knownType!, assign.Name, assign.Source, problems);
            return;
        }
        if (FormulaNames.IsReservedName(assign.Name))
        {
            AddProblem(context, assign.Source, problems, $"{assign.Name} already means something, so it cannot name a local");
            return;
        }
        if (valueType != null) locals[assign.Name] = valueType;
    }

    // name.append(item), or name[index] = value when index is given: the local must be a list, and the item of its type
    static void CheckListChange(FunctionContext context, string listName, SyntaxNode item, SyntaxNode? index, SourceLine source, Dictionary<string, FormulaType> locals, IReadOnlySet<string> sharedLists, List<string> problems)
    {
        bool isLocalList = locals.TryGetValue(listName, out FormulaType? listType) && listType is ListType;
        if (!isLocalList)
        {
            AddProblem(context, source, problems, $"{listName} is not a local list, so it cannot be changed");
            return;
        }
        if (sharedLists.Contains(listName)) AddProblem(context, source, problems, $"{listName} holds a list Python would share with the caller or the loop's list, and change there too: copy it into a new local first, with list[T]({listName}), and change the copy");
        ListType list = (ListType)listType!;
        if (index != null)
        {
            FormulaType? indexType = FindExpressionType(context, index, source, locals, problems);
            bool isWrongIndex = indexType != null && indexType is not IntegerType;
            if (isWrongIndex) AddProblem(context, source, problems, "an index must be an int");
        }
        FormulaType? itemType = FindExpressionType(context, item, source, locals, problems);
        bool isListNamedTwice = itemType is ListType && item is not CallNode;
        if (isListNamedTwice) AddProblem(context, source, problems, $"a list put into {listName} would also stay under its own name, which Python shares and this language copies: to copy it openly, write list[T](that list), T being the type of its items");
        CheckFits(context, itemType, list.Element, $"an item of {listName}", source, problems);
    }

    static void CheckReturn(FunctionContext context, ReturnStatement returned, Dictionary<string, FormulaType> locals, IReadOnlySet<string> sharedLists, List<string> problems)
    {
        FormulaType? valueType = FindExpressionType(context, returned.Value, returned.Source, locals, problems);
        bool returnsSharedList = returned.Value is NameNode name && sharedLists.Contains(name.Name);
        if (returnsSharedList) AddProblem(context, returned.Source, problems, "this list is shared with the caller or the loop's list in Python, so the caller would receive the original: return a copy, with list[T](...) around it");
        if (context.ResultType != null) CheckFits(context, valueType, context.ResultType, "the result", returned.Source, problems);
    }

    // for x in xs gives x each item's type; for i in range(n) or range(a, b) gives i an int
    static void CheckFor(FunctionContext context, ForStatement loop, Dictionary<string, FormulaType> locals, BlockContext block, List<string> problems)
    {
        FormulaType? itemType = FindLoopItemType(context, loop, locals, problems);
        if (FormulaNames.IsReservedName(loop.VariableName)) AddProblem(context, loop.Source, problems, $"{loop.VariableName} already means something, so it cannot name each item");
        if (locals.ContainsKey(loop.VariableName)) AddProblem(context, loop.Source, problems, $"{loop.VariableName} is already a local, so it cannot also name each item");

        Dictionary<string, FormulaType> inside = new(locals);
        if (itemType != null) inside[loop.VariableName] = itemType;
        HashSet<string> sharedInside = [.. block.SharedLists];
        if (itemType is ListType) sharedInside.Add(loop.VariableName);
        BlockContext loopBody = new(block.LoopDepth + 1, sharedInside);
        CheckBlock(context, loop.Body, inside, loopBody, problems);
    }

    static FormulaType? FindLoopItemType(FunctionContext context, ForStatement loop, Dictionary<string, FormulaType> locals, List<string> problems)
    {
        if (loop.Items is CallNode { Function: NameNode { Name: FormulaNames.RangeFunction } } range)
        {
            bool hasOneOrTwoBounds = range.Arguments.Count is 1 or 2;
            if (!hasOneOrTwoBounds)
            {
                AddProblem(context, loop.Source, problems, "range takes one int, or two: range(n), range(a, b)");
                return null;
            }
            foreach (SyntaxNode bound in range.Arguments)
            {
                FormulaType? boundType = FindExpressionType(context, bound, loop.Source, locals, problems);
                bool isWrongBound = boundType != null && boundType is not IntegerType;
                if (isWrongBound) AddProblem(context, loop.Source, problems, "a bound of range must be an int");
            }
            return new IntegerType();
        }

        FormulaType? itemsType = FindExpressionType(context, loop.Items, loop.Source, locals, problems);
        if (itemsType == null) return null;
        if (itemsType is ListType list) return list.Element;
        AddProblem(context, loop.Source, problems, $"for ... in needs a list or range(n), found {FormulaTypeChecker.Describe(itemsType)}");
        return null;
    }

    static void CheckIf(FunctionContext context, IfStatement choice, Dictionary<string, FormulaType> locals, BlockContext block, List<string> problems)
    {
        foreach (IfBranch branch in choice.Branches)
        {
            if (branch.Condition != null)
            {
                FormulaType? conditionType = FindExpressionType(context, branch.Condition, choice.Source, locals, problems);
                bool isWrongCondition = conditionType != null && conditionType is not BooleanType;
                if (isWrongCondition) AddProblem(context, choice.Source, problems, $"a condition must be a bool, found {FormulaTypeChecker.Describe(conditionType)}");
            }
            CheckBlock(context, branch.Body, locals, block, problems);
        }
    }

    // the expression's type in a scope holding the locals; its problems name the function and the line
    static FormulaType? FindExpressionType(FunctionContext context, SyntaxNode expression, SourceLine source, Dictionary<string, FormulaType> locals, List<string> problems)
    {
        Value statement = FormulaNames.CreateStatementValue(context.Function.Name, source);
        TypeScope scope = new(context.GameState, statement, locals, context.LocalNames);
        return FormulaTypeChecker.FindNodeType(expression, scope, problems);
    }

    static void CheckFits(FunctionContext context, FormulaType? found, FormulaType expected, string what, SourceLine source, List<string> problems)
    {
        bool isWrongType = found != null && !FormulaTypeChecker.IsAssignable(found, expected);
        if (isWrongType) AddProblem(context, source, problems, $"{what} must be {FormulaTypeChecker.Describe(expected)}, found {FormulaTypeChecker.Describe(found)}");
    }

    // a function calling itself, directly or through others, would never be sure to end
    static void CheckNoRecursion(Dictionary<string, ScenarioFunction> functions, List<string> problems)
    {
        Dictionary<string, HashSet<string>> calls = [];
        foreach ((string functionName, ScenarioFunction function) in functions)
        {
            HashSet<string> called = [];
            AddCalledFunctions(function.Body, functions.Keys, called);
            calls[functionName] = called;
        }

        foreach (string functionName in functions.Keys.Order(StringComparer.Ordinal))
        {
            bool callsItself = CanReach(functionName, functionName, calls, []);
            if (callsItself) problems.Add($"{FormulaNames.WriteFunctionPath(functionName)}: calls itself, directly or through other functions: recursion is not allowed");
        }
    }

    static bool CanReach(string from, string target, Dictionary<string, HashSet<string>> calls, HashSet<string> visited)
    {
        foreach (string called in calls[from])
        {
            if (called == target) return true;
            bool isNew = visited.Add(called);
            if (isNew && CanReach(called, target, calls, visited)) return true;
        }
        return false;
    }

    static void AddCalledFunctions(IReadOnlyList<Statement> statements, ICollection<string> functionNames, HashSet<string> called)
    {
        foreach (Statement statement in statements)
        {
            if (statement is AssignStatement assign) AddCalledFunctions(assign.Value, functionNames, called);
            if (statement is ItemAssignStatement itemAssign)
            {
                AddCalledFunctions(itemAssign.Index, functionNames, called);
                AddCalledFunctions(itemAssign.Value, functionNames, called);
            }
            if (statement is AppendStatement append) AddCalledFunctions(append.Item, functionNames, called);
            if (statement is ReturnStatement returned) AddCalledFunctions(returned.Value, functionNames, called);
            if (statement is ForStatement loop)
            {
                AddCalledFunctions(loop.Items, functionNames, called);
                AddCalledFunctions(loop.Body, functionNames, called);
            }
            if (statement is IfStatement choice)
            {
                foreach (IfBranch branch in choice.Branches)
                {
                    if (branch.Condition != null) AddCalledFunctions(branch.Condition, functionNames, called);
                    AddCalledFunctions(branch.Body, functionNames, called);
                }
            }
        }
    }

    // every node that can hold another is walked, so a call nested anywhere is found
    static void AddCalledFunctions(SyntaxNode? node, ICollection<string> functionNames, HashSet<string> called)
    {
        if (node == null) return;
        if (node is CallNode call)
        {
            if (call.Function is NameNode function && functionNames.Contains(function.Name)) called.Add(function.Name);
            AddCalledFunctions(call.Function, functionNames, called);
            foreach (SyntaxNode argument in call.Arguments) AddCalledFunctions(argument, functionNames, called);
            foreach (SyntaxNode argument in call.NamedArguments.Values) AddCalledFunctions(argument, functionNames, called);
        }
        if (node is UnaryNode unary) AddCalledFunctions(unary.Operand, functionNames, called);
        if (node is BinaryNode binary)
        {
            AddCalledFunctions(binary.Left, functionNames, called);
            AddCalledFunctions(binary.Right, functionNames, called);
        }
        if (node is ComparisonNode comparison) foreach (SyntaxNode operand in comparison.Operands) AddCalledFunctions(operand, functionNames, called);
        if (node is ConditionalNode conditional)
        {
            AddCalledFunctions(conditional.WhenTrue, functionNames, called);
            AddCalledFunctions(conditional.Condition, functionNames, called);
            AddCalledFunctions(conditional.WhenFalse, functionNames, called);
        }
        if (node is IndexNode index)
        {
            AddCalledFunctions(index.Target, functionNames, called);
            AddCalledFunctions(index.Index, functionNames, called);
        }
        if (node is MemberNode member) AddCalledFunctions(member.Target, functionNames, called);
        if (node is ListNode list) foreach (SyntaxNode item in list.Items) AddCalledFunctions(item, functionNames, called);
        if (node is ComprehensionNode comprehension)
        {
            AddCalledFunctions(comprehension.Result, functionNames, called);
            AddCalledFunctions(comprehension.Source, functionNames, called);
            AddCalledFunctions(comprehension.Filter, functionNames, called);
        }
        if (node is LambdaNode lambda) AddCalledFunctions(lambda.Body, functionNames, called);
    }

    static void AddProblem(FunctionContext context, SourceLine source, List<string> problems, string reason)
    {
        problems.Add($"{FormulaNames.WriteStatementPath(context.Function.Name, source)}: \"{source.Text}\": {reason}");
    }
}
