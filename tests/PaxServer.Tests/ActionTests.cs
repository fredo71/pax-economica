using System.Text.Json;
using System.Text.Json.Nodes;

// what the player can do, on the small world: Belgium is played, and "move" sends bel.army_1, which stands in be_vwv
// and is bound for nl_nb, to a neighbour (be_wlx, fr_62 or nl_nb)
public class ActionTests
{
    const string ArmyPath = "actors.bel.entities.army_1";
    const string ArmyInstitution = $"{ArmyPath}.institution_army";
    const string MoveToFrance = $$"""{ "Action": "move", "Target": "{{ArmyInstitution}}", "Arguments": { "goal": "fr_62" } }""";

    [Fact]
    public void AnArmyListsMoveWithEveryNeighbour()
    {
        GameState world = TestWorlds.LoadSmallWorld();
        List<ActionView> actions = ActionLister.ListActions(world, ArmyPath)!;
        string json = JsonSerializer.Serialize(actions, GameState.WebNames);
        const string expected = $$"""[{"id":"move","target":"{{ArmyInstitution}}","displayName":"Move","description":"Send this army to a neighbouring province.","parameters":[{"name":"goal","type":"ref(province)","choices":["be_wlx","fr_62","nl_nb"]}]}]""";
        Assert.Equal(expected, json);
    }

    [Theory]
    [InlineData("actors.bel")]
    [InlineData("provinces.be_vwv")]
    [InlineData("world")]
    public void WhatHasNoActionListsNone(string holderPath)
    {
        GameState world = TestWorlds.LoadSmallWorld();
        Assert.Empty(ActionLister.ListActions(world, holderPath)!);
    }

    [Theory]
    [InlineData("actors.bel.entities.army_9")]
    [InlineData("provinces.nowhere")]
    [InlineData("army")]
    [InlineData("")]
    public void WhatDoesNotExistListsNothing(string holderPath)
    {
        GameState world = TestWorlds.LoadSmallWorld();
        Assert.Null(ActionLister.ListActions(world, holderPath));
    }

    [Fact]
    public void AnotherNationsArmyListsNoAction()
    {
        GameState world = TestWorlds.LoadChangedSmallWorld(document => document["Player"] = "fra");
        Assert.Empty(ActionLister.ListActions(world, ArmyPath)!);
    }

    [Fact]
    public void AnActionWithNothingToChooseIsStillListed()
    {
        GameState world = LoadWithMove(move => move["Parameters"]![0]!["Condition"] = "False");
        ActionView move = Assert.Single(ActionLister.ListActions(world, ArmyPath)!);
        Assert.Empty(move.Parameters[0].Choices!);
    }

    [Theory]
    [InlineData("ref(actor)", "goal != player", "fra, nld")]
    [InlineData("ref(entity)", "goal.owner == player", "bel.army_1")]
    [InlineData("float", "goal > 0", null)]
    [InlineData("list[ref(province)]", "len(goal) > 0", null)]
    public void OnlyAReferenceHasChoices(string type, string condition, string? expectedChoices)
    {
        GameState world = LoadWithParameter(type, condition, "@Entity.location");
        ActionView move = Assert.Single(ActionLister.ListActions(world, ArmyPath)!);
        List<Result>? choices = move.Parameters[0].Choices;
        string? found = choices == null ? null : string.Join(", ", choices.Select(FormulaProbe.DescribeResult));
        Assert.Equal(expectedChoices, found);
    }

    // a misspelt name only shows once the action is on a real army
    [Fact]
    public void AConditionThatMeansNothingCountsAsFalse()
    {
        GameState world = LoadWithMove(move => move["Condition"] = "@Entity.ownr == player");
        NoticeLog.StartNew();
        Assert.Empty(ActionLister.ListActions(world, ArmyPath)!);
        Assert.Contains("@Entity.ownr == player", NoticeLog.ReadAll());
        Assert.Contains("is not possible", FindRefusal(world, MoveToFrance));
    }

    [Fact]
    public void MoveChangesTheDestinationAndNothingElse()
    {
        GameState world = TestWorlds.LoadSmallWorld();
        string before = JsonSerializer.Serialize(world, GameState.WebNames);
        GameState moved = RequireDone(world, MoveToFrance);
        Assert.Equal("fr_62", ReadDestination(moved));
        Assert.Equal(before, JsonSerializer.Serialize(world, GameState.WebNames));

        moved.FindValue($"{ArmyInstitution}.destination")!.CalculatedValue = new ProvinceResult("nl_nb");
        Assert.Equal(before, JsonSerializer.Serialize(moved, GameState.WebNames));
    }

    [Fact]
    public void ATurnKeepsWhatAnActionChanged()
    {
        GameState world = RequireDone(TestWorlds.LoadSmallWorld(), MoveToFrance);
        world = TickRunner.RunTick(world);
        world = TickRunner.RunTick(world);
        Assert.Equal("fr_62", ReadDestination(world));
    }

    [Theory]
    [InlineData("fly", ArmyInstitution, """{ "goal": "fr_62" }""", "there is no action called fly")]
    [InlineData("move", "actors.bel.entities.army_9.institution_army", """{ "goal": "fr_62" }""", "there is no actors.bel.entities.army_9.institution_army")]
    [InlineData("move", "institution_army", """{ "goal": "fr_62" }""", "there is no institution_army")]
    [InlineData("move", "actors.bel.institution_nation", """{ "goal": "fr_62" }""", "institution_nation does not have the action move")]
    [InlineData("move", ArmyInstitution, "{}", "nothing was chosen for goal")]
    [InlineData("move", ArmyInstitution, """{ "goal": "fr_62", "speed": 3 }""", "Move has no parameter called speed")]
    [InlineData("move", ArmyInstitution, """{ "goal": 12 }""", "what was chosen for goal is not a ref(province)")]
    [InlineData("move", ArmyInstitution, """{ "goal": null }""", "what was chosen for goal is not a ref(province)")]
    [InlineData("move", ArmyInstitution, """{ "goal": "fr_99" }""", "what was chosen for goal is not a ref(province)")]
    [InlineData("move", ArmyInstitution, """{ "goal": "nowhere" }""", "what was chosen for goal is not a ref(province)")]
    [InlineData("move", ArmyInstitution, """{ "goal": "be_vwv" }""", "this goal cannot be chosen")]
    public void ABadOrderIsRefusedAndLogged(string actionId, string target, string arguments, string expectedProblem)
    {
        GameState world = TestWorlds.LoadSmallWorld();
        NoticeLog.StartNew();
        string refusal = FindRefusal(world, $$"""{ "Action": "{{actionId}}", "Target": "{{target}}", "Arguments": {{arguments}} }""");
        Assert.Contains(expectedProblem, refusal);
        Assert.Contains(expectedProblem, NoticeLog.ReadAll());
    }

    [Fact]
    public void AnotherNationsArmyCannotBeMoved()
    {
        GameState world = TestWorlds.LoadChangedSmallWorld(document => document["Player"] = "fra");
        Assert.Contains("Move is not possible", FindRefusal(world, MoveToFrance));
    }

    // strength is made changeable, and what is chosen is added to its 10000 men
    [Theory]
    [InlineData("int", "500", "10500")]
    [InlineData("int", "2.5", null)]
    [InlineData("int", "1e999", null)]
    [InlineData("int", "-1", null)]
    public void ANumberIsCheckedWhenTheActionIsRun(string type, string written, string? expectedStrength)
    {
        GameState world = LoadWithStrengthAction(type, "added > 0", "strength + added");
        string order = $$"""{ "Action": "move", "Target": "{{ArmyInstitution}}", "Arguments": { "added": {{written}} } }""";
        if (expectedStrength == null)
        {
            Assert.NotEmpty(FindRefusal(world, order));
            return;
        }
        GameState recruited = RequireDone(world, order);
        Assert.Equal(expectedStrength, ReadStrength(recruited));
    }

    [Theory]
    [InlineData("bool", "added", "1 if added else 0", "true", "1")]
    [InlineData("str", "len(provinces) > 0", "1 if added == 'big' else 0", "\"big\"", "1")]
    [InlineData("ref(actor)", "added != player", "1 if added == actors.nld else 0", "\"nld\"", "1")]
    [InlineData("ref(entity)", "added.owner == player", "added.institution_army.strength + 1", "\"bel.army_1\"", "10001")]
    [InlineData("list[ref(province)]", "len(added) == 2", "len(added)", """["be_vwv", "fr_62"]""", "2")]
    public void AParameterMayBeOfEveryType(string type, string condition, string to, string written, string expectedStrength)
    {
        GameState world = LoadWithStrengthAction(type, condition, to);
        string order = $$"""{ "Action": "move", "Target": "{{ArmyInstitution}}", "Arguments": { "added": {{written}} } }""";
        GameState done = RequireDone(world, order);
        Assert.Equal(expectedStrength, ReadStrength(done));
    }

    [Fact]
    public void AListNamingAMissingProvinceIsRefused()
    {
        GameState world = LoadWithStrengthAction("list[ref(province)]", "len(added) == 2", "len(added)");
        string order = $$"""{ "Action": "move", "Target": "{{ArmyInstitution}}", "Arguments": { "added": ["be_vwv", "fr_99"] } }""";
        Assert.Contains("what was chosen for added is not", FindRefusal(world, order));
    }

    // the first effect is sound, the second gives a province where a whole number belongs
    [Fact]
    public void OneBadEffectCancelsThemAll()
    {
        GameState world = TestWorlds.LoadChangedSmallWorld(document =>
        {
            MakeStrengthChangeable(document);
            JsonNode badEffect = JsonNode.Parse("""{ "EffectType": "change_value", "Value": "strength", "To": "goal" }""")!;
            document["Actions"]!["move"]!["Effects"]!.AsArray().Add(badEffect);
        });
        Assert.Contains("it gives a province", FindRefusal(world, MoveToFrance));
        Assert.Equal("nl_nb", ReadDestination(world));
    }

    [Fact]
    public void AnArmyLackingTheValueCannotBeMoved()
    {
        GameState world = TestWorlds.LoadChangedSmallWorld(document => FindArmyValues(document).Remove("destination"));
        Assert.Contains($"{ArmyInstitution} does not carry destination", FindRefusal(world, MoveToFrance));
    }

    [Theory]
    [InlineData("DisplayName", null, "an action has no display name")]
    [InlineData("Description", null, "action Move has no description")]
    [InlineData("Condition", null, "action Move has no condition")]
    [InlineData("Parameters", null, "action Move has no list of parameters")]
    [InlineData("Effects", null, "action Move has no effects")]
    [InlineData("Effects", "[]", "action Move has no effects")]
    [InlineData("Parameters", """[{ "Name": "goal", "Type": "ref(province)" }]""", "parameter goal has no condition")]
    [InlineData("Effects", """[{ "EffectType": "change_value", "Value": "destination" }]""", "the effect on destination does not say what to change it to")]
    [InlineData("Condition", "\"(@Entity.owner == player\"", "action move: \"(@Entity.owner == player\"")]
    [InlineData("Parameters", """[{ "Name": "goal", "Type": "ref(province)", "Condition": "goal in" }]""", "action move: \"goal in\"")]
    [InlineData("Parameters", """[{ "Name": "goal", "Type": "ref(town)", "Condition": "True" }]""", "the type of the parameter goal, \"ref(town)\", is not supported yet")]
    [InlineData("Parameters", """[{ "Name": "player", "Type": "int", "Condition": "True" }]""", "player already means something")]
    [InlineData("Parameters", """[{ "Name": "strength", "Type": "int", "Condition": "True" }]""", "has the name of a value of institution_army")]
    [InlineData("Parameters", """[{ "Name": "goal", "Type": "int", "Condition": "True" }, { "Name": "goal", "Type": "int", "Condition": "True" }]""", "two parameters are called goal")]
    [InlineData("Effects", """[{ "EffectType": "explode", "Value": "destination", "To": "goal" }]""", "\"explode\" is not a type of effect")]
    [InlineData("Effects", """[{ "EffectType": "change_value", "Value": "destination", "To": "goal +" }]""", "action move: \"goal +\"")]
    [InlineData("Effects", """[{ "EffectType": "change_value", "Value": "destinaton", "To": "goal" }]""", "institution_army has no value called destinaton")]
    [InlineData("Effects", """[{ "EffectType": "change_value", "Value": "strength", "To": "5" }]""", "strength of institution_army is not of kind changeable")]
    public void AMistakeInAnActionStopsTheGame(string field, string? written, string expectedProblem)
    {
        string problem = FindLoadProblem(document =>
        {
            JsonObject move = document["Actions"]!["move"]!.AsObject();
            move.Remove(field);
            if (written != null) move[field] = JsonNode.Parse(written);
        });
        Assert.Contains(expectedProblem, problem);
    }

    [Fact]
    public void AnInstitutionListingAMissingActionStopsTheGame()
    {
        string problem = FindLoadProblem(document => document["Actions"]!.AsObject().Remove("move"));
        Assert.Contains("institution_army lists the action move, which is not in", problem);
    }

    [Fact]
    public void OnlyATemplateListsActions()
    {
        string problem = FindLoadProblem(document =>
        {
            JsonNode army = document["Actor"]!["bel"]!["Entity"]!["army_1"]!["Institution"]!["institution_army"]!;
            army["Actions"] = new JsonArray("move");
        });
        Assert.Contains($"{ArmyInstitution} lists actions, which only its template does", problem);
    }

    [Theory]
    [InlineData(null, "does not say which nation is the Player")]
    [InlineData("xyz", "the Player is xyz, which is not an actor")]
    public void APlayerIsRequired(string? player, string expectedProblem)
    {
        string problem = FindLoadProblem(document =>
        {
            document.AsObject().Remove("Player");
            if (player != null) document["Player"] = player;
        });
        Assert.Contains(expectedProblem, problem);
    }

    [Theory]
    [InlineData("changeable", "prev.base", "Destination is changeable, so it cannot have a formula")]
    [InlineData("formula", null, "Destination has no formula")]
    [InlineData(null, null, "Destination has no formula")]
    [InlineData("changable", null, "Destination is of kind \"changable\"")]
    [InlineData("formula", "prev.base", "but the template institution_army declares \"changeable\"")]
    public void AKindMustFitItsFormula(string? kind, string? formula, string expectedProblem)
    {
        string problem = FindLoadProblem(document =>
        {
            JsonObject destination = FindArmyValues(document)["destination"]!.AsObject();
            destination.Remove("Kind");
            if (kind != null) destination["Kind"] = kind;
            if (formula != null) destination["Formula"] = formula;
        });
        Assert.Contains(expectedProblem, problem);
    }

    [Fact]
    public void AValueKindMayStillBeWritten()
    {
        GameState world = TestWorlds.LoadChangedSmallWorld(document => FindArmyValues(document)["strength"]!["Kind"] = "value");
        Value strength = world.FindValue($"{ArmyInstitution}.strength")!;
        Assert.False(strength.IsChangeable);
        Assert.NotNull(strength.Formula);
    }

    // the French armies of the real game, the first one and one raised on the first turn: still until ordered, then on
    // their way to a province that is not a neighbour, then still again
    [Theory]
    [InlineData("army_1")]
    [InlineData("army_2")]
    public void AFrenchArmyGoesWhereItIsSentAndStops(string armyName)
    {
        const string Start = "fr_45";
        const string FarGoal = "fr_62";
        const int EnoughTurns = 20;
        string army = $"actors.fra.entities.{armyName}";
        GameState europe = TestWorlds.LoadEurope();
        europe = TickRunner.RunTick(europe);
        europe = TickRunner.RunTick(europe);
        europe = TickRunner.RunTick(europe);
        Assert.Equal(new ProvinceResult(Start), europe.FindEntityLocation($"fra.{armyName}"));
        Assert.Equal(new NumberResult(0), europe.FindValue($"{army}.institution_army.progress")!.CalculatedValue);
        string neighbours = FormulaProbe.RequireAnswer(europe, "list[ref(province)]", $"provinces.{Start}.institution_geography.neighbors");
        Assert.DoesNotContain(FarGoal, neighbours);

        ActionView move = Assert.Single(ActionLister.ListActions(europe, army)!);
        Assert.Equal(europe.Provinces.Count, move.Parameters[0].Choices!.Count);
        string order = $$"""{ "Action": "move", "Target": "{{move.Target}}", "Arguments": { "goal": "{{FarGoal}}" } }""";
        europe = RequireDone(europe, order);
        for (int turn = 0; turn < EnoughTurns; turn++) europe = TickRunner.RunTick(europe);
        Assert.Equal(new ProvinceResult(FarGoal), europe.FindEntityLocation($"fra.{armyName}"));
        Assert.Equal(new NumberResult(0), europe.FindValue($"{army}.institution_army.progress")!.CalculatedValue);
    }

    static GameState LoadWithMove(Action<JsonNode> change)
    {
        return TestWorlds.LoadChangedSmallWorld(document => change(document["Actions"]!["move"]!));
    }

    static GameState LoadWithParameter(string type, string condition, string to)
    {
        return LoadWithMove(move =>
        {
            move["Parameters"]![0]!["Type"] = type;
            move["Parameters"]![0]!["Condition"] = condition;
            move["Effects"]![0]!["To"] = to;
        });
    }

    // "move" turned into an action on strength, with one parameter called added
    static GameState LoadWithStrengthAction(string type, string condition, string to)
    {
        return TestWorlds.LoadChangedSmallWorld(document =>
        {
            MakeStrengthChangeable(document);
            JsonNode move = document["Actions"]!["move"]!;
            move["Parameters"]![0] = new JsonObject { ["Name"] = "added", ["Type"] = type, ["Condition"] = condition };
            move["Effects"]![0] = new JsonObject { ["EffectType"] = "change_value", ["Value"] = "strength", ["To"] = to };
        });
    }

    static void MakeStrengthChangeable(JsonNode document)
    {
        JsonNode template = document["Institution"]!["institution_army"]!["Values"]!;
        JsonNode entityTemplate = document["Entity"]!["entity_army"]!["Institution"]!["institution_army"]!["Values"]!;
        foreach (JsonNode values in new[] { template, entityTemplate, FindArmyValues(document) })
        {
            JsonObject strength = values["strength"]!.AsObject();
            strength.Remove("Formula");
            strength["Kind"] = "changeable";
        }
    }

    static JsonObject FindArmyValues(JsonNode document)
    {
        return document["Actor"]!["bel"]!["Entity"]!["army_1"]!["Institution"]!["institution_army"]!["Values"]!.AsObject();
    }

    // a missing field refuses the document while it is read (JsonException), any other mistake once it is (InvalidDataException)
    static string FindLoadProblem(Action<JsonNode> change)
    {
        Exception? refusal = Record.Exception(() => TestWorlds.LoadChangedSmallWorld(change));
        Assert.True(refusal is JsonException or InvalidDataException, $"the document was not refused: {refusal}");
        return refusal.Message;
    }

    // read from JSON, as the server reads what the page sends
    static ActionOrder ReadOrder(string json)
    {
        return JsonSerializer.Deserialize<ActionOrder>(json, GameState.WebNames)!;
    }

    static GameState RequireDone(GameState state, string orderJson)
    {
        List<string> problems = [];
        GameState? changed = ActionRunner.RunAction(state, ReadOrder(orderJson), problems);
        Assert.Empty(problems);
        return changed!;
    }

    static string FindRefusal(GameState state, string orderJson)
    {
        List<string> problems = [];
        GameState? changed = ActionRunner.RunAction(state, ReadOrder(orderJson), problems);
        Assert.Null(changed);
        return string.Join(" | ", problems);
    }

    static string ReadDestination(GameState state)
    {
        return FormulaProbe.DescribeResult(state.FindValue($"{ArmyInstitution}.destination")!.CalculatedValue);
    }

    static string ReadStrength(GameState state)
    {
        return FormulaProbe.DescribeResult(state.FindValue($"{ArmyInstitution}.strength")!.CalculatedValue);
    }
}
