using Ioscm.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ioscm.Core;

public interface IMembershipDb
{
    DbSet<Member> Members { get; }
    DbSet<Product> Products { get; }
    DbSet<Order> Orders { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}