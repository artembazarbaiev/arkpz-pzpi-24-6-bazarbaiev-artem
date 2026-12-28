using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Security.Cryptography.X509Certificates;

public record Settings(int MinDays, int Horizon)
{
    public bool Valid() => MinDays is >= 2 and <= 28 && Horizon is >= 1 and <= 90;
}

public static class Admin
{
    public static void Map(RouteGroupBuilder api, IConfiguration config)
    {
        var admin = api.MapGroup("/admin");
        var expected = config["ScaleAdminKey"];
        if (expected is not { Length: >= 32 })
            throw new InvalidOperationException("Set ScaleAdminKey (at least 32 characters).");

        admin.AddEndpointFilter(async (context, next) =>
        {
            var provided = context.HttpContext.Request.Headers["X-Admin"].ToString();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided),
                Encoding.UTF8.GetBytes(expected))) return Results.Unauthorized();
            return await next(context);
        });
        admin.MapGet("/accounts", ([FromHeader(Name="X-Admin")] string token, ScaleDb db) =>
            db.Accounts.Select(a => new { a.Id, a.Name, a.Blocked }).ToListAsync());
        admin.MapGet("/scales", ([FromHeader(Name="X-Admin")] string token, ScaleDb db) =>
            db.Scales.Select(s => new { s.Id, s.Label, s.Disabled }).ToListAsync());

        admin.MapPut("/accounts/{id:guid}", async Task<IResult> (
            [FromHeader(Name="X-Admin")] string token, Guid id, bool blocked, ScaleDb db) =>
        {
            var user = await db.Accounts.FindAsync(id);
            if (user == null) return Results.NotFound();
            user.Blocked = blocked;
            string action = blocked ? "block" : "unblock";
            db.Events.Add(new Audit { Action = action, Target = id });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Produces(204).Produces(404);

        admin.MapPut("/scales/{id:guid}", async Task<IResult> (
            [FromHeader(Name="X-Admin")] string token, Guid id, bool disabled, ScaleDb db) =>
        {
            var scale = await db.Scales.FindAsync(id);
            if (scale == null) return Results.NotFound();
            scale.Disabled = disabled;
            db.Events.Add(new Audit { Action = disabled ? "disable" : "enable", Target = id });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Produces(204).Produces(404);

        admin.MapGet("/settings", async ([FromHeader(Name="X-Admin")] string token, ScaleDb db) =>
        {
            var p = await db.Policies.SingleOrDefaultAsync() ?? new Policy();
            return new Settings(p.MinDays, p.Horizon);
        });
        admin.MapPut("/settings", async Task<IResult> (
            [FromHeader(Name="X-Admin")] string token, Settings input, ScaleDb db) =>
        {
            if (!input.Valid()) return Results.BadRequest();
            var p = await db.Policies.SingleOrDefaultAsync();
            if (p == null) { p = new Policy(); db.Policies.Add(p); }
            p.MinDays = input.MinDays;
            p.Horizon = input.Horizon;
            db.Events.Add(new Audit { Action = $"settings {p.MinDays}/{p.Horizon}" });
            await db.SaveChangesAsync();
            return Results.Ok(input);
        }).Produces<Settings>().Produces(400);
        admin.MapGet("/events", ([FromHeader(Name="X-Admin")] string token, ScaleDb db) =>
            db.Events.OrderByDescending(e => e.AtUtc).Take(100).ToListAsync());
        admin.MapGet("/certificate", ([FromHeader(Name="X-Admin")] string token) =>
        {
            var cert = config.GetSection("Kestrel:Certificates:Default");
            if (string.IsNullOrEmpty(cert["Path"])) return Results.NoContent();
            try
            {
                using var x = new X509Certificate2(cert["Path"]!, cert["Password"]);
                return Results.Ok(new { x.Thumbprint, ExpiresUtc = x.NotAfter.ToUniversalTime() });
            }
            catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException)
            {
                return Results.Problem("Cannot read configured certificate.");
            }
        }).Produces(204).Produces(200).Produces(500);
    }
}
