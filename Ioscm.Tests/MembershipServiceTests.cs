using Ioscm.Core;
using Ioscm.Core.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Ioscm.Tests;

public class TestDb(DbContextOptions<TestDb> o) : DbContext(o), IMembershipDb
{
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Member>().HasKey(m => m.UserId);
        b.Entity<Member>().Property(m => m.Grade).HasConversion<string>();
        b.Entity<Product>().Property(p => p.Grade).HasConversion<string>();
    }
}

public class MembershipServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly TestDb _db;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));
    private readonly MembershipService _svc;

    public MembershipServiceTests()
    {
        _conn.Open();
        _db = new TestDb(new DbContextOptionsBuilder<TestDb>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.Products.AddRange(
            new Product { Id = 1, Name = "Member", Grade = Grade.Member, IsPublished = true, IsMembershipProduct = true },
            new Product { Id = 2, Name = "Fellow", Grade = Grade.Fellow, IsPublished = true, IsMembershipProduct = true });
        _db.SaveChanges();
        _svc = new MembershipService(_db, _clock);
    }

    private int AddOrder(string userId, int productId)
    {
        var o = new Order { UserId = userId, Items = { new OrderItem { ProductId = productId } } };
        _db.Orders.Add(o);
        _db.SaveChanges();
        return o.Id;
    }

    [Fact]
    public async Task New_member_gets_12_months_from_today()
    {
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        var m = await _db.Members.FindAsync("u1");
        Assert.Equal(new DateOnly(2026, 12, 2), m!.MembershipStart);
        Assert.Equal(new DateOnly(2027, 12, 2), m.Expiry);
        Assert.Equal(Grade.Member, m.Grade);
        Assert.Equal(1, m.OriginalProductId);
    }

    [Fact]
    public async Task Same_order_is_only_applied_once()
    {
        var id = AddOrder("u1", 1);
        Assert.True(await _svc.ApplyOrderAsync(id));
        Assert.False(await _svc.ApplyOrderAsync(id));
        _db.ChangeTracker.Clear();
        Assert.Equal(new DateOnly(2027, 12, 2), (await _db.Members.FindAsync("u1"))!.Expiry);
    }

    [Fact]
    public async Task Early_renewal_starts_when_current_period_ends()
    {
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));          // expires 2027-12-02
        _clock.Advance(TimeSpan.FromDays(30));
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        var m = await _db.Members.FindAsync("u1");
        Assert.Equal(new DateOnly(2027, 12, 2), m!.MembershipStart);
        Assert.Equal(new DateOnly(2028, 12, 2), m.Expiry);
    }

    [Fact]
    public async Task Lapsed_renewal_starts_today()
    {
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        _clock.Advance(TimeSpan.FromDays(500));
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        var m = await _db.Members.FindAsync("u1");
        Assert.Equal(DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime), m!.MembershipStart);
    }

    [Fact]
    public async Task Grade_follows_latest_purchase_but_original_product_is_kept()
    {
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        await _svc.ApplyOrderAsync(AddOrder("u1", 2));
        var m = await _db.Members.FindAsync("u1");
        Assert.Equal(Grade.Fellow, m!.Grade);
        Assert.Equal(1, m.OriginalProductId);
    }

    [Fact]
    public async Task Renewal_product_matches_current_grade_then_falls_back_to_original()
    {
        var m = new Member { UserId = "u1", Grade = Grade.Fellow, OriginalProductId = 1 };
        Assert.Equal(2, (await _svc.GetRenewalProductAsync(m))!.Id);

        (await _db.Products.FindAsync(2))!.IsPublished = false;
        await _db.SaveChangesAsync();
        Assert.Equal(1, (await _svc.GetRenewalProductAsync(m))!.Id);
    }

    [Fact]
    public async Task Membership_numbers_continue_after_the_highest_existing_one()
    {
        _db.Members.Add(new Member { UserId = "old", MembershipNumber = "IOSCM00123" });
        _db.SaveChanges();

        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        await _svc.ApplyOrderAsync(AddOrder("u2", 1));

        Assert.Equal("IOSCM00124", (await _db.Members.FindAsync("u1"))!.MembershipNumber);
        Assert.Equal("IOSCM00125", (await _db.Members.FindAsync("u2"))!.MembershipNumber);
    }

    [Fact]
    public async Task Existing_membership_number_is_never_changed()
    {
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        var first = (await _db.Members.FindAsync("u1"))!.MembershipNumber;
        await _svc.ApplyOrderAsync(AddOrder("u1", 1));
        Assert.Equal(first, (await _db.Members.FindAsync("u1"))!.MembershipNumber);
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }
}