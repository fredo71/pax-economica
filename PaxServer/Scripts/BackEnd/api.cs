public static class Api
{
    public static void AddApi( WebApplication app)
    {
        app.MapPost("/api/game", CreateGame);
        app.MapGet("/api/game/{token:guid}", GetGameView);
        app.MapPost("/api/game/{token:guid}/tick", RunTick);
        app.MapGet("/api/game/{token:guid}/actions", ListActions);
        app.MapPost("/api/game/{token:guid}/action", RunAction);
    }

    public static Guid CreateGame(GameManager gameManager)
    {
        return gameManager.CreateGame();
    }

    public static IResult GetGameView(Guid token, GameManager gameManager)
    {
        Game? game = gameManager.FindGame(token);
        if (game == null) return Results.NotFound();
        GameView view = GameViewBuilder.Build(game.State);
        return Results.Ok(view);
    }

    public static IResult RunTick(Guid token, GameManager gameManager)
    {
        Game? game = gameManager.FindGame(token);
        if (game == null) return Results.NotFound();
        gameManager.RunTick(game);
        return Results.Ok();
    }

    // holder is the path of what was clicked: ?holder=actors.fra.entities.army_1
    public static IResult ListActions(Guid token, string holder, GameManager gameManager)
    {
        Game? game = gameManager.FindGame(token);
        if (game == null) return Results.NotFound();
        List<ActionView>? actions = ActionLister.ListActions(game.State, holder);
        if (actions == null) return Results.BadRequest(new Refusal($"there is no {holder} in this game"));
        return Results.Ok(actions);
    }

    public static IResult RunAction(Guid token, ActionOrder order, GameManager gameManager)
    {
        Game? game = gameManager.FindGame(token);
        if (game == null) return Results.NotFound();
        List<string> problems = [];
        gameManager.RunAction(game, order, problems);
        bool isRefused = problems.Count > 0;
        if (isRefused) return Results.BadRequest(new Refusal(string.Join("\n", problems)));
        return Results.Ok();
    }
}

// why a request was refused, for the page to show the player
public record Refusal(string Message);
