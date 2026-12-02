using Ioscm.Core.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace IoSCM.Data;   // keep whatever namespace the file already uses

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext(options)
{
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<PreExpiryEmailLog> PreExpiryEmailLogs => Set<PreExpiryEmailLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Member>(e =>
        {
            e.HasKey(m => m.UserId);
            e.Property(m => m.UserId).HasMaxLength(450);
            e.Property(m => m.Grade).HasConversion<string>().HasMaxLength(30);
            e.HasIndex(m => m.MembershipNumber).IsUnique().HasFilter("[MembershipNumber] IS NOT NULL");
            e.HasOne<Microsoft.AspNetCore.Identity.IdentityUser>()
             .WithOne().HasForeignKey<Member>(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Product>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(200);
            e.Property(p => p.Price).HasPrecision(10, 2);
            e.Property(p => p.Grade).HasConversion<string>().HasMaxLength(30);
        });

        b.Entity<Order>(e =>
        {
            e.Property(o => o.UserId).HasMaxLength(450);
            e.HasIndex(o => o.StripeSessionId).IsUnique().HasFilter("[StripeSessionId] IS NOT NULL");
        });

        b.Entity<PreExpiryEmailLog>(e =>
        {
            e.Property(x => x.UserId).HasMaxLength(450);
            e.HasIndex(x => new { x.UserId, x.ExpiryDate }).IsUnique();
        });
    }
}