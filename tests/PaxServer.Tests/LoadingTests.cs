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
}
