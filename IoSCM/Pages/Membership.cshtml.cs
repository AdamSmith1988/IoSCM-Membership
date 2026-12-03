using Ioscm.Core;
using Ioscm.Core.Entities;
using IoSCM.Data;
using IoSCM.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace IoSCM.Pages;

[Authorize]
public class MembershipModel(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    MembershipService membership,
    DocumentService docs,
    ILogger<MembershipModel> log) : PageModel
{
    public List<Product> Products { get; set; } = new();
    public Member? Member { get; set; }
    public string? Status { get; set; }

    public async Task OnGetAsync(string? status, string? session_id)
    {
        Status = status;
        var userId = users.GetUserId(User)!;

        // Back from Stripe: confirm the payment directly, so the member sees
        // their membership straight away even if the webhook is delayed.
        if (status == "success" && !string.IsNullOrEmpty(session_id))
            await ConfirmPaymentAsync(session_id, userId);

        Products = await db.Products
            .Where(p => p.IsMembershipProduct && p.IsPublished)
            .OrderBy(p => p.Price)
            .ToListAsync();
        Member = await db.Members.FindAsync(userId);
    }

    public async Task<IActionResult> OnPostAsync(int productId)
    {
        var product = await db.Products.FirstOrDefaultAsync(
            p => p.Id == productId && p.IsMembershipProduct && p.IsPublished);
        if (product is null) return NotFound();

        var userId = users.GetUserId(User)!;
        var baseUrl = $"{Request.Scheme}://{Request.Host}";

        var options = new Stripe.Checkout.SessionCreateOptions
        {
            Mode = "payment",
            CustomerEmail = User.Identity?.Name,
            // Stripe replaces {CHECKOUT_SESSION_ID} with the real session id
            SuccessUrl = baseUrl + "/Membership?status=success&session_id={CHECKOUT_SESSION_ID}",
            CancelUrl = baseUrl + "/Membership?status=cancelled",
            Metadata = new Dictionary<string, string>
            {
                ["userId"] = userId,
                ["productId"] = product.Id.ToString()
            },
            LineItems =
            [
                new Stripe.Checkout.SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new Stripe.Checkout.SessionLineItemPriceDataOptions
                    {
                        Currency = "gbp",
                        UnitAmount = (long)Math.Round(product.Price * 100),
                        ProductData = new Stripe.Checkout.SessionLineItemPriceDataProductDataOptions
                        {
                            Name = $"IoSCM {product.Name} membership"
                        }
                    }
                }
            ]
        };

        var session = await new Stripe.Checkout.SessionService().CreateAsync(options);
        return Redirect(session.Url);
    }

    private async Task ConfirmPaymentAsync(string sessionId, string userId)
    {
        try
        {
            // Ask Stripe directly: a member can't fake this by editing the URL
            var session = await new Stripe.Checkout.SessionService().GetAsync(sessionId);
            if (session.PaymentStatus != "paid") return;

            // Only confirm your own payment
            if (!session.Metadata.TryGetValue("userId", out var owner) || owner != userId) return;
            if (!session.Metadata.TryGetValue("productId", out var pid) || !int.TryParse(pid, out var productId)) return;

            var order = await db.Orders.FirstOrDefaultAsync(o => o.StripeSessionId == session.Id);
            if (order is null)
            {
                order = new Order
                {
                    UserId = userId,
                    StripeSessionId = session.Id,
                    CreatedAt = DateTimeOffset.UtcNow,
                    Items = { new OrderItem { ProductId = productId } }
                };
                db.Orders.Add(order);
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (DbUpdateException)
                {
                    // The webhook created it first: use that ooneeer
                    db.ChangeTracker.Clear();
                    order = await db.Orders.FirstAsync(o => o.StripeSessionId == session.Id);
                }
            }

            if (await membership.ApplyOrderAsync(order.Id))
                await docs.GenerateAllAsync(userId);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Could not confirm Stripe session {SessionId}", sessionId);
        }
    }
}