using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Scale")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Scale first.");
builder.Services.AddDbContext<ScaleDb>(o => o.UseNpgsql(connection));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ScaleDb>();
    if (args.Contains("--sql"))
    {
        Console.Write(db.Database.GenerateCreateScript());
        return;
    }
    await db.Database.EnsureCreatedAsync();
    if (await Maintenance.Run(db, args)) return;
}
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseSwagger();
app.UseSwaggerUI();
var api = app.MapGroup("/api");

// The raw key is returned only once. The database stores its digest.
static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
static Task<Account?> FindUser(ScaleDb db, string key)
{
    var digest = Hash(key);
    return db.Accounts.SingleOrDefaultAsync(a => a.KeyHash == digest && !a.Blocked);
}
static bool Invalid(string? s) => string.IsNullOrWhiteSpace(s) || s.Length > 60;

api.MapPost("/accounts", async Task<IResult> (NameInput input, ScaleDb db) =>
{
    if (Invalid(input.Name)) return Results.BadRequest();
    var key = NewKey();
    var user = new Account { Name = input.Name.Trim(), KeyHash = Hash(key) };
    db.Accounts.Add(user);
    await db.SaveChangesAsync();
    return Results.Json(new Credential(user.Id, key), statusCode: 201);
}).Produces<Credential>(201).Produces(400);

api.MapPost("/scales", async Task<IResult> ([FromHeader(Name="X-Key")] string key,
    NameInput input, ScaleDb db) =>
{
    var user = await FindUser(db, key);
    if (user == null) return Results.Unauthorized();
    if (Invalid(input.Name)) return Results.BadRequest();
    var secret = NewKey();
    var scale = new Scale { Label = input.Name.Trim(), KeyHash = Hash(secret), OwnerId = user.Id };
    db.Scales.Add(scale);
    db.Memberships.Add(new Access { AccountId = user.Id, ScaleId = scale.Id });
    await db.SaveChangesAsync();
    return Results.Json(new Credential(scale.Id, secret), statusCode: 201);
}).Produces<Credential>(201).Produces(400).Produces(401);

api.MapPut("/scales/{scaleId:guid}/members/{accountId:guid}", async Task<IResult> (
    [FromHeader(Name="X-Key")] string key, Guid scaleId, Guid accountId, ScaleDb db) =>
{
    var user = await FindUser(db, key);
    if (user == null) return Results.Unauthorized();
    if (!await db.Scales.AnyAsync(s => s.Id == scaleId && s.OwnerId == user.Id)
        || !await db.Accounts.AnyAsync(a => a.Id == accountId)) return Results.NotFound();
    await db.Database.ExecuteSqlInterpolatedAsync(
        $"INSERT INTO \"Memberships\" (\"AccountId\", \"ScaleId\") VALUES ({accountId}, {scaleId}) ON CONFLICT DO NOTHING");
    return Results.NoContent();
}).Produces(204).Produces(401).Produces(404);

api.MapPost("/scales/{scaleId:guid}/sessions", async Task<IResult> (
    [FromHeader(Name="X-Key")] string key, Guid scaleId, ScaleDb db) =>
{
    var user = await FindUser(db, key);
    if (user == null) return Results.Unauthorized();
    if (!await db.Scales.AnyAsync(s => s.Id == scaleId && !s.Disabled)) return Results.NotFound();
    if (await db.Memberships.FindAsync(user.Id, scaleId) == null) return Results.NotFound();
    var session = new Weighing { AccountId = user.Id, ScaleId = scaleId, StartedUtc = DateTime.UtcNow };
    db.Sessions.Add(session);
    await db.SaveChangesAsync();
    return Results.Json(session, statusCode: 201);
}).Produces<Weighing>(201).Produces(401).Produces(404);

api.MapPost("/readings", async Task<IResult> ([FromHeader(Name="X-Key")] string key,
    Reading input, ScaleDb db) =>
{
    var digest = Hash(key);
    var scale = await db.Scales.SingleOrDefaultAsync(s => s.KeyHash == digest && !s.Disabled);
    if (scale == null) return Results.Unauthorized();
    var session = await db.Sessions.FindAsync(input.WeighingId);
    if (session != null && !await db.Accounts.AnyAsync(a => a.Id == session.AccountId && !a.Blocked)) return Results.NotFound();
    if (session == null || session.ScaleId != scale.Id) return Results.NotFound();
    if (input.Id == Guid.Empty || input.Kg is <= 0 or > 300 || decimal.Round(input.Kg, 3) != input.Kg
        || input.TakenUtc.Kind != DateTimeKind.Utc || input.TakenUtc < session.StartedUtc
        || input.TakenUtc > session.StartedUtc.AddMinutes(10) || input.TakenUtc > DateTime.UtcNow.AddSeconds(5))
        return Results.BadRequest();

    // PostgreSQL timestamps have microsecond precision.
    input.TakenUtc = input.TakenUtc.AddTicks(-(input.TakenUtc.Ticks % 10));
    db.Readings.Add(input);
    try
    {
        await db.SaveChangesAsync();
        return Results.Json(input, statusCode: 201);
    }
    catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23505" })
    {
        // A retry can arrive concurrently. The unique constraint decides which insert wins.
        db.ChangeTracker.Clear();
        var old = await db.Readings.FindAsync(input.Id);
        if (old != null && old.WeighingId == input.WeighingId && old.Kg == input.Kg
            && old.TakenUtc == input.TakenUtc) return Results.Ok(old);
        return Results.Conflict();
    }
}).Produces<Reading>(201).Produces<Reading>().Produces(400).Produces(401).Produces(404).Produces(409);

api.MapGet("/readings", async Task<IResult> ([FromHeader(Name="X-Key")] string key,
    ScaleDb db, int skip = 0, int take = 50) =>
{
    var user = await FindUser(db, key);
    if (user == null) return Results.Unauthorized();
    if (skip < 0 || take is < 1 or > 100) return Results.BadRequest();
    var query = from r in db.Readings.AsNoTracking()
                join s in db.Sessions on r.WeighingId equals s.Id
                where s.AccountId == user.Id
                orderby r.TakenUtc descending, r.Id
                select r;
    return Results.Ok(await query.Skip(skip).Take(take).ToListAsync());
}).Produces<Reading[]>().Produces(400).Produces(401);

api.MapDelete("/readings/{id:guid}", async Task<IResult> (
    [FromHeader(Name="X-Key")] string key, Guid id, ScaleDb db) =>
{
    var user = await FindUser(db, key);
    if (user == null) return Results.Unauthorized();
    var count = await db.Readings.Where(r => r.Id == id && db.Sessions.Any(s =>
        s.Id == r.WeighingId && s.AccountId == user.Id)).ExecuteDeleteAsync();
    return count == 0 ? Results.NotFound() : Results.NoContent();
}).Produces(204).Produces(401).Produces(404);

Lab.Map(api);
Admin.Map(api, app.Configuration);
api.MapGet("/analysis", async Task<IResult> ([FromHeader(Name="X-Key")] string key,
    ScaleDb db, double? heightM, double? targetKg, string zone = "UTC",
    string unit = "kg", string lang = "uk") =>
{
    var user = await FindUser(db, key);
    if (user == null) return Results.Unauthorized();
    if (unit is not ("kg" or "lb") || lang is not ("uk" or "en")
        || (heightM.HasValue && !(heightM is >= 0.3 and <= 3))
        || (targetKg.HasValue && !(targetKg is > 0 and <= 300))) return Results.BadRequest();

    if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var tz)) return Results.BadRequest();
    var now = DateTime.UtcNow;
    var start = now.AddDays(-30);
    var rows = await (from r in db.Readings.AsNoTracking()
                      join s in db.Sessions on r.WeighingId equals s.Id
                      where s.AccountId == user.Id && r.TakenUtc >= start && r.TakenUtc <= now
                      select r).ToListAsync();
    var policy = await db.Policies.SingleOrDefaultAsync() ?? new Policy();
    return Results.Ok(Statistics.Build(rows, now, tz, heightM, targetKg, unit, lang, policy));
}).Produces<Summary>().Produces(400).Produces(401);

app.Run();

record NameInput(string Name);
record Credential(Guid Id, string Key);
