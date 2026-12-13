using System.Text.Json;

// the whole of europe.json ticked: properties that must hold for any seed and any turn, so none of these answers was
// copied from the engine
public class GameTests
{
    const int TicksToRun = 15;
    const double FigurePrecision = 6;

    [Fact]
    public void SameSeedGivesTheSameGame()
    {
        string firstRun = DescribeAfterTicks(TestWorlds.LoadEurope(), TicksToRun);
        string secondRun = DescribeAfterTicks(TestWorlds.LoadEurope(), TicksToRun);
        Assert.Equal(firstRun, secondRun);
    }

    // a failure means some state lives outside the document, which would break saving a game
    [Fact]
    public void SavingAndReloadingBetweenTicksChangesNothing()
    {
        GameState ticked = TestWorlds.LoadEurope();
        ticked = TickRunner.RunTick(ticked);
        ticked = TickRunner.RunTick(ticked);

        GameState reloaded = TestWorlds.LoadEurope();
        reloaded = TickRunner.RunTick(reloaded);
        string saved = JsonSerializer.Serialize(reloaded, GameState.WebNames);
        reloaded = JsonSerializer.Deserialize<GameState>(saved, GameState.WebNames)!;
        reloaded = TickRunner.RunTick(reloaded);

        string tickedJson = JsonSerializer.Serialize(ticked, GameState.WebNames);
        string reloadedJson = JsonSerializer.Serialize(reloaded, GameState.WebNames);
        Assert.Equal(tickedJson, reloadedJson);
    }

    // institution_nation.gdp reads the turn before, so after a tick it holds the sum of the start's figures
    [Fact]
    public void EveryNationsGdpIsTheSumOfItsProvinces()
    {
        GameState start = TestWorlds.LoadEurope();
        GameState next = TickRunner.RunTick(start);
        foreach (string actorTag in start.ListActorTags())
        {
            double expected = 0;
            foreach (string provinceId in start.ListProvinceIds())
            {
                bool isOwned = start.FindProvinceOwner(provinceId) == actorTag;
                if (isOwned) expected += ReadFigure(start, $"provinces.{provinceId}.institution_economy_province.gdp");
            }
            double nationGdp = ReadFigure(next, $"actors.{actorTag}.institution_nation.gdp");
            Assert.Equal(expected, nationGdp, FigurePrecision);
        }
    }

    // against a breadth-first search written here: the step is a neighbour one closer to the goal, or the start itself
    // when the goal cannot be reached
    [Theory]
    [InlineData("be_vwv")]
    [InlineData("fr_45")]
    public void NextStepIsOneProvinceCloser(string startId)
    {
        GameState europe = TestWorlds.LoadEurope();
        Dictionary<string, int> distances = MeasureDistances(europe, startId);
        foreach (string goalId in ChooseGoals(europe, startId))
        {
            string step = FormulaProbe.RequireAnswer(europe, "ref(province)", $"next_step(provinces.{startId}, provinces.{goalId})");
            bool isReachable = distances.ContainsKey(goalId);
            if (!isReachable)
            {
                Assert.Equal(startId, step);
                continue;
            }
            if (goalId == startId)
            {
                Assert.Equal(startId, step);
                continue;
            }
            Dictionary<string, int> fromGoal = MeasureDistances(europe, goalId);
            Assert.Contains(step, ReadNeighbours(europe, startId));
            Assert.Equal(fromGoal[startId] - 1, fromGoal[step]);
        }
    }

    // armies only ever move to a neighbour of where they stood, or stay
    [Fact]
    public void ArmiesWalkFromNeighbourToNeighbour()
    {
        GameState state = TestWorlds.LoadEurope();
        for (int tick = 0; tick < TicksToRun; tick++)
        {
            GameState next = TickRunner.RunTick(state);
            foreach (string entityId in state.ListEntityIds())
            {
                string before = ((ProvinceResult)state.FindEntityLocation(entityId)).ProvinceId;
                string after = ((ProvinceResult)next.FindEntityLocation(entityId)).ProvinceId;
                bool stayed = before == after;
                if (!stayed) Assert.Contains(after, ReadNeighbours(state, before));
            }
            state = next;
        }
    }

    // every province would take most of a minute, each search running in the formula language: every eighth one
    // instead, the start itself, and Cyprus, which no land route reaches
    static List<string> ChooseGoals(GameState state, string startId)
    {
        const int GoalSpacing = 8;
        const string UnreachableId = "cy_01";
        List<string> provinceIds = state.ListProvinceIds();
        List<string> goals = [.. provinceIds.Where((provinceId, index) => index % GoalSpacing == 0)];
        goals.Add(startId);
        goals.Add(UnreachableId);
        return goals;
    }

    static string DescribeAfterTicks(GameState state, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            state = TickRunner.RunTick(state);
        }
        return JsonSerializer.Serialize(state, GameState.WebNames);
    }

    static double ReadFigure(GameState state, string path)
    {
        Value value = state.FindValue(path)!;
        return ((NumberResult)value.CalculatedValue).Figure;
    }

    static List<string> ReadNeighbours(GameState state, string provinceId)
    {
        Value neighbours = state.FindValue($"provinces.{provinceId}.institution_geography.neighbors")!;
        ListResult list = (ListResult)neighbours.CalculatedValue;
        return [.. list.Items.Select(item => ((ProvinceResult)item).ProvinceId)];
    }

    // steps from the start to every province it can reach
    static Dictionary<string, int> MeasureDistances(GameState state, string startId)
    {
        Dictionary<string, int> distances = new() { [startId] = 0 };
        Queue<string> frontier = new([startId]);
        while (frontier.Count > 0)
        {
            string here = frontier.Dequeue();
            foreach (string there in ReadNeighbours(state, here))
            {
                bool isNew = distances.TryAdd(there, distances[here] + 1);
                if (isNew) frontier.Enqueue(there);
            }
        }
        return distances;
    }
}
