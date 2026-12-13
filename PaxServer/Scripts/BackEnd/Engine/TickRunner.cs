public static class TickRunner
{
    public static GameState RunTick(GameState previousGameState)
    {
        GameState nextGameState = previousGameState.Copy();
        List<Value> valuesToFill = nextGameState.GetValues();
        foreach (Value value in valuesToFill)
        {
            // reads only previousGameState, so the order values are filled in never matters (§1)
            value.CalculatedValue = FormulaEvaluator.Evaluate(previousGameState, value);
        }
        RemoveDestroyedEntities(nextGameState);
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
}
