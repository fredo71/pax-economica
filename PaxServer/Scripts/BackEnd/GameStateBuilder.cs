using System.Text.Json;

public static class GameStateBuilder
{
    // relative to the folder the server runs from (the project folder under dotnet run)
    const string SampleGameStatePath = "wwwroot/europe.json";
    const string MapFilePath = "wwwroot/provinces.geojson";

    public static GameState Build()
    {
        return Build(SampleGameStatePath, MapFilePath);
    }

    // throws if a file is missing or not valid JSON, the provinces do not match the map, or a function, a formula
    // or an action fails its check: there is nothing to play without it. the tests load their own documents through it
    public static GameState Build(string gameStatePath, string mapPath)
    {
        string gameStateJson = File.ReadAllText(gameStatePath);
        GameState? gameState = JsonSerializer.Deserialize<GameState>(gameStateJson, GameState.WebNames);
        if (gameState == null) throw new InvalidDataException($"{gameStatePath} holds null, not a game state");
        ConfirmOutlinesMatch(gameState, gameStatePath, mapPath);
        ConfirmFunctions(gameState, gameStatePath);
        ConfirmFormulaTypes(gameState, gameStatePath);
        ConfirmEntityTemplates(gameState, gameStatePath);
        ConfirmActions(gameState, gameStatePath);
        return gameState;
    }

    // before the formulas, which may call them: throws listing every problem of every function
    static void ConfirmFunctions(GameState gameState, string gameStatePath)
    {
        List<string> problems = FunctionChecker.CheckFunctions(gameState);
        bool hasProblems = problems.Count > 0;
        if (hasProblems) throw new InvalidDataException($"{gameStatePath} has functions that fail their check:\n{string.Join("\n", problems)}");
    }

    // throws listing every problem of every formula, so they can all be fixed in one go
    static void ConfirmFormulaTypes(GameState gameState, string gameStatePath)
    {
        List<string> problems = [];
        foreach (Value value in gameState.GetValues())
        {
            List<string> formulaProblems = FormulaTypeChecker.CheckFormula(value, gameState);
            problems.AddRange(formulaProblems);
        }

        bool hasProblems = problems.Count > 0;
        if (hasProblems) throw new InvalidDataException($"{gameStatePath} has formulas that fail their type check:\n{string.Join("\n", problems)}");
    }

    // a template's formulas only mean something on a real entity (@Entity, @Actor), so one of each is given to a nation
    // in a copy of the game, thrown away after. throws listing every problem of every template
    static void ConfirmEntityTemplates(GameState gameState, string gameStatePath)
    {
        string? ownerTag = gameState.ListActorTags().FirstOrDefault();
        if (ownerTag == null) return;

        GameState trial = gameState.Copy();
        foreach ((string entityType, Entity template) in trial.EntityTemplates)
        {
            trial.Actors[ownerTag].Entities[entityType] = template;
        }
        // copied again because only the constructor gives values their paths, and checks them against the institution templates
        trial = trial.Copy();

        string trialPath = $"{GameState.ActorsPathRoot}.{ownerTag}.{Actor.EntitiesStep}.";
        List<string> problems = [];
        foreach (Value value in trial.GetValues())
        {
            bool isOnTemplate = value.Path.StartsWith(trialPath);
            if (isOnTemplate) problems.AddRange(FormulaTypeChecker.CheckFormula(value, trial));
        }

        bool hasProblems = problems.Count > 0;
        if (hasProblems) throw new InvalidDataException($"{gameStatePath} has entity templates that fail their type check, each tried as an entity of {ownerTag}:\n{string.Join("\n", problems)}");
    }

    // throws listing every problem of every action
    static void ConfirmActions(GameState gameState, string gameStatePath)
    {
        List<string> problems = ActionChecker.CheckActions(gameState);
        bool hasProblems = problems.Count > 0;
        if (hasProblems) throw new InvalidDataException($"{gameStatePath} has actions that fail their check:\n{string.Join("\n", problems)}");
    }

    // throws naming the first province without an outline, or the first outline without a province
    static void ConfirmOutlinesMatch(GameState gameState, string gameStatePath, string mapPath)
    {
        HashSet<string> outlineIds = ReadOutlineIds(mapPath);

        foreach (string provinceId in gameState.Provinces.Keys)
        {
            if (!outlineIds.Contains(provinceId)) throw new InvalidDataException($"province {provinceId} of {gameStatePath} has no outline in {mapPath}");
        }

        foreach (string outlineId in outlineIds)
        {
            if (!gameState.Provinces.ContainsKey(outlineId)) throw new InvalidDataException($"outline {outlineId} of {mapPath} has no province in {gameStatePath}");
        }
    }

    static HashSet<string> ReadOutlineIds(string mapPath)
    {
        using JsonDocument map = JsonDocument.Parse(File.ReadAllText(mapPath));
        HashSet<string> outlineIds = [];
        foreach (JsonElement feature in map.RootElement.GetProperty("features").EnumerateArray())
        {
            string outlineId = feature.GetProperty("properties").GetProperty("id").GetString()!;
            outlineIds.Add(outlineId);
        }
        return outlineIds;
    }

}
