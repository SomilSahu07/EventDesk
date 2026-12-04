# EventDesk

XYZ Events registration and attendance portal. React and Vite serve a single-page interface from an ASP.NET Core 10 web application.

## Deployment and demo

[Open EventDesk on Azure](https://eventdesk-somil07.azurewebsites.net/) · [Quick tour at 3× speed (1 min 50 sec, MP4)](https://github.com/SomilSahu07/EventDesk/releases/download/walkthrough-v1/EventDesk-3x.mp4) · [Full walkthrough (5 min 30 sec, MP4)](https://github.com/SomilSahu07/EventDesk/releases/download/walkthrough-v1/EventDesk.mp4) · [Successful production workflow](https://github.com/SomilSahu07/EventDesk/actions/runs/47302760448)

Choose **Participant** under **Try the evaluator demo**, book a seat, then switch to **Event Organiser** in the same tab to check the roster. Choose **Super Admin** to inspect members and reminder settings. These roles share an isolated, in-memory SQLite database that expires after 30 minutes or an app restart. Live accounts use Azure SQL.

The silent, captioned walkthrough combines screens captured on Azure with verified API results. Registration was tested locally. The staff settings test used a separate Azure demo session.

The [deployment guide](docs/demo.md) explains the Azure configuration and GitHub identity. The [workflow](.github/workflows/build.yml) builds and tests on pushes and pull requests. A manual production run from main deploys the tested artifact and checks the live site.

<details>
<summary>View deployment screenshots</summary>

The Azure resource group contains the app, hosting plan, SQL database, SQL server and deployment identity.

![Central India resource group](docs/evidence/Resources.png)

App Service shows EventDesk running on Linux with .NET 10 and the free F1 plan.

![Azure App Service overview](docs/evidence/AppService.png)

The public catalogue offers event filters, account sign-in and the evaluator role menu.

![EventDesk on Azure](docs/evidence/Catalogue.jpg)

</details>

## Local setup

Install Node 24 and .NET 10. Set AdminPassword privately in your shell before first launch. Use ten characters or more with upper and lower case, digits and a symbol.

```sh
npm ci --prefix web
npm run build --prefix web
dotnet test
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile --project src --urls http://127.0.0.1:5090
```

Development creates a SQLite database under src, twelve sample events (nine with numbered seating), a Super Admin at somil@eventdesk.com and an Event Organiser at org@eventdesk.com. Both initially use AdminPassword. Anyone can register as a Participant. Save the single-use recovery code privately. Staff can generate one from their profile.

## Architecture

Accounts uses ASP.NET Identity, password hashing, login throttling and signed JWTs with server-checked roles. Calendar scopes changes and reports to the event owner or administrator. Store uses EF Core entity sets and transactions. Reservations validates seat choices and waitlist order. An event write lock serializes roster changes. Filtered unique indexes protect active registrations and seats. Cancellation releases the seat before confirming the oldest waiting ticket inside the same transaction.

The inbox combines saved alerts with reminders calculated from upcoming bookings. Members includes reminder settings. Cancel future registrations before deleting a member. Deletion anonymises past records and transfers hosted events to the acting administrator.

Unit tests exercise reservation rules. Actions runs the published API with SQL Server and tests role boundaries, competing bookings, cancellations, password recovery, attendance and reminders.

[Azure setup and demo](docs/demo.md)
