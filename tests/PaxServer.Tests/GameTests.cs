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
                string ownerTag = ((ActorResult)start.FindProvinceOwner(provinceId)).ActorTag;
                bool isOwned = ownerTag == actorTag;
                if (isOwned) expected += ReadFigure(start, $"provinces.{provinceId}.institution_economy_province.gdp");
            }
            double nationGdp = ReadFigure(next, $"actors.{actorTag}.institution_nation.gdp");
            Assert.Equal(expected, nationGdp, FigurePrecision);
        }
    }

    [Theory]
    [InlineData("nobody", "prev.base", "nobody")]
    [InlineData("bel", "actors.fra", "fra")]
    [InlineData("bel", "actors.fra if prev.base == actors.bel else prev.base", "fra")]
    public void OwnerFormulaDecidesTheNextOwner(string startTag, string formula, string expectedTag)
    {
        string ownerJson = $$"""{ "DisplayName": "Owner", "Type": "ref(actor)", "Formula": "{{formula}}", "calculated_value": "{{startTag}}" }""";
        GameState start = TestWorlds.LoadSmallWorldOwnedBy(ownerJson);
        GameState next = TickRunner.RunTick(start);
        Assert.Equal(startTag, FormulaProbe.RequireAnswer(start, "ref(actor)", "provinces.be_vwv.owner"));
        Assert.Equal(expectedTag, FormulaProbe.RequireAnswer(next, "ref(actor)", "provinces.be_vwv.owner"));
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

    // the two armies of europe.json are put on be_vwv (or the French one is left in France), then the rule is asked
    // who owns it next. the Belgian army is made the stronger one
    [Theory]
    [InlineData("be_vwv", "fr_45", "fra", "bel")]
    [InlineData("be_vwv", "fr_45", "bel", "bel")]
    [InlineData("be_vwv", "be_vwv", "bel", "bel")]
    [InlineData("be_vwv", "be_vwv", "fra", "fra")]
    [InlineData("be_vwv", "be_vwv", "nld", "bel")]
    [InlineData("fr_45", "fr_45", "nld", "nld")]
    public void AProvinceGoesToTheArmyNobodyDefendsItFrom(string belgianLocation, string frenchLocation, string ownerTag, string expectedTag)
    {
        GameState europe = TestWorlds.LoadEurope();
        europe.FindEntity("bel.army_1")!.Location.CalculatedValue = new ProvinceResult(belgianLocation);
        europe.FindEntity("fra.army_1")!.Location.CalculatedValue = new ProvinceResult(frenchLocation);
        europe.FindValue("actors.bel.entities.army_1.institution_army.strength")!.CalculatedValue = new NumberResult(20000);
        europe.FindValue("actors.fra.entities.army_1.institution_army.strength")!.CalculatedValue = new NumberResult(10000);
        string nextOwner = FormulaProbe.RequireAnswer(europe, "ref(actor)", $"occupier(provinces.be_vwv, actors.{ownerTag})");
        Assert.Equal(expectedTag, nextOwner);
    }

    // Belgium and France each raise one army a turn until they hold three
    [Fact]
    public void NationsRaiseArmiesUpToTheirLimit()
    {
        GameState state = TestWorlds.LoadEurope();
        for (int tick = 0; tick < TicksToRun; tick++)
        {
            state = TickRunner.RunTick(state);
            int expectedCount = Math.Min(2 * (state.Turn + 1), 6);
            Assert.Equal(expectedCount, state.ListEntityIds().Count);
        }
        Assert.Equal(["bel.army_1", "bel.army_2", "bel.army_3", "fra.army_1", "fra.army_2", "fra.army_3"], state.ListEntityIds());
    }

    // a province changes hands exactly when foreign armies stand there without one of the owner's. the first Belgian
    // army wanders over the borders, so the run must see at least one conquest
    [Fact]
    public void ProvincesChangeHandsOnlyUnderAForeignArmy()
    {
        GameState state = TestWorlds.LoadEurope();
        int conquests = 0;
        for (int tick = 0; tick < TicksToRun; tick++)
        {
            GameState next = TickRunner.RunTick(state);
            foreach (string provinceId in state.ListProvinceIds())
            {
                List<string> armyOwners = [.. state.ListEntityIds().Where(entityId => IsStandingOn(state, entityId, provinceId)).Select(state.FindEntityOwner)];
                string before = ((ActorResult)state.FindProvinceOwner(provinceId)).ActorTag;
                string after = ((ActorResult)next.FindProvinceOwner(provinceId)).ActorTag;
                bool isInvaded = armyOwners.Count > 0 && !armyOwners.Contains(before);
                if (isInvaded) Assert.Contains(after, armyOwners);
                else Assert.Equal(before, after);
                if (after != before) conquests++;
            }
            state = next;
        }
        Assert.True(conquests > 0, $"no province changed hands in {TicksToRun} turns");
    }

    static bool IsStandingOn(GameState state, string entityId, string provinceId)
    {
        return ((ProvinceResult)state.FindEntityLocation(entityId)).ProvinceId == provinceId;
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
