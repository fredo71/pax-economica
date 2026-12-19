public static class Api
{
    public static void AddApi( WebApplication app)
    {
        app.MapPost("/api/game", CreateGame);
        app.MapGet("/api/game/{token:guid}", GetGameView);
        app.MapPost("/api/game/{token:guid}/tick", RunTick);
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
}
