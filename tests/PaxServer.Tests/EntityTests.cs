using System.Text.Json;
using System.Text.Json.Nodes;

// entities that destroy themselves (engineSpec.md §10.6), on the small world's one army, bel.army_1, and the templates
// entities are copied from (§7.3)
public class EntityTests
{
    const string DiesWithoutMen = "@Entity.institution_army.strength <= 0";

    [Theory]
    [InlineData(DiesWithoutMen, 0, false)]
    [InlineData(DiesWithoutMen, 100, true)]
    [InlineData(null, 0, true)]
    public void AnArmyGoesWhenItsConditionHolds(string? destroyedWhen, int strength, bool isLeft)
    {
        GameState start = LoadWithArmy(destroyedWhen, strength);
        GameState next = TickRunner.RunTick(start);
        Assert.NotNull(start.FindEntity("bel.army_1"));
        Assert.Equal(isLeft, next.FindEntity("bel.army_1") != null);
    }

    // the third value names the army by its path, which must go on giving an answer once the army is gone
    [Fact]
    public void WhatPointedAtADestroyedArmyReadsNothing()
    {
        GameState state = LoadWithArmy(DiesWithoutMen, 0);
        Assert.Equal("bel.army_1", ReadNationValue(state, "guard"));
        state = TickRunner.RunTick(state);
        Assert.Equal("nothing", ReadNationValue(state, "guard"));
        Assert.Equal("[]", ReadNationValue(state, "guards"));
        Assert.Equal("be_vwv", ReadNationValue(state, "guard_post"));

        state = TickRunner.RunTick(state);
        Assert.Equal("nowhere", ReadNationValue(state, "guard_post"));
        Assert.Equal("nobody", FormulaProbe.RequireAnswer(state, "ref(actor)", "actors.bel.entities.army_1.owner"));
        Assert.Equal("0", FormulaProbe.RequireAnswer(state, "int", "actors.bel.entities.army_1.institution_army.strength"));
        Assert.Equal("False", FormulaProbe.RequireAnswer(state, "bool", "hasattr(actors.bel.entities.army_1, \"institution_army.strength\")"));
    }

    [Theory]
    [InlineData("@Entity.institution_army.strength", "actors.bel.entities.army_1.destroyed_when")]
    [InlineData("@Entity.institution_army.strenght <= 0", "actors.bel.entities.army_1.destroyed_when")]
    [InlineData("actors.bel.entities.army_2.institution_army.strength <= 0", "names nothing (looked for actors.bel.entities.army_2")]
    public void ABadConditionIsRefused(string destroyedWhen, string expectedProblem)
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => LoadWithArmy(destroyedWhen, 100));
        Assert.Contains(expectedProblem, refusal.Message);
    }

    // a template is only there to be copied: it is no entity of the game, and no turn changes it
    [Fact]
    public void ATemplateStaysOutOfTheGame()
    {
        GameState start = LoadWithTemplate(template => template["Institution"]!["institution_army"]!["Values"]!["strength"]!["Formula"] = "prev.base + 1");
        GameState next = TickRunner.RunTick(start);
        Value strength = next.EntityTemplates["entity_army"].FindValue(["institution_army", "strength"])!;
        Assert.Equal(["bel.army_1"], next.ListEntityIds());
        Assert.Equal("10000", FormulaProbe.DescribeResult(strength.CalculatedValue));
    }

    [Fact]
    public void AnEntityWithoutATemplateIsRefused()
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => TestWorlds.LoadChangedSmallWorld(world =>
            world["Actor"]!["bel"]!["Entity"]!["army_1"]!["Type"] = "entity_amry"));
        Assert.Contains("bel.army_1 is of type entity_amry, which has no template", refusal.Message);
    }

    // institution_nation has a template of its own, so only the entity's template can refuse it
    [Fact]
    public void AnInstitutionTheTemplateLacksIsRefused()
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => TestWorlds.LoadChangedSmallWorld(world =>
            world["Actor"]!["bel"]!["Entity"]!["army_1"]!["Institution"]!["institution_nation"] = JsonNode.Parse("""{ "DisplayName": "Nation", "Values": {} }""")));
        Assert.Contains("bel.army_1 carries institution_nation, which its template entity_army does not", refusal.Message);
    }

    [Fact]
    public void AnEntityMayLackAnInstitutionOfItsTemplate()
    {
        GameState world = TestWorlds.LoadChangedSmallWorld(document =>
            document["Actor"]!["bel"]!["Entity"]!["army_1"]!["Institution"] = new JsonObject());
        Assert.Empty(world.FindEntity("bel.army_1")!.Institutions);
    }

    [Fact]
    public void ATemplateFiledUnderAnotherTypeIsRefused()
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => LoadWithTemplate(template => template["Type"] = "entity_tank"));
        Assert.Contains("the entity template entity_army says its type is entity_tank", refusal.Message);
    }

    [Theory]
    [InlineData("prev.base + 0.5", "float")]
    [InlineData("@Entity.institution_army.strenght", "strenght")]
    public void ATemplatesBadFormulaIsRefused(string strengthFormula, string expectedProblem)
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => LoadWithTemplate(template =>
            template["Institution"]!["institution_army"]!["Values"]!["strength"]!["Formula"] = strengthFormula));
        Assert.Contains("entity templates that fail their type check", refusal.Message);
        Assert.Contains(expectedProblem, refusal.Message);
    }

    static GameState LoadWithTemplate(Action<JsonNode> changeTemplate)
    {
        return TestWorlds.LoadChangedSmallWorld(world => changeTemplate(world["Entity"]!["entity_army"]!));
    }

    // Belgium also gets a ref to its army, a list holding it, and the province the army stands on, read by its path
    static GameState LoadWithArmy(string? destroyedWhen, int strength)
    {
        return TestWorlds.LoadChangedSmallWorld(world =>
        {
            JsonObject army = world["Actor"]!["bel"]!["Entity"]!["army_1"]!.AsObject();
            if (destroyedWhen != null) army["Destroyed_when"] = destroyedWhen;
            army["Institution"]!["institution_army"]!["Values"]!["strength"]!["calculated_value"] = strength;

            AddNationValue(world, "guard", "ref(entity)", "prev.base", "\"bel.army_1\"", "\"nothing\"");
            AddNationValue(world, "guards", "list[ref(entity)]", "prev.base", "[\"bel.army_1\"]", "[]");
            AddNationValue(world, "guard_post", "ref(province)", "actors.bel.entities.army_1.location", "\"nowhere\"", "\"nowhere\"");
        });
    }

    static void AddNationValue(JsonNode world, string name, string type, string formula, string stored, string templateStored)
    {
        JsonNode Declare(string figure) => JsonNode.Parse($$"""{ "DisplayName": "{{name}}", "Type": "{{type}}", "Formula": "{{formula}}", "calculated_value": {{figure}} }""")!;
        world["Institution"]!["institution_nation"]!["Values"]![name] = Declare(templateStored);
        world["Actor"]!["bel"]!["Institution"]!["institution_nation"]!["Values"]![name] = Declare(stored);
    }

    static string ReadNationValue(GameState state, string name)
    {
        Value value = state.FindValue($"actors.bel.institution_nation.{name}")!;
        return FormulaProbe.DescribeResult(value.CalculatedValue);
    }
}
