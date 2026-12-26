// evaluates an action's formulas: its condition, its parameters' conditions, and what its effects write. each is a value
// sitting on the institution acted on, so its names start from there as any formula's do
public static class ActionFormulas
{
    // the nation being played, as an action's formulas call it
    public const string PlayerName = "player";

    const string ConditionType = "bool";
    const string ConditionName = "condition";

    // a condition that fails its type check does not hold, and the reasons are added to problems
    public static bool IsConditionMet(string condition, string institutionPath, GameState gameState, List<ActionArgument> arguments, List<string> problems)
    {
        Value formula = new(ConditionName, ConditionType, condition, new BooleanResult(false)) { Path = $"{institutionPath}.{ConditionName}" };
        Result? answer = Evaluate(formula, gameState, arguments, problems);
        return answer is BooleanResult { IsTrue: true };
    }

    // null when the formula fails its type check: the reasons are added to problems
    public static Result? Evaluate(Value formula, GameState gameState, List<ActionArgument> arguments, List<string> problems)
    {
        TypeScope typeScope = new(gameState, formula, new Dictionary<string, FormulaType>());
        typeScope = typeScope.WithLocal(PlayerName, new ActorType());
        EvaluationScope evaluationScope = new(gameState, formula, new Dictionary<string, Result>());
        evaluationScope = evaluationScope.WithLocal(PlayerName, new ActorResult(gameState.Player));
        foreach (ActionArgument argument in arguments)
        {
            FormulaType argumentType = FormulaTypeChecker.ReadDeclaredType(argument.Parameter.Type)!;
            typeScope = typeScope.WithLocal(argument.Parameter.Name, argumentType);
            evaluationScope = evaluationScope.WithLocal(argument.Parameter.Name, argument.Chosen);
        }

        List<string> typeProblems = FormulaTypeChecker.CheckFormula(typeScope);
        problems.AddRange(typeProblems);
        bool isSound = typeProblems.Count == 0;
        return isSound ? FormulaEvaluator.Evaluate(evaluationScope) : null;
    }
}

// what was chosen for one parameter, already of its type
public record ActionArgument(ActionParameter Parameter, Result Chosen);
