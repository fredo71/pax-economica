using System.Text.Json;

// runs one order of the player. everything is checked again here, since the game may have changed since the action was listed
public static class ActionRunner
{
    // the game with the action done, the one given staying as it was. null when the order is refused: the reasons are
    // logged and added to problems
    public static GameState? RunAction(GameState gameState, ActionOrder order, List<string> problems)
    {
        GameState? changedState = ApplyOrder(gameState, order, problems);
        bool isRefused = changedState == null;
        if (isRefused)
        {
            foreach (string problem in problems) NoticeLog.Write($"action {order.ActionId} on {order.Target} is refused: {problem}");
        }
        return changedState;
    }

    static GameState? ApplyOrder(GameState gameState, ActionOrder order, List<string> problems)
    {
        ScenarioAction? action = gameState.Actions.GetValueOrDefault(order.ActionId);
        if (action == null)
        {
            problems.Add($"there is no action called {order.ActionId}");
            return null;
        }
        Institution? institution = FindTarget(gameState, order, problems);
        if (institution == null) return null;
        List<ActionArgument>? arguments = ReadArguments(gameState, action, order, problems);
        if (arguments == null) return null;

        bool isAllowed = AreConditionsMet(gameState, action, order.Target, arguments, problems);
        if (!isAllowed) return null;
        Dictionary<string, Result>? newFigures = CalculateNewFigures(gameState, action, order.Target, institution, arguments, problems);
        if (newFigures == null) return null;
        return CopyWithFigures(gameState, order.Target, newFigures);
    }

    // null when nothing carries that institution, or its template does not list the action
    static Institution? FindTarget(GameState gameState, ActionOrder order, List<string> problems)
    {
        int lastDot = order.Target.LastIndexOf('.');
        bool hasHolder = lastDot > 0;
        string holderPath = hasHolder ? order.Target[..lastDot] : "";
        string institutionName = order.Target[(lastDot + 1)..];
        Institution? institution = gameState.FindInstitutions(holderPath)?.GetValueOrDefault(institutionName);
        if (institution == null)
        {
            problems.Add($"there is no {order.Target} in this game");
            return null;
        }

        bool isListed = gameState.Templates[institutionName].ActionIds.Contains(order.ActionId);
        if (isListed) return institution;
        problems.Add($"{institutionName} does not have the action {order.ActionId}");
        return null;
    }

    // null when an argument is missing, is one too many, is not of its parameter's type, or names something that does not exist
    static List<ActionArgument>? ReadArguments(GameState gameState, ScenarioAction action, ActionOrder order, List<string> problems)
    {
        foreach (string givenName in order.Arguments.Keys)
        {
            bool isParameter = action.Parameters.Any(parameter => parameter.Name == givenName);
            if (!isParameter) problems.Add($"{action.DisplayName} has no parameter called {givenName}");
        }

        List<ActionArgument> arguments = [];
        foreach (ActionParameter parameter in action.Parameters)
        {
            bool isGiven = order.Arguments.TryGetValue(parameter.Name, out Result? written);
            if (!isGiven)
            {
                problems.Add($"nothing was chosen for {parameter.Name}");
                continue;
            }
            Result? chosen = ConvertToParameterType(written!, parameter);
            bool isUsable = chosen != null && gameState.HasEveryReference(chosen);
            if (isUsable) arguments.Add(new ActionArgument(parameter, chosen!));
            else problems.Add($"what was chosen for {parameter.Name} is not a {parameter.Type} of this game");
        }
        bool hasProblems = problems.Count > 0;
        return hasProblems ? null : arguments;
    }

    static Result? ConvertToParameterType(Result written, ActionParameter parameter)
    {
        try
        {
            return StoredResults.ConvertToDeclaredType(written, parameter.Type, parameter.Name);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static bool AreConditionsMet(GameState gameState, ScenarioAction action, string institutionPath, List<ActionArgument> arguments, List<string> problems)
    {
        bool isPossible = ActionFormulas.IsConditionMet(action.Condition, institutionPath, gameState, [], problems);
        if (!isPossible) problems.Add($"{action.DisplayName} is not possible: \"{action.Condition}\" does not hold");

        bool areAllAllowed = true;
        foreach (ActionArgument argument in arguments)
        {
            ActionParameter parameter = argument.Parameter;
            bool isAllowed = ActionFormulas.IsConditionMet(parameter.Condition, institutionPath, gameState, [argument], problems);
            if (isAllowed) continue;
            areAllAllowed = false;
            problems.Add($"this {parameter.Name} cannot be chosen: \"{parameter.Condition}\" does not hold");
        }
        return isPossible && areAllAllowed;
    }

    // keyed by the name of the value each effect changes. all read the game as it was, so their order never matters.
    // null when one of them cannot be calculated
    static Dictionary<string, Result>? CalculateNewFigures(GameState gameState, ScenarioAction action, string institutionPath, Institution institution, List<ActionArgument> arguments, List<string> problems)
    {
        Dictionary<string, Result> newFigures = [];
        foreach (ActionEffect effect in action.Effects)
        {
            Value? changed = institution.Values.GetValueOrDefault(effect.ValueName);
            if (changed == null)
            {
                problems.Add($"{institutionPath} does not carry {effect.ValueName}, which {action.DisplayName} changes");
                continue;
            }
            Value formula = new(changed.DisplayName, changed.Type, effect.To, changed.CalculatedValue) { Path = changed.Path };
            Result? newFigure = ActionFormulas.Evaluate(formula, gameState, arguments, problems);
            if (newFigure != null) newFigures[effect.ValueName] = newFigure;
        }
        bool hasProblems = problems.Count > 0;
        return hasProblems ? null : newFigures;
    }

    static GameState CopyWithFigures(GameState gameState, string institutionPath, Dictionary<string, Result> newFigures)
    {
        GameState changedState = gameState.Copy();
        foreach ((string valueName, Result newFigure) in newFigures)
        {
            Value changed = changedState.FindValue($"{institutionPath}.{valueName}")!;
            changed.CalculatedValue = newFigure;
        }
        return changedState;
    }
}
