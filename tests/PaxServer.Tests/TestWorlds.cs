using System.Text.Json.Nodes;

// the game documents the tests load, each through GameStateBuilder.Build and so through every check the server makes
public static class TestWorlds
{
    // relative to the folder the tests run from, where the project copies Fixtures/
    const string SmallWorldPath = "Fixtures/smallWorld.json";
    const string SmallMapPath = "Fixtures/smallWorld.geojson";
    const string EuropePath = "Fixtures/europe.json";
    const string EuropeMapPath = "Fixtures/provinces.geojson";
    const string FunctionsFolder = "Fixtures/Functions";

    // four provinces (be_vwv, be_wlx, fr_62, nl_nb), three nations, one Belgian army in be_vwv, and next_step
    public static GameState LoadSmallWorld()
    {
        return GameStateBuilder.Build(SmallWorldPath, SmallMapPath);
    }

    public static GameState LoadEurope()
    {
        return GameStateBuilder.Build(EuropePath, EuropeMapPath);
    }

    // the small world with the functions of Fixtures/Functions/<name>.json added to its own. throws, listing every
    // problem, when one fails its check
    public static GameState LoadSmallWorldWith(string functionsName)
    {
        string mergedPath = WriteSmallWorldWith(functionsName);
        return GameStateBuilder.Build(mergedPath, SmallMapPath);
    }

    // a document whose functions fail must be built to see its problems, and Build reports them by throwing
    public static string FindFunctionProblems(string functionsName)
    {
        string mergedPath = WriteSmallWorldWith(functionsName);
        try
        {
            GameStateBuilder.Build(mergedPath, SmallMapPath);
            return "";
        }
        catch (InvalidDataException refusal)
        {
            return refusal.Message;
        }
    }

    static string WriteSmallWorldWith(string functionsName)
    {
        JsonNode world = JsonNode.Parse(File.ReadAllText(SmallWorldPath))!;
        JsonNode added = JsonNode.Parse(File.ReadAllText($"{FunctionsFolder}/{functionsName}.json"))!;
        JsonObject functions = world["Functions"]!.AsObject();
        foreach ((string functionName, JsonNode? lines) in added.AsObject())
        {
            functions[functionName] = lines!.DeepClone();
        }
        string mergedPath = $"smallWorld.with.{functionsName}.json";
        File.WriteAllText(mergedPath, world.ToJsonString());
        return mergedPath;
    }
}
