using System.Security.Claims;
using IoSCM.Data;
using Microsoft.EntityFrameworkCore;

namespace IoSCM.Services;

public class MembershipAccessMiddleware(RequestDelegate next, TimeProvider clock)
{
    // Anyone, logged in or not
    private static readonly string[] PublicPaths =
        ["/Identity", "/stripe/webhook", "/Error", "/Privacy"];

    // Logged in but no active membership
    private static readonly string[] InactiveAllowed = ["/Membership"];

    private static bool StartsWithAny(PathString path, string[] prefixes) =>
        prefixes.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    public async Task InvokeAsync(HttpContext ctx, ApplicationDbContext db)
    {
        var path = ctx.Request.Path;

        // Static files (css, js, images have an extension) and public pages
        if (Path.HasExtension(path.Value) || StartsWithAny(path, PublicPaths))
        {
            await next(ctx);
            return;
        }

        // Not logged in: send to login, then back to where they were going
        if (ctx.User.Identity?.IsAuthenticated != true)
        {
            var returnUrl = Uri.EscapeDataString(path + ctx.Request.QueryString);
            ctx.Response.Redirect("/Identity/Account/Login?ReturnUrl=" + returnUrl);
            return;
        }

        if (ctx.User.IsInRole("Admin"))
        {
            await next(ctx);
            return;
        }

        var userId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var expiry = await db.Members.AsNoTracking()
            .Where(m => m.UserId == userId)
            .Select(m => m.Expiry)
            .FirstOrDefaultAsync();

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var active = expiry is { } e && e >= today;

        if (active || StartsWithAny(path, InactiveAllowed))
        {
            await next(ctx);
            return;
        }

        ctx.Response.Redirect("/Membership");
    }
}