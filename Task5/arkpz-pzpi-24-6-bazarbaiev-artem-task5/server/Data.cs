using Microsoft.EntityFrameworkCore;

public class Account
{
    public bool Blocked { get; set; }
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string KeyHash { get; set; }
}

public class Scale
{
    public bool Disabled { get; set; }
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public required string Label { get; set; }
    public required string KeyHash { get; set; }
}

public class Access
{
    public Guid AccountId { get; set; }
    public Guid ScaleId { get; set; }
}

public class Weighing
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public Guid ScaleId { get; set; }
    public DateTime StartedUtc { get; set; }
}

public class Reading
{
    public Guid Id { get; set; }
    public Guid WeighingId { get; set; }
    public decimal Kg { get; set; }
    public DateTime TakenUtc { get; set; }
}

public class ScaleDb(DbContextOptions<ScaleDb> options) : DbContext(options)
{
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Audit> Events => Set<Audit>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Scale> Scales => Set<Scale>();
    public DbSet<Access> Memberships => Set<Access>();
    public DbSet<Weighing> Sessions => Set<Weighing>();
    public DbSet<Reading> Readings => Set<Reading>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Account>().HasIndex(a => a.KeyHash).IsUnique();
        model.Entity<Scale>().HasIndex(s => s.KeyHash).IsUnique();
        model.Entity<Scale>().HasOne<Account>().WithMany().HasForeignKey(s => s.OwnerId);
        model.Entity<Access>().HasKey(a => new { a.AccountId, a.ScaleId });
        model.Entity<Access>().HasOne<Account>().WithMany().HasForeignKey(a => a.AccountId);
        model.Entity<Access>().HasOne<Scale>().WithMany().HasForeignKey(a => a.ScaleId);

        // A session must reference an existing user–scale pair.
        model.Entity<Weighing>().HasOne<Access>().WithMany()
            .HasForeignKey(w => new { w.AccountId, w.ScaleId }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Weighing>().HasIndex(w => new { w.AccountId, w.StartedUtc });
        model.Entity<Reading>().HasOne<Weighing>().WithOne().HasForeignKey<Reading>(r => r.WeighingId);
        model.Entity<Reading>().Property(r => r.Kg).HasPrecision(6, 3);
        model.Entity<Reading>().ToTable(t => t.HasCheckConstraint("mass_range", "\"Kg\" > 0 AND \"Kg\" <= 300"));
    }
}

public class Policy
{
    public Guid Id { get; set; } = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public int MinDays { get; set; } = 7;
    public int Horizon { get; set; } = 90;
}

public class Audit
{
    public Guid Id { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public required string Action { get; set; }
    public Guid? Target { get; set; }
}
