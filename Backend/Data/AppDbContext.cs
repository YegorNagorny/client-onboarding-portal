using Microsoft.EntityFrameworkCore;
using Backend.Models;

namespace Backend.Data;

public class AppDbContext : DbContext
{
    public DbSet<Customer> Customers { get; set; } = null!;
    public DbSet<SupplyLocation> SupplyLocations { get; set; } = null!;
    public DbSet<WebhookDelivery> WebhookDeliveries { get; set; } = null!;

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Customer>()
            .HasMany(c => c.SupplyLocations)
            .WithOne(s => s.Customer)
            .HasForeignKey(s => s.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        // Per ADR-002 a Customer may pre-exist if it came in via a CRM-deal-won
        // webhook. The CRM Customer ID is unique within the portal — at most
        // one portal Customer per CRM Customer — but the field is nullable for
        // self-service registrations that never touched the CRM.
        modelBuilder.Entity<Customer>()
            .HasIndex(c => c.CrmCustomerId)
            .HasFilter("\"CrmCustomerId\" IS NOT NULL")
            .IsUnique();

        // Webhook idempotency: one row per (Source, ExternalId).
        modelBuilder.Entity<WebhookDelivery>()
            .HasIndex(w => new { w.Source, w.ExternalId })
            .IsUnique();
    }
}
