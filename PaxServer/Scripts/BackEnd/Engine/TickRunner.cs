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
        nextGameState.AdvanceTurn();
        return nextGameState;
    }
}
