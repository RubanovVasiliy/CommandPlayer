using System.Text.Json;
using CommandPlayer.Application.Contracts;
using CommandPlayer.Application.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace CommandPlayer.Web.Endpoints;

public static class JobEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/state", (CommandPlayerService svc) => Results.Json(svc.GetSnapshot()));

        app.MapPost("/start",  async (CommandPlayerService svc) => Results.Json(new { ok = await svc.TryStartAsync() }));
        app.MapPost("/pause",  (CommandPlayerService svc)       => { svc.Pause();  return Results.Json(new { ok = true }); });
        app.MapPost("/resume", (CommandPlayerService svc)       =>
        {
            var ok = svc.TryResume();
            return ok ? Results.Json(new { ok = true }) : Results.BadRequest(new { error = "resume blocked" });
        });
        app.MapPost("/cancel", (CommandPlayerService svc) => { svc.Cancel(); return Results.Json(new { ok = true }); });
        app.MapPost("/informed", (CommandPlayerService svc) => { svc.AcknowledgeError(); return Results.Json(new { ok = true }); });

        // Обновление тоглов и сенсоров одной точкой
        app.MapPost("/toggle", async (HttpContext ctx, IRuntimeStateStore store) =>
        {
            using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
            bool? emergencyButton = doc.RootElement.TryGetProperty("emergency", out var e)         ? e.GetBoolean()  : (bool?)null;
            bool? safetyDoorOpen  = doc.RootElement.TryGetProperty("safetyDoorOpen", out var s)    ? s.GetBoolean()  : (bool?)null;
            bool? cassette        = doc.RootElement.TryGetProperty("cassetteInserted", out var c)  ? c.GetBoolean()  : (bool?)null;
            bool? serialErr       = doc.RootElement.TryGetProperty("serialPortError", out var sp)  ? sp.GetBoolean() : (bool?)null;
            int?  s1              = doc.RootElement.TryGetProperty("sensor1", out var j1) && j1.TryGetInt32(out var v1) ? v1 : (int?)null;
            int?  s2              = doc.RootElement.TryGetProperty("sensor2", out var j2) && j2.TryGetInt32(out var v2) ? v2 : (int?)null;
            int?  s3              = doc.RootElement.TryGetProperty("sensor3", out var j3) && j3.TryGetInt32(out var v3) ? v3 : (int?)null;

            store.Update(emergencyButton: emergencyButton, safetyDoorOpen: safetyDoorOpen, cassetteInserted: cassette,
                         serialPortError: serialErr, sensor1: s1, sensor2: s2, sensor3: s3);
            return Results.Json(new { ok = true });
        });
    }
}
