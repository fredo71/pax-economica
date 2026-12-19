using System.Text.Json;

public class LoadingTests
{
    [Fact]
    public void SmallWorldLoads()
    {
        GameState world = TestWorlds.LoadSmallWorld();
        Assert.Equal(4, world.Provinces.Count);
    }

    [Fact]
    public void EuropeLoads()
    {
        GameState europe = TestWorlds.LoadEurope();
        Assert.Equal(385, europe.Provinces.Count);
    }

    [Fact]
    public void SmallWorldTicks()
    {
        GameState world = TestWorlds.LoadSmallWorld();
        GameState next = TickRunner.RunTick(world);
        Assert.Equal(1, next.Turn);
    }

    [Theory]
    [InlineData(null, "province Flemish has no owner")]
    [InlineData("""{ "DisplayName": "Owner", "Type": "str", "Formula": "prev.base", "calculated_value": "bel" }""", "owner of province Flemish must be of type ref(actor), not \"str\"")]
    [InlineData("""{ "DisplayName": "Owner", "Type": "ref(actor)", "Formula": "prev.base", "calculated_value": "xyz" }""", "provinces.be_vwv.owner holds xyz, which is not an actor")]
    public void BadProvinceOwnerIsRefused(string? ownerJson, string expectedProblem)
    {
        JsonException refusal = Assert.ThrowsAny<JsonException>(() => TestWorlds.LoadSmallWorldOwnedBy(ownerJson));
        Assert.Contains(expectedProblem, refusal.Message);
    }
}
