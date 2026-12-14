// what a formula is type-checked in: the game it reads, the value it belongs to (where its names start from),
// and the local names a comprehension or a lambda brings, each with its type. FunctionLocalNames is every name the
// function being checked assigns or loops over anywhere in its body, and null outside a function
public record TypeScope(GameState GameState, Value Value, IReadOnlyDictionary<string, FormulaType> Locals, IReadOnlySet<string>? FunctionLocalNames = null)
{
    public TypeScope WithLocal(string name, FormulaType type)
    {
        Dictionary<string, FormulaType> locals = new(Locals) { [name] = type };
        return this with { Locals = locals };
    }
}

// what a formula is evaluated in: the previous game state it reads, the value it belongs to, and the local names,
// each with the result it holds at this point of the walk. CalledFrom is where the function running this formula was
// called from (FormulaChance.DescribePlace, chained through nested calls), and empty in a value's own formula
public record EvaluationScope(GameState GameState, Value Value, IReadOnlyDictionary<string, Result> Locals, string CalledFrom = "")
{
    public EvaluationScope WithLocal(string name, Result result)
    {
        Dictionary<string, Result> locals = new(Locals) { [name] = result };
        return this with { Locals = locals };
    }
}
