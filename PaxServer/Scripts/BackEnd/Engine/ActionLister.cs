// an action the player can do now. Target is the institution's path, which the order sends back with Id
public record ActionView(string Id, string Target, string DisplayName, string Description, List<ParameterView> Parameters);

// Choices is every province, nation or entity that may be chosen, and null for a type that is not one of those three:
// what is given for it is only checked when the action is run
public record ParameterView(string Name, string Type, List<Result>? Choices);

public static class ActionLister
{
    // holderPath is a province's, a nation's, an entity's or the world's ("actors.fra.entities.army_1"). an action whose
    // condition does not hold is left out. null when nothing in the game has that path
    public static List<ActionView>? ListActions(GameState gameState, string holderPath)
    {
        Dictionary<string, Institution>? institutions = gameState.FindInstitutions(holderPath);
        if (institutions == null) return null;

        List<ActionView> views = [];
        foreach (string institutionName in institutions.Keys)
        {
            string institutionPath = $"{holderPath}.{institutionName}";
            foreach (string actionId in gameState.Templates[institutionName].ActionIds)
            {
                ActionView? view = BuildView(actionId, institutionPath, gameState);
                if (view != null) views.Add(view);
            }
        }
        return views;
    }

    // null when the action's condition does not hold
    static ActionView? BuildView(string actionId, string institutionPath, GameState gameState)
    {
        ScenarioAction action = gameState.Actions[actionId];
        List<string> problems = [];
        bool isPossible = ActionFormulas.IsConditionMet(action.Condition, institutionPath, gameState, [], problems);
        LogProblems(actionId, problems);
        if (!isPossible) return null;

        List<ParameterView> parameters = [];
        foreach (ActionParameter parameter in action.Parameters)
        {
            List<string> parameterProblems = [];
            List<Result>? choices = ListChoices(parameter, institutionPath, gameState, parameterProblems);
            LogProblems(actionId, parameterProblems);
            parameters.Add(new ParameterView(parameter.Name, parameter.Type, choices));
        }
        return new ActionView(actionId, institutionPath, action.DisplayName, action.Description, parameters);
    }

    static List<Result>? ListChoices(ActionParameter parameter, string institutionPath, GameState gameState, List<string> problems)
    {
        List<Result>? candidates = ListCandidates(parameter, gameState);
        if (candidates == null) return null;

        List<Result> choices = [];
        foreach (Result candidate in candidates)
        {
            ActionArgument argument = new(parameter, candidate);
            bool isAllowed = ActionFormulas.IsConditionMet(parameter.Condition, institutionPath, gameState, [argument], problems);
            if (isAllowed) choices.Add(candidate);
            // a type check fails the same way for every candidate
            bool isBroken = problems.Count > 0;
            if (isBroken) break;
        }
        return choices;
    }

    static List<Result>? ListCandidates(ActionParameter parameter, GameState gameState)
    {
        FormulaType? type = FormulaTypeChecker.ReadDeclaredType(parameter.Type);
        if (type is ProvinceType) return [.. gameState.ListProvinceIds().Select(provinceId => new ProvinceResult(provinceId))];
        if (type is ActorType) return [.. gameState.ListActorTags().Select(actorTag => new ActorResult(actorTag))];
        if (type is EntityType) return [.. gameState.ListEntityIds().Select(entityId => new EntityResult(entityId))];
        return null;
    }

    static void LogProblems(string actionId, List<string> problems)
    {
        foreach (string problem in problems) NoticeLog.Write($"action {actionId}: {problem}");
    }
}
