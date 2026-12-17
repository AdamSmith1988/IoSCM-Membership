# IoSCM Membership Platform

An ASP.NET Core rebuild of a WordPress membership plugin. Members register, buy a membership grade through Stripe, and receive a personalised certificate and acceptance letter as PDFs. Access is limited to active members, expired members are directed to renew, and a daily job sends reminder emails before expiry.

## Features

- Registration and login with email confirmation (ASP.NET Core Identity)
- Seven membership grades, each with its own product and post-nominals
- Stripe Checkout payments, confirmed by webhook and on return from Stripe
- 12-month memberships with early renewal (a new year starts when the current one ends)
- Membership numbers, continuing from the highest existing number
- Personalised certificate and acceptance letter PDFs (QuestPDF), stored privately and served only to their owner
- Access-control middleware: logged-out visitors go to login, expired members go to the Membership page
- Expiry banner with a one-click renewal for the member's current grade
- Daily Hangfire job emailing members expiring within 7 days, once per expiry date
- Profile page for name and job details (the name appears on the certificate)

## Tech stack

ASP.NET Core Razor Pages, Entity Framework Core, SQL Server (LocalDB for development), ASP.NET Core Identity, Stripe.net, QuestPDF, Hangfire, MailKit, xUnit with SQLite in-memory.

## Project structure

| Project | Purpose |
|---|---|
| `IoSCM` | Web app: pages, middleware, Stripe endpoints, PDF and email services |
| `Ioscm.Core` | Entities and `MembershipService` (the business rules), with no web dependencies |
| `Ioscm.Tests` | xUnit tests for the membership rules |

## Design notes

- **Idempotent payments.** The return page and the webhook can both record the same payment. A unique `StripeSessionId` and an atomic "claim" of the order stop a membership being extended twice.
- **Testable core.** `MembershipService` depends on a small `IMembershipDb` interface and `TimeProvider`, so tests run against SQLite with a fake clock.
- **Private documents.** PDFs are stored outside `wwwroot`. The user ID always comes from the login, never from the URL.
- **Fail closed.** The access-control middleware restricts access when in doubt.

## Running locally

Requirements: .NET SDK, SQL Server LocalDB, a Stripe account (test mode).

1. Clone the repository and open the solution in Visual Studio.
2. Set user secrets on the web project:
   ```json
   {
     "Stripe": { "SecretKey": "sk_test_...", "WebhookSecret": "whsec_..." },
     "Admin": { "Emails": [ "you@example.com" ] }
   }
   ```
3. Apply the database migrations (`Update-Database`).
4. Add your certificate template and logo as `Assets/blank_cert.jpg` and `Assets/ioscm_logo.png`.
5. Start a local mail catcher: `smtp4dev`.
6. Optional, for webhooks: `stripe listen --events checkout.session.completed --forward-to https://localhost:7082/stripe/webhook --skip-verify`. Put the `whsec_` value it prints into user secrets.
7. Run the web project. Test payments use card `4242 4242 4242 4242`.

Run the tests from **Test Explorer** or with `dotnet test`.

## Known limitations and next steps

- Applying an order and saving the member are not yet in one database transaction.
- PDFs are stored on local disk, so shared storage is needed for multiple servers.
- Admin area (member list, regenerate any member's documents) not built yet.
- Data migration from the WordPress site not built yet.
- Product seed data is a temporary development shortcut.