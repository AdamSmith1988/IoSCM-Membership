using Ioscm.Core.Entities;
using IoSCM.Data;
using IoSCM.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Ioscm.Core;
using Hangfire;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

Stripe.StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = true)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddTransient<IEmailSender, MailKitEmailSender>();
builder.Services.AddRazorPages();
builder.Services.AddScoped<Ioscm.Core.IMembershipDb>(sp => sp.GetRequiredService<ApplicationDbContext>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<Ioscm.Core.MembershipService>();
builder.Services.AddScoped<IoSCM.Services.DocumentService>();

builder.Services.AddHangfire(c => c
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(connectionString));
builder.Services.AddHangfireServer();
builder.Services.AddScoped<IoSCM.Services.ExpiryReminderService>();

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

// Admin role: users whose email is listed in config under Admin:Emails
using (var scope = app.Services.CreateScope())
{
    try
    {
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        if (!await roles.RoleExistsAsync("Admin"))
            await roles.CreateAsync(new IdentityRole("Admin"));

        foreach (var email in app.Configuration.GetSection("Admin:Emails").Get<string[]>() ?? [])
        {
            var u = await um.FindByEmailAsync(email);
            if (u is not null && !await um.IsInRoleAsync(u, "Admin"))
                await um.AddToRoleAsync(u, "Admin");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("ROLE SEED FAILED: " + ex);
    }
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<IoSCM.Services.MembershipAccessMiddleware>();

app.MapHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = new[] { new IoSCM.Services.HangfireAdminFilter() }
});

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
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // The member's return page created this order first: use that one
                db.ChangeTracker.Clear();
                order = await db.Orders.FirstAsync(o => o.StripeSessionId == session.Id);
            }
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

app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<IoSCM.Services.ExpiryReminderService>(
        "preexpiry-emails", s => s.SendAsync(), Cron.Daily(8));   // 08:00 UTC

app.Run();