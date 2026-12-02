using Ioscm.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ioscm.Core;

public class MembershipService(IMembershipDb db, TimeProvider clock)
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// Applies a paid order to the member. Returns false if the order was
    /// already processed or contains no membership product.
    public async Task<bool> ApplyOrderAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .SingleOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null) return false;

        var item = order.Items.FirstOrDefault(i => i.Product.IsMembershipProduct);
        if (item is null) return false;

        // Atomic claim: only one caller can flip NULL -> now
        var claimed = await db.Orders
            .Where(o => o.Id == orderId && o.MembershipProcessedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.MembershipProcessedAt, clock.GetUtcNow()), ct);
        if (claimed == 0) return false;

        var member = await db.Members.FindAsync([order.UserId], ct);
        if (member is null)
        {
            member = new Member { UserId = order.UserId };
            db.Members.Add(member);
        }

        member.MembershipNumber ??= await NextNumberAsync(ct);
        member.OriginalProductId ??= item.ProductId;
        member.Grade = item.Product.Grade;

        // Early renewal: the new period starts when the current one ends
        var today = Today;
        var start = member.Expiry is { } e && e > today ? e : today;
        member.MembershipStart = start;
        member.Expiry = start.AddMonths(12);

        await db.SaveChangesAsync(ct);
        return true;
    }

    /// Product to offer for renewal: the current grade's product, else the original.
    public async Task<Product?> GetRenewalProductAsync(Member member, CancellationToken ct = default)
    {
        if (member.Grade is { } g)
        {
            var byGrade = await db.Products.FirstOrDefaultAsync(
                p => p.Grade == g && p.IsMembershipProduct && p.IsPublished, ct);
            if (byGrade is not null) return byGrade;
        }

        if (member.OriginalProductId is { } id)
            return await db.Products.FirstOrDefaultAsync(p => p.Id == id && p.IsPublished, ct);

        return null;
    }

    private async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var existing = await db.Members
            .Where(m => m.MembershipNumber != null)
            .Select(m => m.MembershipNumber!)
            .ToListAsync(ct);

        var max = existing
            .Select(n => n.Length > 5 && int.TryParse(n.AsSpan(5), out var v) ? v : 0)
            .DefaultIfEmpty(0)
            .Max();

        return "IOSCM" + (max + 1).ToString("D5");
    }
}