using Ioscm.Core.Entities;
using IoSCM.Data;
using IoSCM.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Ioscm.Core;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

QuestPDF.Settings.EnableDetailedLayoutErrors = true;

var builder = WebApplication.CreateBuilder(args);

Stripe.StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = true)
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddTransient<IEmailSender, MailKitEmailSender>();
builder.Services.AddRazorPages();
builder.Services.AddScoped<Ioscm.Core.IMembershipDb>(sp => sp.GetRequiredService<ApplicationDbContext>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<Ioscm.Core.MembershipService>();
builder.Services.AddScoped<IoSCM.Services.DocumentService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

// Temporary dev seed: remove once products are managed in an admin screen
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (!db.Products.Any())
        {
            db.Products.AddRange(
                new Product { Name = "Member", Grade = Grade.Member, Price = 0, IsPublished = true, IsMembershipProduct = true },
                new Product { Name = "Associate", Grade = Grade.Associate, Price = 0, IsPublished = true, IsMembershipProduct = true },
                new Product { Name = "Expert", Grade = Grade.Expert, Price = 0, IsPublished = true, IsMembershipProduct = true },
                new Product { Name = "Professional", Grade = Grade.Professional, Price = 0, IsPublished = true, IsMembershipProduct = true },
                new Product { Name = "Fellow", Grade = Grade.Fellow, Price = 0, IsPublished = true, IsMembershipProduct = true },
                new Product { Name = "Certified", Grade = Grade.Certified, Price = 0, IsPublished = true, IsMembershipProduct = true },
                new Product { Name = "Global Member", Grade = Grade.GlobalMember, Price = 0, IsPublished = true, IsMembershipProduct = true });
            db.SaveChanges();
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("SEED FAILED: " + ex);
    }
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.MapPost("/stripe/webhook", async (HttpRequest request, ApplicationDbContext db,
    MembershipService membership, IoSCM.Services.DocumentService docs,
    IConfiguration config, ILogger<Program> log) =>
{
    var json = await new StreamReader(request.Body).ReadToEndAsync();

    Stripe.Event stripeEvent;
    try
    {
        stripeEvent = Stripe.EventUtility.ConstructEvent(
            json,
            request.Headers["Stripe-Signature"],
            config["Stripe:WebhookSecret"],
            throwOnApiVersionMismatch: false);
    }
    catch (Stripe.StripeException ex)
    {
        log.LogWarning(ex, "Rejected Stripe webhook (bad signature)");
        return Results.BadRequest();
    }

    if (stripeEvent.Type == "checkout.session.completed"
        && stripeEvent.Data.Object is Stripe.Checkout.Session session
        && session.PaymentStatus == "paid")
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.StripeSessionId == session.Id);
        if (order is null)
        {
            order = new Ioscm.Core.Entities.Order
            {
                UserId = session.Metadata["userId"],
                StripeSessionId = session.Id,
                CreatedAt = DateTimeOffset.UtcNow,
                Items = { new Ioscm.Core.Entities.OrderItem { ProductId = int.Parse(session.Metadata["productId"]) } }
            };
            db.Orders.Add(order);
            await db.SaveChangesAsync();
        }

        if (await membership.ApplyOrderAsync(order.Id))
            await docs.GenerateAllAsync(order.UserId);
    }

    return Results.Ok();
});

// Member downloads: users can only ever reach their own files
app.MapGet("/documents/{kind}", async (string kind, HttpContext http,
    ApplicationDbContext db, IoSCM.Services.DocumentService docs, UserManager<IdentityUser> users) =>
{
    var member = await db.Members.FindAsync(users.GetUserId(http.User));
    var file = kind switch
    {
        "certificate" => member?.CertificatePath,
        "letter" => member?.LetterPath,
        _ => null
    };
    if (string.IsNullOrEmpty(file)) return Results.NotFound();

    // GetFileName strips any path parts, so only files in the private folder can be served
    var path = Path.Combine(docs.PrivateDir, Path.GetFileName(file));
    return File.Exists(path) ? Results.File(path, "application/pdf") : Results.NotFound();
}).RequireAuthorization();

// DEV ONLY: stands in for the Stripe webhook until the Stripe CLI is approved.
// Delete this block once real webhooks are working.
if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/grant-membership", async (int productId, HttpContext http,
        ApplicationDbContext db, Ioscm.Core.MembershipService membership,
        IoSCM.Services.DocumentService docs,
        UserManager<IdentityUser> users) =>
    {
        if (http.User.Identity?.IsAuthenticated != true)
            return Results.Unauthorized();

        var userId = users.GetUserId(http.User)!;

        var order = new Ioscm.Core.Entities.Order
        {
            UserId = userId,
            CreatedAt = DateTimeOffset.UtcNow,
            Items = { new Ioscm.Core.Entities.OrderItem { ProductId = productId } }
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        var applied = await membership.ApplyOrderAsync(order.Id);
        if (applied) await docs.GenerateAllAsync(userId);
        return Results.Ok(applied ? "Membership applied." : "Not applied (not a membership product?).");
    });
}

app.Run();