using System.Text.Json;
using System.Text.Json.Nodes;

// what the page receives. game.ts declares these same fields by hand and nothing checks them there, so a field renamed
// or lost here must fail one of these tests
public class GameViewTests
{
    const string OwnedByNobody = """{ "DisplayName": "Owner", "Type": "ref(actor)", "Formula": "prev.base", "calculated_value": "nobody" }""";

    [Fact]
    public void AnEntityIsSentWithTheFieldsThePageReads()
    {
        JsonNode view = SendToPage(TestWorlds.LoadSmallWorld());
        const string expected = """[{ "id": "bel.army_1", "path": "actors.bel.entities.army_1", "name": "Belgian Army", "owner": { "name": "Belgium", "colour": "#cf8a26" }, "location": "be_vwv" }]""";
        AssertSameJson(expected, view["entities"]!);
    }

    [Fact]
    public void AProvinceIsSentWithTheFieldsThePageReads()
    {
        JsonNode view = SendToPage(TestWorlds.LoadSmallWorld());
        const string expected = """
            {
              "id": "be_vwv",
              "path": "provinces.be_vwv",
              "name": "Flemish",
              "owner": { "name": "Belgium", "colour": "#cf8a26" },
              "institutions": [
                {
                  "name": "institution_economy_province",
                  "displayName": "Economy",
                  "values": [
                    { "displayName": "GDP", "figure": 100, "unit": "", "description": "" },
                    { "displayName": "Growth", "figure": 0.5, "unit": "", "description": "" }
                  ]
                },
                {
                  "name": "institution_geography",
                  "displayName": "Geography",
                  "values": [
                    { "displayName": "Neighbors", "figure": ["be_wlx", "fr_62", "nl_nb"], "unit": "", "description": "" }
                  ]
                }
              ]
            }
            """;
        AssertSameJson(expected, FindFlanders(view));
    }

    [Fact]
    public void AnEntityStandingNowhereHasNoLocation()
    {
        GameState state = TestWorlds.LoadChangedSmallWorld(world =>
            world["Actor"]!["bel"]!["Entity"]!["army_1"]!["Location"]!["calculated_value"] = "nowhere");
        JsonNode view = SendToPage(state);
        Assert.Null(view["entities"]![0]!["location"]);
    }

    [Fact]
    public void AnUnownedProvinceIsOwnedByNobody()
    {
        JsonNode view = SendToPage(TestWorlds.LoadSmallWorldOwnedBy(OwnedByNobody));
        AssertSameJson("""{ "name": "Nobody", "colour": "#9a9a9a" }""", FindFlanders(view)["owner"]!);
    }

    // written the way the server writes it
    static JsonNode SendToPage(GameState state)
    {
        GameView view = GameViewBuilder.Build(state);
        return JsonSerializer.SerializeToNode(view, GameState.WebNames)!;
    }

    static JsonNode FindFlanders(JsonNode view)
    {
        return view["provinces"]!.AsArray().Single(province => province!["id"]!.GetValue<string>() == "be_vwv")!;
    }

    static void AssertSameJson(string expected, JsonNode sent)
    {
        bool isSame = JsonNode.DeepEquals(JsonNode.Parse(expected), sent);
        Assert.True(isSame, $"the page receives:\n{sent}");
    }
}
