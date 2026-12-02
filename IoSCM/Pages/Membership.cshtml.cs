using Ioscm.Core.Entities;
using IoSCM.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace IoSCM.Pages;

[Authorize]
public class MembershipModel(ApplicationDbContext db, UserManager<IdentityUser> users) : PageModel
{
    public List<Product> Products { get; set; } = new();
    public Member? Member { get; set; }
    public string? Status { get; set; }

    public async Task OnGetAsync(string? status)
    {
        Status = status;
        Products = await db.Products
            .Where(p => p.IsMembershipProduct && p.IsPublished)
            .OrderBy(p => p.Price)
            .ToListAsync();
        Member = await db.Members.FindAsync(users.GetUserId(User));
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
            SuccessUrl = baseUrl + "/Membership?status=success",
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
}