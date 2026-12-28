using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public record Sample(double A, double B, double Limit, bool Lb, double Delta, Guid Session);
public static class Lab
{
    static string Key() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/health", async (ScaleDb db) =>
            await db.Database.CanConnectAsync() ? Results.Ok("ready") : Results.StatusCode(503));
        if (Environment.GetEnvironmentVariable("ScaleLab") != "1") return;

        api.MapPost("/lab/profile", async (ScaleDb db) =>
        {
            string key = Key(), device = Key();
            var account = new Account { Id = Guid.NewGuid(), Name = "Lab 05", KeyHash = Digest(key) };
            var scale = new Scale { Id = Guid.NewGuid(), OwnerId = account.Id, Label = "SS-02", KeyHash = Digest(device) };
            db.Add(account);
            db.Add(scale);
            db.Add(new Access { AccountId = account.Id, ScaleId = scale.Id });
            DateTime day = DateTime.UtcNow.Date;
            for (int i = 14; i >= 0; i -= 2)
            {
                foreach (decimal kg in i == 0 ? new[] { 71.8m, 72.2m } : new[] { 72m + i / 10m })
                {
                    var w = new Weighing { Id = Guid.NewGuid(), AccountId = account.Id,
                        ScaleId = scale.Id, StartedUtc = day.AddDays(-i).AddSeconds(-1) };
                    db.Add(w);
                    db.Add(new Reading { WeighingId = w.Id, TakenUtc = day.AddDays(-i), Kg = kg });
                }
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { key, device, userId = account.Id, scaleId = scale.Id });
        });

        api.MapPost("/lab/sample", async Task<IResult> (Sample s, HttpRequest request, ScaleDb db) =>
        {
            string hash = Digest(request.Headers["X-Key"].ToString());
            var session = await db.Sessions.FindAsync(s.Session);
            if (session == null || !await db.Scales.AnyAsync(x => x.Id == session.ScaleId &&
                x.KeyHash == hash && !x.Disabled)) return Results.Unauthorized();
            if (s.A is < 0 or > 50 || s.B is < 0 or > 50 || s.Limit is < 0.01 or > 1 ||
                s.Delta is < 0 or > 1 || DateTime.UtcNow > session.StartedUtc.AddMinutes(9))
                return Results.BadRequest();
            var exe = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "scale.exe" : "scale");
            var start = new ProcessStartInfo(exe) { RedirectStandardOutput = true, UseShellExecute = false };
            foreach (object value in new object[] {s.A, s.B, s.Limit, s.Lb ? 1 : 0, s.Delta, s.Session,
                Guid.NewGuid(), Math.Max(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), new DateTimeOffset(session.StartedUtc).ToUnixTimeSeconds() + 1)})
                start.ArgumentList.Add(Convert.ToString(value, CultureInfo.InvariantCulture)!);
            using var proc = Process.Start(start)!;
            var raw = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0) return Results.Problem("Scale adapter error");
            return Results.Ok(JsonSerializer.Deserialize<JsonElement>(raw));
        });
    }
}
