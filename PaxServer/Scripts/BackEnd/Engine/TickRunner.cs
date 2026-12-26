public static class TickRunner
{
    // a rule whose count never goes back to 0 would otherwise fill the game
    const int MaximumEntitiesPerNation = 100;

    public static GameState RunTick(GameState previousGameState)
    {
        GameState nextGameState = previousGameState.Copy();
        List<Value> valuesToFill = nextGameState.GetValues();
        foreach (Value value in valuesToFill)
        {
            if (value.IsChangeable) continue;
            // reads only previousGameState, so the order values are filled in never matters (§1)
            value.CalculatedValue = FormulaEvaluator.Evaluate(previousGameState, value);
        }
        RemoveDestroyedEntities(nextGameState);
        CreateEntities(nextGameState);
        nextGameState.AdvanceTurn();
        return nextGameState;
    }

    // after every value is filled, so an entity's last turn still counts for everything that reads it
    static void RemoveDestroyedEntities(GameState nextGameState)
    {
        foreach (string entityId in nextGameState.ListEntityIds())
        {
            Value? check = nextGameState.FindEntity(entityId)!.DestructionCheck;
            bool isDestroyed = check?.CalculatedValue is BooleanResult { IsTrue: true };
            if (isDestroyed) nextGameState.RemoveEntity(entityId);
        }
    }

    // after every value is filled, so a new entity keeps its template's figures until its formulas run next turn
    static void CreateEntities(GameState nextGameState)
    {
        foreach (string actorTag in nextGameState.ListActorTags())
        {
            Actor actor = nextGameState.Actors[actorTag];
            foreach (string ruleName in actor.Creates.Keys.Order(StringComparer.Ordinal))
            {
                CreationRule rule = actor.Creates[ruleName];
                int count = LimitCount(rule.CountValue, actor.Entities.Count);
                for (int created = 0; created < count; created++)
                {
                    nextGameState.AddEntity(actorTag, ruleName, rule.Template, rule.LocationValue.CalculatedValue);
                }
            }
        }
    }

    // how many the rule may really create: none when its count is negative, and never past the nation's maximum. both log
    static int LimitCount(Value countValue, int entitiesHeld)
    {
        double wanted = ((NumberResult)countValue.CalculatedValue).Figure;
        if (wanted < 0)
        {
            NoticeLog.Write($"{countValue.Path}: gives {wanted}, so nothing is created");
            return 0;
        }

        int room = Math.Max(0, MaximumEntitiesPerNation - entitiesHeld);
        if (wanted > room)
        {
            NoticeLog.Write($"{countValue.Path}: gives {wanted}, but only {room} are created: a nation holds {MaximumEntitiesPerNation} entities at most");
            return room;
        }
        return (int)wanted;
    }
}
