using Microsoft.EntityFrameworkCore;
using SmartQueue.Api.Models;

namespace SmartQueue.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(e =>
        {
            e.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(100);

            e.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            // /next və növbədəki yer bu iki sütunla axtarır
            e.HasIndex(x => new { x.Status, x.CreatedAt });
        });
    }
}
