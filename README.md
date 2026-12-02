# IoSCM Membership Application

An ASP.NET Core application for managing IoSCM membership purchases and membership records. The application uses ASP.NET Core Identity for member accounts, SQL Server through Entity Framework Core for persistence, Stripe Checkout for payments, and QuestPDF to generate membership documents.

The solution is split into three projects:

- **IoSCM** – the ASP.NET Core web application.
- **Ioscm.Core** – membership entities and the membership business service.
- **Ioscm.Tests** – automated tests for membership processing.

> **Project status:** This README documents the implementation present in the supplied source snapshot. The web application currently contains a basic home page and a membership page; it does not yet contain a complete administration interface or a full member self-service portal.

## Features

### Member accounts
- ASP.NET Core Identity registration, login and account management UI.
- Email confirmation is required before sign-in (`RequireConfirmedAccount = true`).
- Each membership record is linked to an Identity user.

### Membership products and grades
The application defines these membership grades:

| Grade | Post-nominal |
|---|---|
| Member | MSCM |
| Associate | ASCM |
| Expert | ESCM |
| Professional | PSCM |
| Fellow | FSCM |
| Certified | CExASCI |
| Global Member | GSCM |

Membership products have a name, price, grade, published status and membership-product flag. The membership page lists published membership products for an authenticated user.

The application currently seeds one zero-price product for each grade when the Products table is empty. This is marked in the source as temporary development seeding and should be replaced with an appropriate product-management process before production use.

### Stripe Checkout and payment processing
- An authenticated member can select a published membership product.
- The application creates a Stripe Checkout Session in one-time payment mode, using GBP.
- The member ID and product ID are included in Stripe Checkout Session metadata.
- The `/stripe/webhook` endpoint validates the Stripe signature.
- On a paid `checkout.session.completed` event, the application records the order and applies the membership.
- Order processing is guarded so that the same order is not applied more than once.

### Membership renewals
The membership service:
- Creates a membership record after a qualifying paid order.
- Assigns a membership number if the member does not already have one.
- Sets the membership grade from the purchased product.
- Grants a 12-month membership period.
- Extends an early renewal from the current expiry date rather than from the payment date.
- Starts a lapsed renewal from the current date.
- Selects a renewal product matching the member's current grade, with a fallback to the original product.

A member is considered active through their expiry date. A missing expiry date is treated as active by `Member.IsActive`.

### Membership documents
After membership processing, the application generates:
- A membership certificate using the supplied certificate background.
- A membership acceptance letter.

PDFs are generated with QuestPDF and stored under `App_Data/private`, outside `wwwroot`. Authenticated members can retrieve their own certificate or letter through `/documents/{kind}`, where `kind` is `certificate` or `letter`.

### Email
The project includes a MailKit-based ASP.NET Core Identity email sender. SMTP settings are bound from the `Email` configuration section. The sender supports optional SMTP authentication and configurable connection security.

### Automated tests
The test project uses xUnit, EF Core SQLite and `FakeTimeProvider` to test membership processing, including:
- Initial 12-month membership periods.
- Duplicate order protection.
- Early renewals.
- Lapsed renewals.
- Grade changes.
- Renewal product selection.
- Membership number sequencing and retention.

## Technology stack

| Technology | Purpose |
|---|---|
| .NET 10 | Application runtime and target framework |
| ASP.NET Core Razor Pages | Web application and page routing |
| ASP.NET Core Identity | Authentication and user accounts |
| Entity Framework Core 10 | Data access and migrations |
| SQL Server | Main application database |
| Stripe.net | Stripe Checkout and webhook handling |
| QuestPDF | Membership certificate and letter generation |
| MailKit / MimeKit | SMTP email delivery |
| xUnit | Automated tests |
| SQLite | Isolated test database |
| Bootstrap | Front-end layout and styling |

The main NuGet dependencies are declared in the project files. The web project also references Hangfire packages, although Hangfire is not currently configured or used in the application startup code in this source snapshot.

## Solution structure

```text
IoSCM/
├── IoSCM.slnx
├── IoSCM/
│   ├── Areas/
│   │   └── Identity/
│   ├── App_Data/
│   │   └── private/              # Generated member PDFs; do not commit real member data
│   ├── Assets/
│   │   ├── blank_cert.jpg
│   │   └── ioscm_logo_new.png
│   ├── Data/
│   │   ├── ApplicationDbContext.cs
│   │   └── Migrations/
│   ├── Pages/
│   │   ├── Index.cshtml
│   │   ├── Membership.cshtml
│   │   └── Shared/
│   ├── Services/
│   │   ├── DocumentService.cs
│   │   ├── EmailSettings.cs
│   │   └── MailKitEmailSender.cs
│   ├── wwwroot/
│   ├── Program.cs
│   ├── appsettings.json
│   └── Ioscm.csproj
├── Ioscm.Core/
│   ├── Grade.cs
│   ├── IMembershipDb.cs
│   ├── Member.cs
│   ├── MembershipService.cs
│   ├── Order.cs
│   ├── PreExpiryEmailLog.cs
│   └── Product.cs
└── Ioscm.Tests/
    └── MembershipServiceTests.cs
```

## Requirements

To build and run the solution, install:

- .NET 10 SDK.
- SQL Server LocalDB, SQL Server Express, or another supported SQL Server instance.
- A Stripe account and API keys for payment testing.
- SMTP credentials for email delivery, if testing email functionality.
- Visual Studio 2026 or a compatible .NET IDE/editor (optional).

## Getting started

### 1. Clone the repository

```bash
git clone <repository-url>
cd IoSCM
```

Replace `<repository-url>` with the URL of the Git repository.

### 2. Configure the database

The default connection string in `IoSCM/appsettings.json` uses SQL Server LocalDB:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=aspnet-IoSCM;Trusted_Connection=True;MultipleActiveResultSets=true"
  }
}
```

The actual database name in the supplied configuration is `aspnet-IoSCM-4c553d98-38af-45dd-bec2-6150b1e110bc`. Change the connection string for your own local or hosted SQL Server instance as required.

Do not put production credentials in committed configuration files. Use .NET user secrets, environment variables or your deployment platform's secret store.

### 3. Configure Stripe

The application reads the Stripe API secret from configuration:

```text
Stripe:SecretKey
Stripe:WebhookSecret
```

For local development, configure these values using .NET user secrets from the web project directory:

```bash
cd IoSCM
dotnet user-secrets init
dotnet user-secrets set "Stripe:SecretKey" "sk_test_your_key"
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_your_webhook_secret"
```

Use test-mode credentials for development. Configure the Stripe webhook endpoint to send events to:

```text
POST /stripe/webhook
```

The current handler processes the `checkout.session.completed` event when the Checkout Session payment status is `paid`.

For local webhook testing, use the Stripe CLI to forward events to the local application. Ensure the webhook signing secret configured locally matches the Stripe CLI listener secret.

### 4. Configure email

The email sender reads the `Email` configuration section. Configure values appropriate to your SMTP provider:

```json
{
  "Email": {
    "Host": "smtp.example.com",
    "Port": 587,
    "Security": "StartTls",
    "Username": "smtp-username",
    "Password": "smtp-password",
    "FromAddress": "no-reply@example.com",
    "FromName": "IoSCM"
  }
}
```

Treat this as a configuration example, not working credentials. Store usernames and passwords in user secrets or environment variables rather than source control.

### 5. Restore dependencies

From the directory containing `IoSCM.slnx`:

```bash
dotnet restore
```

### 6. Apply database migrations

Install the EF Core command-line tool if required:

```bash
dotnet tool install --global dotnet-ef
```

Apply the migrations using the web project as the startup project:

```bash
dotnet ef database update --project IoSCM/IoSCM.csproj --startup-project IoSCM/IoSCM.csproj
```

If your terminal is already in the `IoSCM` web project directory, use:

```bash
dotnet ef database update
```

### 7. Run the application

From the solution root:

```bash
dotnet run --project IoSCM/IoSCM.csproj
```

Or open `IoSCM.slnx` in a compatible IDE and run the `IoSCM` project.

The application URL is shown in the console or IDE output. The default home page is currently a basic welcome page.

### 8. Register and test membership

1. Register an account using the Identity UI.
2. Confirm the account using the configured email sender.
3. Sign in.
4. Open `/Membership`.
5. Select a published membership product and continue to Stripe Checkout.

For development only, the application includes a `/dev/grant-membership` endpoint when running in the Development environment. It grants a membership for the authenticated user without a Stripe payment. This endpoint must remain unavailable in production and should be removed when no longer needed.

## Database model

`ApplicationDbContext` extends `IdentityDbContext` and implements `IMembershipDb`.

| Entity | Purpose |
|---|---|
| `Member` | Membership profile linked to an Identity user |
| `Product` | Membership product, price, grade and publication flags |
| `Order` | Order and Stripe Checkout Session reference |
| `OrderItem` | Product purchased within an order |
| `PreExpiryEmailLog` | Records a pre-expiry email by user and expiry date |
| ASP.NET Core Identity entities | User accounts and authentication |

Membership numbers are stored with a unique filtered index. Stripe Session IDs are also unique when present. Pre-expiry email logs have a unique index on the combination of user ID and expiry date.

## Membership processing flow

```text
Member selects a published membership product
                    |
                    v
          Stripe Checkout Session
                    |
                    v
      Stripe sends checkout.session.completed
                    |
                    v
          Webhook signature verified
                    |
                    v
        Order created or located in database
                    |
                    v
        MembershipService.ApplyOrderAsync
                    |
                    v
     Membership period and grade updated
                    |
                    v
       Certificate and letter generated
                    |
                    v
        Member downloads their PDFs
```

## Running the tests

Run all tests from the solution root:

```bash
dotnet test
```

The test project uses an in-memory SQLite database and a controllable clock, so membership date calculations can be tested without depending on the real current date or a SQL Server instance.

## Important implementation and deployment notes

The following points are based on the supplied source and should be reviewed before a production deployment:

- **Development product seeding:** `Program.cs` currently inserts zero-price membership products when the Products table is empty. The source comment says this is temporary development seeding. Replace it with controlled product administration or deployment seeding.
- **Development-only membership grant:** `/dev/grant-membership` is mapped only in Development, but should be removed once Stripe CLI testing is no longer required.
- **Membership number concurrency:** `NextNumberAsync` reads the current maximum number and adds one. The unique database index prevents duplicates being stored, but concurrent membership processing could still race and cause a unique-key failure. Consider a database sequence or another atomic number allocation strategy.
- **Payment processing consistency:** The order is claimed as processed before the member update is saved. Review transaction handling and recovery behaviour so a failure after the claim cannot leave an order marked as processed without the membership changes being committed.
- **Webhook idempotency:** The order has a unique Stripe Session ID and membership processing has a processed timestamp guard. Preserve both protections when changing the webhook flow.
- **Document asset naming:** `DocumentService` looks for `Assets/ioscm_logo.png`, while the supplied asset is named `ioscm_logo_new.png`. The letter generator therefore falls back to generating the letter without the logo unless the asset path or filename is corrected.
- **Private document storage:** Keep `App_Data/private` outside the public web root. Ensure deployment permissions allow the application to create and write files there, and back up the files if they are required records.
- **Email configuration:** SMTP settings are not present in the supplied `appsettings.json`. Configure the `Email` section in the deployment environment before relying on Identity confirmation emails.
- **Database configuration:** The checked-in default connection string is LocalDB-specific. Configure an appropriate SQL Server connection string for the deployment environment.
- **Sensitive files in source control:** The supplied archive contains PDFs under `App_Data/private`. Check that these are non-production sample files. Do not commit real member letters, certificates, personal data, secrets, local build output or user-specific IDE files.
- **Unused/partially implemented components:** `PreExpiryEmailLog` exists in the data model, and Hangfire packages are referenced, but the supplied startup code does not configure a recurring pre-expiry email job. The presence of these components should not be interpreted as an active scheduled email feature.
- **Stripe error handling and monitoring:** Configure webhook retries, structured logging and operational monitoring. Test failed, duplicate and out-of-order webhook deliveries.
- **QuestPDF licensing:** The application configures QuestPDF's Community licence. Confirm that the selected licence is appropriate for the organisation's use.

## Contributing

1. Create a feature branch.
2. Make the change and add or update automated tests.
3. Add an EF Core migration when the data model changes.
4. Run `dotnet test`.
5. Submit a pull request describing the change and any configuration or migration requirements.

## License

No repository licence file was present in the supplied source snapshot. Add a licence file if the project is intended for external use or redistribution.
