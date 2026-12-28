using Microsoft.EntityFrameworkCore;

public class Account
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string KeyHash { get; set; }
}

public class Scale
{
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
