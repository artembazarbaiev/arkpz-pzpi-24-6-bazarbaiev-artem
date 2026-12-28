using System.Data;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

public record Snapshot(int Version, Account[] Accounts, Scale[] Scales, Access[] Memberships,
    Weighing[] Sessions, Reading[] Readings, Policy[] Policies, Audit[] Events);

public static class Maintenance
{
    public static async Task<bool> Run(ScaleDb db, string[] args)
    {
        if (args.Length == 0 || args[0] is not ("backup" or "restore" or "demo")) return false;
        if (args[0] == "demo")
        {
            await Seed(db);
            return true;
        }
        var secret = Environment.GetEnvironmentVariable("ScaleBackupKey");
        if (args.Length != 2 || secret is not { Length: >= 32 })
            throw new InvalidOperationException("Provide file path and random ScaleBackupKey (32+ chars).");
        using var aes = new AesGcm(SHA256.HashData(Encoding.UTF8.GetBytes(secret)), 16);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        if (args[0] == "backup")
        {
            var data = new Snapshot(1, await db.Accounts.ToArrayAsync(), await db.Scales.ToArrayAsync(),
                await db.Memberships.ToArrayAsync(), await db.Sessions.ToArrayAsync(),
                await db.Readings.ToArrayAsync(), await db.Policies.ToArrayAsync(), await db.Events.ToArrayAsync());
            var plain = JsonSerializer.SerializeToUtf8Bytes(data);
            byte[] nonce = RandomNumberGenerator.GetBytes(12), tag = new byte[16], cipher = new byte[plain.Length];
            aes.Encrypt(nonce, plain, cipher, tag);
            await using var file = new FileStream(args[1], FileMode.CreateNew);
            file.Write(nonce);
            file.Write(tag);
            await file.WriteAsync(cipher);
            db.Events.Add(new Audit { Action = "backup" });
        }
        else
        {
            var bytes = await File.ReadAllBytesAsync(args[1]);
            if (bytes.Length <= 28) throw new InvalidDataException("Invalid snapshot.");
            byte[] plain = new byte[bytes.Length - 28];
            aes.Decrypt(bytes.AsSpan(0,12), bytes.AsSpan(28), bytes.AsSpan(12,16), plain);
            var data = JsonSerializer.Deserialize<Snapshot>(plain);
            if (data?.Version != 1) throw new InvalidDataException("Unsupported snapshot.");
            if (await db.Accounts.AnyAsync() || await db.Policies.AnyAsync() || await db.Events.AnyAsync())
                throw new InvalidOperationException("Restore requires an empty database.");
            db.AddRange(data.Accounts);
            db.AddRange(data.Scales);
            db.AddRange(data.Memberships);
            db.AddRange(data.Sessions);
            db.AddRange(data.Readings);
            db.AddRange(data.Policies);
            db.AddRange(data.Events);
            db.Events.Add(new Audit { Action = "restore" });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Console.WriteLine(args[0] + " OK");
        return true;
    }

    // Synthetic series: 8 days over 14 calendar intervals; last median 72 kg.
    private static async Task Seed(ScaleDb db)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var user = new Account { Id = Guid.NewGuid(), Name = "Demo",
            KeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) };
        var scale = new Scale { Id = Guid.NewGuid(), Label = "Demo", OwnerId = user.Id,
            KeyHash = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) };
        db.Add(user);
        db.Add(scale);
        db.Add(new Access { AccountId = user.Id, ScaleId = scale.Id });
        for (int i = 0; i <= 14; i += 2)
        {
            foreach (var delta in i == 0 ? new decimal[] { -0.2m, 0.2m } : new decimal[] { 0 })
            {
                var at = DateTime.UtcNow.Date.AddDays(-i);
                var session = new Weighing { Id = Guid.NewGuid(), AccountId = user.Id, ScaleId = scale.Id,
                    StartedUtc = at.AddSeconds(-1) };
                db.Add(session);
                db.Add(new Reading { WeighingId = session.Id, Kg = 72m + i * 0.1m + delta, TakenUtc = at });
            }
        }
        await db.SaveChangesAsync();
        Console.WriteLine("DEMO_KEY=" + key);
    }
}
