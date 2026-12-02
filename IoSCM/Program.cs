using Ioscm.Core.Entities;
using IoSCM.Data;
using IoSCM.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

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

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();