using System.Globalization;
using Ioscm.Core.Entities;
using IoSCM.Data;
using Microsoft.AspNetCore.Identity;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IoSCM.Services;

public class DocumentService(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    IWebHostEnvironment env,
    ILogger<DocumentService> log)
{
    // Certificate text positions in mm (A4 landscape = 297 x 210), copied from the plugin.
    private const float NameTop = 54, NameSize = 30;
    private const float StatusTop = 86, StatusSize = 18;
    private const float NominalsTop = 114, NominalsSize = 18;
    private const float ValidTop = 129.5f, ValidSize = 12;
    private const float NumberTop = 15, NumberLeft = 14, NumberSize = 10;

    private static string Asset(string file) => Path.Combine(AppContext.BaseDirectory, "Assets", file);

    /// Private folder outside wwwroot: nothing in it is ever served directly.
    public string PrivateDir
    {
        get
        {
            var p = Path.Combine(env.ContentRootPath, "App_Data", "private");
            Directory.CreateDirectory(p);
            return p;
        }
    }

    /// Regenerates the acceptance letter and certificate. Never throws, because a
    /// PDF problem must not fail the payment flow that calls it.
    public async Task GenerateAllAsync(string userId)
    {
        try
        {
            var member = await db.Members.FindAsync(userId);
            if (member is null || member.Expiry is null || member.Grade is null) return;

            var user = await users.FindByIdAsync(userId);
            var full = $"{member.FirstName} {member.LastName}".Trim();
            var name = full.Length > 0 ? full : user?.Email ?? user?.UserName ?? "Member";

            var letterFile = $"letter_{userId}.pdf";
            var certFile = $"certificate_{userId}.pdf";

            File.WriteAllBytes(Path.Combine(PrivateDir, letterFile), BuildLetter(member, name));
            File.WriteAllBytes(Path.Combine(PrivateDir, certFile), BuildCertificate(member, name));

            member.LetterPath = letterFile;
            member.CertificatePath = certFile;
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "PDF generation failed for user {UserId}", userId);
        }
    }

    private static byte[] BuildCertificate(Member m, string name)
    {
        var template = File.ReadAllBytes(Asset("blank_cert.jpg"));

        var grade = m.Grade!.Value;
        var expiry = m.Expiry!.Value;
        var start = m.MembershipStart ?? expiry.AddMonths(-12);

        var status = GradeInfo.Display(grade) + " status";
        var nominals = GradeInfo.PostNominals.GetValueOrDefault(grade, "");
        var valid = $"Membership valid from {start:dd-MM-yyyy} to {expiry:dd-MM-yyyy}";
        var number = string.IsNullOrEmpty(m.MembershipNumber) ? "" : "Membership No: " + m.MembershipNumber;

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(0);
            page.DefaultTextStyle(t => t.FontColor("#3c3c3b"));
            page.Background().Image(template).FitUnproportionally();

            page.Content().Column(col =>
            {
                // Each row is a fixed-height band; tops are measured from the page top (mm).
                // Band heights are the gap to the next text line, so positions match the plugin.
                col.Item().Height(NumberTop, Unit.Millimetre);
                col.Item().Height(NameTop - NumberTop, Unit.Millimetre).PaddingLeft(NumberLeft, Unit.Millimetre)
                    .Text(number).FontSize(NumberSize);

                col.Item().Height(StatusTop - NameTop, Unit.Millimetre).AlignCenter().AlignTop()
                    .Text(name).FontSize(NameSize).Bold();

                col.Item().Height(NominalsTop - StatusTop, Unit.Millimetre).AlignCenter().AlignTop()
                    .Text(status).FontSize(StatusSize).Bold();

                col.Item().Height(ValidTop - NominalsTop, Unit.Millimetre).AlignCenter().AlignTop()
                    .Text(nominals).FontSize(NominalsSize).Bold();

                col.Item().Height(20, Unit.Millimetre).AlignCenter().AlignTop()
                    .Text(valid).FontSize(ValidSize);
            });
        })).GeneratePdf();
    }


    private static byte[] BuildLetter(Member m, string name)
    {
        var logoPath = Asset("ioscm_logo.png");
        var logo = File.Exists(logoPath) ? File.ReadAllBytes(logoPath) : null;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var blue = "#0066cc";

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(40);
            page.DefaultTextStyle(t => t.FontSize(11).FontColor("#333333").LineHeight(1.5f));

            page.Content().Column(col =>
            {
                col.Spacing(14);

                col.Item().BorderBottom(3).BorderColor(blue).PaddingBottom(15).Column(h =>
                {
                    if (logo is not null)
                        h.Item().AlignCenter().Height(60).Image(logo).FitHeight();
                });

                col.Item().AlignRight().Text(Ordinal(today)).FontColor("#666666").FontSize(10);

                col.Item().Text($"Dear {name},").FontSize(12);

                col.Item().Text("We are delighted to confirm your membership with the Institute of Supply Chain Management (IoSCM). Your commitment to professional development in supply chain management is commendable, and we are pleased to support you on your journey.").Justify();

                col.Item().Text("As a valued member, you now have access to our extensive range of resources, networking opportunities, and professional development programs designed to enhance your expertise and career prospects in the supply chain industry.").Justify();

                col.Item().BorderLeft(4).BorderColor(blue).Background("#f5f9ff").Padding(16).Column(d =>
                {
                    d.Spacing(6);
                    d.Item().Text("Your Membership Details").FontSize(14).FontColor(blue).Bold();

                    void Row(string label, string value) => d.Item().Row(r =>
                    {
                        r.ConstantItem(160).Text(label).Bold().FontColor("#555555");
                        r.RelativeItem().Text(value);
                    });

                    Row("Member Name:", name);
                    Row("Membership Number:", m.MembershipNumber ?? "");
                    Row("Membership Grade:", m.Grade is { } g ? GradeInfo.Display(g) : "");
                    Row("Membership Valid Until:", m.Expiry is { } e ? Ordinal(e) : "");
                });

                col.Item().Text("We encourage you to make full use of your membership benefits and look forward to supporting your professional growth. Should you have any questions, please do not hesitate to contact our membership team.").Justify();

                col.Item().Text("Welcome to the IoSCM community!");

                col.Item().PaddingTop(30).Width(250).BorderTop(2).BorderColor("#333333").PaddingTop(8).Column(s =>
                {
                    s.Item().Text("IoSCM Membership Team").Bold();
                    s.Item().Text("Institute of Supply Chain Management").FontColor("#666666").FontSize(10);
                });
            });

            page.Footer().BorderTop(2).BorderColor("#e0e0e0").PaddingTop(10).Text(t =>
            {
                t.AlignCenter();
                t.DefaultTextStyle(x => x.FontSize(9).FontColor("#666666"));
                t.Line("Institute of Supply Chain Management");
                t.Line("www.ioscm.com");
            });
        })).GeneratePdf();
    }

    private static string Ordinal(DateOnly d)
    {
        var n = d.Day;
        var suffix = n % 100 is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{n}{suffix} {d.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}";
    }
}