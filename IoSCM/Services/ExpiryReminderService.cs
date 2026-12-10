using System.Globalization;
using System.Net;
using Ioscm.Core.Entities;
using IoSCM.Data;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;

namespace IoSCM.Services;

public class ExpiryReminderService(
    ApplicationDbContext db,
    IEmailSender email,
    TimeProvider clock,
    IConfiguration config,
    ILogger<ExpiryReminderService> log)
{
    private const int NotifyDays = 7;

    public async Task SendAsync()
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var windowEnd = today.AddDays(NotifyDays);
        var baseUrl = (config["App:BaseUrl"] ?? "https://localhost:7082").TrimEnd('/');

        // One query: only members expiring inside the window, only the columns needed
        var due = await (from m in db.Members
                         join u in db.Users on m.UserId equals u.Id
                         where m.Expiry != null && m.Expiry >= today && m.Expiry <= windowEnd && u.Email != null
                         select new { m.UserId, m.Expiry, m.FirstName, m.LastName, u.Email })
                        .ToListAsync();

        foreach (var r in due)
        {
            var expiry = r.Expiry!.Value;

            // Claim first: the unique (UserId, ExpiryDate) index means only one run can ever send this
            var claim = new PreExpiryEmailLog
            {
                UserId = r.UserId,
                ExpiryDate = expiry,
                SentAt = clock.GetUtcNow()
            };
            db.PreExpiryEmailLogs.Add(claim);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();   // already sent for this expiry date
                continue;
            }

            var name = $"{r.FirstName} {r.LastName}".Trim();
            if (name.Length == 0) name = r.Email!;

            var date = expiry.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            var body =
                $"<p>Dear {WebUtility.HtmlEncode(name)},</p>" +
                $"<p>Your IoSCM membership will expire on {date}. Please renew to maintain access.</p>" +
                $"<p><a href=\"{baseUrl}/Membership\">Renew your membership</a></p>" +
                "<p>Best regards,<br>IoSCM Team</p>";

            try
            {
                await email.SendEmailAsync(r.Email!, "Your IoSCM membership expires soon", body);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Failed to send pre-expiry email to user {UserId}", r.UserId);
                // Release the claim so tomorrow's run tries again
                db.PreExpiryEmailLogs.Remove(claim);
                await db.SaveChangesAsync();
            }
        }
    }
}