using System.Text.Json;
using System.Text.Json.Nodes;

// the Creates rules of a nation, on the small world: Belgium starts with army_1 and gets one rule, called army
public class CreationTests
{
    const string AtNoordBrabant = "provinces.nl_nb";

    [Theory]
    [InlineData("0", new string[] { })]
    [InlineData("2", new[] { "bel.army_2", "bel.army_3" })]
    [InlineData("1 if @Actor.institution_nation.gdp > 100 else 0", new[] { "bel.army_2" })]
    [InlineData("1 if @Actor.institution_nation.gdp > 999 else 0", new string[] { })]
    public void ARuleCreatesAsManyAsItsCount(string count, string[] expectedNewIds)
    {
        GameState next = TickRunner.RunTick(LoadWithRule(count));
        Assert.Equal(["bel.army_1", .. expectedNewIds], next.ListEntityIds());
    }

    // its formulas first run the turn after: strength gains 1 a turn in this template
    [Fact]
    public void ANewEntityStartsWithItsTemplatesFigures()
    {
        GameState born = TickRunner.RunTick(LoadWithRule("1 if len(entities) < 2 else 0"));
        Entity army = born.FindEntity("bel.army_2")!;
        Assert.Equal("Army 2", army.Name);
        Assert.Equal("entity_army", army.Type);
        Assert.Equal("nl_nb", ReadLocation(born, "bel.army_2"));
        Assert.Equal("10000", ReadStrength(born, "army_2"));

        GameState next = TickRunner.RunTick(born);
        Assert.Equal(["bel.army_1", "bel.army_2"], next.ListEntityIds());
        Assert.Equal("10001", ReadStrength(next, "army_2"));
    }

    // two of the same turn share nothing, and neither do they with their template
    [Fact]
    public void NewEntitiesShareNothing()
    {
        GameState born = TickRunner.RunTick(LoadWithRule("2"));
        born.FindValue("actors.bel.entities.army_2.institution_army.strength")!.CalculatedValue = new NumberResult(5);
        Value templateStrength = born.EntityTemplates["entity_army"].FindValue(["institution_army", "strength"])!;
        Assert.Equal("10000", ReadStrength(born, "army_3"));
        Assert.Equal("10000", FormulaProbe.DescribeResult(templateStrength.CalculatedValue));
    }

    [Fact]
    public void ADestroyedEntitysNumberIsNeverUsedAgain()
    {
        GameState state = LoadWithRule("1 if len(entities) < 2 else 0", world =>
            world["Actor"]!["bel"]!["Entity"]!["army_1"]!["Destroyed_when"] = "True");
        state = TickRunner.RunTick(state);
        Assert.Equal(["bel.army_2"], state.ListEntityIds());
        state = TickRunner.RunTick(state);
        Assert.Equal(["bel.army_2", "bel.army_3"], state.ListEntityIds());
    }

    [Fact]
    public void ANegativeCountCreatesNothingAndLogs()
    {
        NoticeLog.StartNew();
        GameState next = TickRunner.RunTick(LoadWithRule("-3"));
        Assert.Equal(["bel.army_1"], next.ListEntityIds());
        Assert.Contains("actors.bel.creates.army.count: gives -3, so nothing is created", NoticeLog.ReadAll());
    }

    [Fact]
    public void ANationStopsAtTheMaximumAndLogs()
    {
        NoticeLog.StartNew();
        GameState state = TickRunner.RunTick(LoadWithRule("60"));
        Assert.Equal(61, state.ListEntityIds().Count);
        state = TickRunner.RunTick(state);
        Assert.Equal(100, state.ListEntityIds().Count);
        Assert.Contains("actors.bel.creates.army.count: gives 60, but only 39 are created: a nation holds 100 entities at most", NoticeLog.ReadAll());
    }

    [Theory]
    [InlineData("Count", "0.5", "actors.bel.creates.army.count")]
    [InlineData("Count", "@Actor.institution_nation.gpd", "actors.bel.creates.army.count")]
    [InlineData("Location", "actors.bel", "actors.bel.creates.army.location")]
    public void ARulesBadFormulaIsRefused(string field, string formula, string expectedProblem)
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => LoadWithRule("0", world => FindRules(world)["army"]![field] = formula));
        Assert.Contains(expectedProblem, refusal.Message);
    }

    [Fact]
    public void ARuleWithoutATemplateIsRefused()
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => LoadWithRule("0", world => FindRules(world)["army"]!["Template"] = "entity_tank"));
        Assert.Contains("actors.bel.creates.army copies entity_tank, which has no template", refusal.Message);
    }

    [Theory]
    [InlineData("Count")]
    [InlineData("Template")]
    [InlineData("Location")]
    public void ARuleMissingAFieldIsRefused(string field)
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => LoadWithRule("0", world => FindRules(world)["army"]!.AsObject().Remove(field)));
        Assert.Contains($"a Creates rule has no {field.ToLowerInvariant()}", refusal.Message);
    }

    // the name becomes a step of a path, which dots separate and spaces end
    [Theory]
    [InlineData("heavy.tank")]
    [InlineData("heavy tank")]
    [InlineData("2nd_army")]
    [InlineData("")]
    public void ARuleNameThatNoPathCanHoldIsRefused(string ruleName)
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => LoadWithRule("0", world =>
        {
            JsonObject rules = FindRules(world);
            JsonNode rule = rules["army"]!.DeepClone();
            rules.Remove("army");
            rules[ruleName] = rule;
        }));
        Assert.Contains($"the Creates rule \"{ruleName}\" of bel", refusal.Message);
    }

    static GameState LoadWithRule(string count, Action<JsonNode>? change = null)
    {
        return TestWorlds.LoadChangedSmallWorld(world =>
        {
            world["Entity"]!["entity_army"]!["Institution"]!["institution_army"]!["Values"]!["strength"]!["Formula"] = "prev.base + 1";
            world["Actor"]!["bel"]!["Creates"] = new JsonObject
            {
                ["army"] = new JsonObject { ["Count"] = count, ["Template"] = "entity_army", ["Location"] = AtNoordBrabant },
            };
            change?.Invoke(world);
        });
    }

    static JsonObject FindRules(JsonNode world)
    {
        return world["Actor"]!["bel"]!["Creates"]!.AsObject();
    }

    static string ReadStrength(GameState state, string idWithinBelgium)
    {
        Value strength = state.FindValue($"actors.bel.entities.{idWithinBelgium}.institution_army.strength")!;
        return FormulaProbe.DescribeResult(strength.CalculatedValue);
    }

    static string ReadLocation(GameState state, string entityId)
    {
        return FormulaProbe.DescribeResult(state.FindEntityLocation(entityId));
    }
}
