using CommandPlayer.Application.Services;

namespace CommandPlayer.Web.Endpoints;

public static class JobEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/state", (CommandPlayerService svc)
            => Results.Json(svc.GetSnapshot()));

        app.MapPost("/start", async (CommandPlayerService svc) =>
        {
            await svc.StartAsync();
            return Results.Json(new { ok = true });
        });
        app.MapPost("/pause", (CommandPlayerService svc) =>
        {
            svc.Pause();
            return Results.Json(new { ok = true });
        });
        app.MapPost("/resume", (CommandPlayerService svc) =>
        {
            svc.Resume();
            return Results.Json(new { ok = true });
        });
        app.MapPost("/cancel", (CommandPlayerService svc) =>
        {
            svc.Cancel();
            return Results.Json(new { ok = true });
        });
    }
}