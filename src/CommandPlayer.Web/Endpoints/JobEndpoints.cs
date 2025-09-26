using System.Text.Json;
using CommandPlayer.Application.Services;

namespace CommandPlayer.Web.Endpoints;

public static class JobEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/state", (CommandPlayerService svc)
            => Results.Json(svc.GetSnapshot()));

        app.MapPost("/start",  async (CommandPlayerService svc) =>
        {
            var ok = await svc.TryStartAsync();
            return ok ? Results.Json(new { ok = true })
                : Results.BadRequest(new { error = "start blocked" });
        });

        app.MapPost("/pause",  (CommandPlayerService svc) => { svc.Pause();  return Results.Json(new { ok = true }); });
        app.MapPost("/resume", (CommandPlayerService svc) =>
        {
            var ok = svc.TryResume();
            return ok ? Results.Json(new { ok = true })
                : Results.BadRequest(new { error = "resume blocked" });
        });

        app.MapPost("/cancel", (CommandPlayerService svc) => { svc.Cancel(); return Results.Json(new { ok = true }); });

        app.MapPost("/toggle", async (HttpContext ctx, CommandPlayerService svc) =>
        {
            using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
            var emergency        = doc.RootElement.TryGetProperty("emergency", out var e)        ? e.GetBoolean()        : (bool?)null;
            var safetyDoorOpen   = doc.RootElement.TryGetProperty("safetyDoorOpen", out var s)   ? s.GetBoolean()        : (bool?)null;
            var cassetteInserted = doc.RootElement.TryGetProperty("cassetteInserted", out var c) ? c.GetBoolean()        : (bool?)null;

            svc.UpdateToggles(emergency, safetyDoorOpen, cassetteInserted);
            return Results.Json(new { ok = true });
        });
    }
}