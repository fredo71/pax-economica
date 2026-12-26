using Microsoft.Extensions.Caching.Memory;

public class GameManager
{
    static readonly TimeSpan IdleLifetime = TimeSpan.FromMinutes(30);
    readonly MemoryCache games = new(new MemoryCacheOptions());

    public Guid CreateGame()
    {
        Guid token = Guid.NewGuid();
        Game game = new() { State = GameStateBuilder.Build() };
        MemoryCacheEntryOptions expiry = new() { SlidingExpiration = IdleLifetime };
        games.Set(token, game, expiry);
        return token;
    }

    // null once the game has gone unused for IdleLifetime; every find restarts that countdown
    public Game? FindGame(Guid token)
    {
        games.TryGetValue(token, out Game? game);
        return game;
    }

    // reading needs no lock: a tick or an action builds a whole new state and swaps it in with one assignment
    public void RunTick(Game game)
    {
        lock (game.ChangeLock)
        {
            game.State = TickRunner.RunTick(game.State);
        }
    }

    // a refused order leaves the game as it was, and its reasons in problems
    public void RunAction(Game game, ActionOrder order, List<string> problems)
    {
        lock (game.ChangeLock)
        {
            GameState? changedState = ActionRunner.RunAction(game.State, order, problems);
            if (changedState != null) game.State = changedState;
        }
    }
}

public class Game
{
    public required GameState State;
    public readonly Lock ChangeLock = new();      // one tick or action at a time: two at once would both start from the same state, and one would be lost
}
