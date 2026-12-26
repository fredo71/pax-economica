// checks what a scenario's actions say when a game is created. what a formula reads is only checked when the action is
// listed or run, since @Entity, @Province and @Actor mean something only on a real institution
public static class ActionChecker
{
    // every problem of every action. empty when all are sound
    public static List<string> CheckActions(GameState gameState)
    {
        List<string> problems = [];
        foreach ((string actionId, ScenarioAction action) in gameState.Actions)
        {
            CheckParameters(actionId, action, problems);
            CheckEffectTypes(actionId, action, problems);
            CheckFormulasRead(actionId, action, problems);
        }
        foreach ((string institutionName, Institution template) in gameState.Templates)
        {
            CheckInstitutionActions(institutionName, template, gameState, problems);
        }
        return problems;
    }

    static void CheckParameters(string actionId, ScenarioAction action, List<string> problems)
    {
        HashSet<string> knownNames = [];
        foreach (ActionParameter parameter in action.Parameters)
        {
            string name = parameter.Name;
            bool isWritable = GameStateChecks.IsPathStep(name);
            if (!isWritable) problems.Add($"action {actionId}: the parameter \"{name}\" must be named with letters, digits and underscores only, starting with a letter");
            bool isTaken = name == ActionFormulas.PlayerName || FormulaNames.IsReservedName(name);
            if (isTaken) problems.Add($"action {actionId}: {name} already means something, so it cannot name a parameter");
            bool isNew = knownNames.Add(name);
            if (!isNew) problems.Add($"action {actionId}: two parameters are called {name}");
            FormulaType? type = FormulaTypeChecker.ReadDeclaredType(parameter.Type);
            if (type == null) problems.Add($"action {actionId}: the type of the parameter {name}, \"{parameter.Type}\", is not supported yet");
        }
    }

    static void CheckEffectTypes(string actionId, ScenarioAction action, List<string> problems)
    {
        foreach (ActionEffect effect in action.Effects)
        {
            bool isKnown = effect.EffectType == ActionEffect.ChangeValueType;
            if (!isKnown) problems.Add($"action {actionId}: \"{effect.EffectType}\" is not a type of effect");
        }
    }

    static void CheckFormulasRead(string actionId, ScenarioAction action, List<string> problems)
    {
        List<string> formulas = [action.Condition];
        foreach (ActionParameter parameter in action.Parameters) formulas.Add(parameter.Condition);
        foreach (ActionEffect effect in action.Effects) formulas.Add(effect.To);

        foreach (string formula in formulas)
        {
            List<string> readingProblems = [];
            SyntaxTreeBuilder.BuildTree(formula, readingProblems);
            foreach (string readingProblem in readingProblems) problems.Add($"action {actionId}: \"{formula}\" {readingProblem}");
        }
    }

    static void CheckInstitutionActions(string institutionName, Institution template, GameState gameState, List<string> problems)
    {
        foreach (string actionId in template.ActionIds)
        {
            ScenarioAction? action = gameState.Actions.GetValueOrDefault(actionId);
            if (action == null)
            {
                problems.Add($"{institutionName} lists the action {actionId}, which is not in the document's top-level Actions block");
                continue;
            }

            foreach (ActionParameter parameter in action.Parameters)
            {
                bool hidesValue = template.Values.ContainsKey(parameter.Name);
                if (hidesValue) problems.Add($"action {actionId}: the parameter {parameter.Name} has the name of a value of {institutionName}, so a formula could mean either");
            }
            foreach (ActionEffect effect in action.Effects)
            {
                Value? changed = template.Values.GetValueOrDefault(effect.ValueName);
                if (changed == null) problems.Add($"action {actionId}: {institutionName} has no value called {effect.ValueName}");
                else if (!changed.IsChangeable) problems.Add($"action {actionId}: {effect.ValueName} of {institutionName} is not of kind {Value.ChangeableKind}, so no action can change it");
            }
        }
    }
}
