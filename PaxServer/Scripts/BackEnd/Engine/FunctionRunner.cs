// runs a scenario function (engineSpec.md §2, Functions), its expressions evaluated by FormulaEvaluator. nothing it does
// reaches the game: its locals are its own, and a list is a value, so a list assigned to a second name is a copy
// (unlike Python) and appending to it can never change anything else. every statement run and every turn of a loop
// costs a step; going over the budget is not a failure: the function gives its result type's default, and logs
public static class FunctionRunner
{
    // each call from an expression gets its own budget: enough for a search over every province's neighbours
    public const int StepBudget = 100_000;

    // xs[i] = item further past the end than this is taken as a mistake, not a list to grow
    public const int MaximumPadding = 1_000;

    // how a statement or a block ended: carried up through the blocks until a loop or the function handles it
    enum Ending { Finished, Returned, Broke, Continued, OutOfSteps }

    // what every statement of one call runs against: the function, the previous game state it reads, and where it was
    // called from, so its draws of chance differ from one call to the next
    record FunctionCall(ScenarioFunction Function, GameState GameState, string CalledFrom);

    public static Result Run(ScenarioFunction function, IReadOnlyList<Result> arguments, GameState previousGameState, string calledFrom)
    {
        Dictionary<string, Result> locals = [];
        for (int index = 0; index < function.Parameters.Count; index++)
        {
            locals[function.Parameters[index].Name] = arguments[index];
        }

        FunctionCall call = new(function, previousGameState, calledFrom);
        int steps = 0;
        Result? returned = null;
        Ending ending = RunBlock(call, function.Body, locals, ref steps, ref returned);
        if (ending == Ending.Returned) return returned!;

        FormulaType resultType = FormulaTypeChecker.ReadWrittenType(function.ResultType)!;
        Result fallback = FormulaEvaluator.FindDefault(resultType);
        if (ending == Ending.OutOfSteps) NoticeLog.Write($"{FormulaNames.WriteFunctionPath(function.Name)}: went over its budget of {StepBudget} steps, so it gives the default of its result type");
        else throw new InvalidOperationException($"function {function.Name} ended without a return, yet it passed its check (its last statement is a return)");
        return fallback;
    }

    // a local first assigned inside the block is forgotten at its end, as the check assumed
    static Ending RunBlock(FunctionCall call, IReadOnlyList<Statement> statements, Dictionary<string, Result> locals, ref int steps, ref Result? returned)
    {
        HashSet<string> namesBefore = [.. locals.Keys];
        Ending ending = Ending.Finished;
        foreach (Statement statement in statements)
        {
            ending = RunStatement(call, statement, locals, ref steps, ref returned);
            if (ending != Ending.Finished) break;
        }
        foreach (string name in locals.Keys.Where(name => !namesBefore.Contains(name)).ToList())
        {
            locals.Remove(name);
        }
        return ending;
    }

    static Ending RunStatement(FunctionCall call, Statement statement, Dictionary<string, Result> locals, ref int steps, ref Result? returned)
    {
        steps++;
        if (steps > StepBudget) return Ending.OutOfSteps;

        if (statement is AssignStatement assign) locals[assign.Name] = Evaluate(call, assign.Value, assign.Source, locals);
        if (statement is AppendStatement append) Append(call, append, locals);
        if (statement is ItemAssignStatement itemAssign) AssignItem(call, itemAssign, locals, ref steps);
        if (statement is ReturnStatement returnStatement)
        {
            returned = Evaluate(call, returnStatement.Value, returnStatement.Source, locals);
            return Ending.Returned;
        }
        if (statement is ForStatement loop) return RunFor(call, loop, locals, ref steps, ref returned);
        if (statement is IfStatement choice) return RunIf(call, choice, locals, ref steps, ref returned);
        if (statement is BreakStatement) return Ending.Broke;
        if (statement is ContinueStatement) return Ending.Continued;
        return Ending.Finished;
    }

    static void Append(FunctionCall call, AppendStatement append, Dictionary<string, Result> locals)
    {
        ListResult list = (ListResult)locals[append.ListName];
        Result item = Evaluate(call, append.Item, append.Source, locals);
        locals[append.ListName] = new ListResult(list.Element, [.. list.Items, item]);
    }

    // a negative index counts from the end, as in Python. past the end, the list is padded with its element type's
    // default up to the index, each default costing a step so a loop cannot grow a list past the budget; past the
    // start, or more than MaximumPadding past the end, nothing changes. every index out of range logs
    static void AssignItem(FunctionCall call, ItemAssignStatement itemAssign, Dictionary<string, Result> locals, ref int steps)
    {
        ListResult list = (ListResult)locals[itemAssign.ListName];
        double position = ((NumberResult)Evaluate(call, itemAssign.Index, itemAssign.Source, locals)).Figure;
        Result item = Evaluate(call, itemAssign.Value, itemAssign.Source, locals);
        int count = list.Items.Count;
        double fromStart = position < 0 ? position + count : position;
        string written = FormattableString.Invariant($"{itemAssign.ListName}[{position}]");
        string notice = $"{FormulaNames.WriteStatementPath(call.Function.Name, itemAssign.Source)}: \"{itemAssign.Source.Text}\": {written} is out of range for a list of {count}";

        bool isBeforeStart = fromStart < 0;
        double padding = fromStart - count;
        bool isTooFarPastEnd = padding > MaximumPadding;
        if (isBeforeStart || isTooFarPastEnd)
        {
            NoticeLog.Write($"{notice}, so nothing is changed");
            return;
        }

        List<Result> items = [.. list.Items];
        int itemIndex = (int)fromStart;
        bool isPastEnd = itemIndex >= count;
        if (isPastEnd)
        {
            Result filler = FormulaEvaluator.FindDefault(list.Element);
            int fillerCount = itemIndex - count;
            items.AddRange(Enumerable.Repeat(filler, fillerCount));
            items.Add(item);
            steps += fillerCount;
            string padded = fillerCount == 0 ? "the item is added at the end" : $"{fillerCount} defaults are added before the item";
            NoticeLog.Write($"{notice}, so {padded}");
        }
        else items[itemIndex] = item;
        locals[itemAssign.ListName] = new ListResult(list.Element, items);
    }

    // range is never built as a list, so range(10**12) costs only the steps it actually runs
    static Ending RunFor(FunctionCall call, ForStatement loop, Dictionary<string, Result> locals, ref int steps, ref Result? returned)
    {
        IEnumerable<Result> items = ReadLoopItems(call, loop, locals);
        Ending ending = Ending.Finished;
        foreach (Result item in items)
        {
            steps++;
            if (steps > StepBudget)
            {
                ending = Ending.OutOfSteps;
                break;
            }
            locals[loop.VariableName] = item;
            Ending bodyEnding = RunBlock(call, loop.Body, locals, ref steps, ref returned);
            if (bodyEnding == Ending.Broke) break;
            if (bodyEnding is Ending.Returned or Ending.OutOfSteps)
            {
                ending = bodyEnding;
                break;
            }
        }
        locals.Remove(loop.VariableName);
        return ending;
    }

    // the list is read once, when the loop starts, so appending to it inside the loop cannot make the loop longer
    static IEnumerable<Result> ReadLoopItems(FunctionCall call, ForStatement loop, Dictionary<string, Result> locals)
    {
        if (loop.Items is CallNode { Function: NameNode { Name: FormulaNames.RangeFunction } } range)
        {
            List<double> bounds = [];
            foreach (SyntaxNode bound in range.Arguments)
            {
                bounds.Add(((NumberResult)Evaluate(call, bound, loop.Source, locals)).Figure);
            }
            double start = bounds.Count == 2 ? bounds[0] : 0;
            double stop = bounds[^1];
            return CountFrom(start, stop);
        }
        ListResult list = (ListResult)Evaluate(call, loop.Items, loop.Source, locals);
        return [.. list.Items];
    }

    static IEnumerable<Result> CountFrom(double start, double stop)
    {
        for (double figure = start; figure < stop; figure++)
        {
            yield return new NumberResult(figure);
        }
    }

    // the first branch whose condition holds, or the else
    static Ending RunIf(FunctionCall call, IfStatement choice, Dictionary<string, Result> locals, ref int steps, ref Result? returned)
    {
        foreach (IfBranch branch in choice.Branches)
        {
            bool isChosen = branch.Condition == null || ((BooleanResult)Evaluate(call, branch.Condition, choice.Source, locals)).IsTrue;
            if (isChosen) return RunBlock(call, branch.Body, locals, ref steps, ref returned);
        }
        return Ending.Finished;
    }

    static Result Evaluate(FunctionCall call, SyntaxNode expression, SourceLine source, Dictionary<string, Result> locals)
    {
        Value statement = FormulaNames.CreateStatementValue(call.Function.Name, source);
        EvaluationScope scope = new(call.GameState, statement, locals, call.CalledFrom);
        return FormulaEvaluator.EvaluateNode(expression, scope);
    }
}
