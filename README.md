# EventDesk

XYZ Events Pvt Ltd used Excel, email and Teams to manage registrations. If two people asked for the last seat, the organiser had to check who was already on the list before confirming either booking.

EventDesk keeps the event, its bookings and the attendance list together. Participants can choose a seat or join a waitlist. Organisers can see who booked, check people in and compare bookings with actual attendance.

## Deployment and demo

[Open EventDesk on Azure](https://eventdesk-somil07.azurewebsites.net/) · [Walkthrough](https://github.com/SomilSahu07/EventDesk/releases/download/walkthrough-v1/Walkthrough.mp4) · [Successful production workflow](https://github.com/SomilSahu07/EventDesk/actions/runs/47888303518)

You can try all three roles without creating an account. Here's one way to follow a booking from start to finish.

1. Under **Try a demo role**, choose **Participant**. Open *Campus Placement Seminar*, pick a seat and confirm it. Check **My tickets** for the seat number.
2. In the same tab, switch to **Event Organiser**. Open the seminar under **Manage**, then choose **Roster**. Find the seat you booked, check the participant in and look at **Reports**.
3. Switch to **Super Admin** and open **Members** to see who has each role and how far in advance event reminders appear.

To try the waitlist, open *Excel for Office Work* as a participant. Its only place is already taken when the demo starts.

Each demo has its own temporary SQLite database. Your changes carry over when you switch roles and disappear after 30 minutes or an app restart. The live site stores bookings in Azure SQL.

The five-minute, silent Chrome walkthrough opens on the live catalogue. In the local demo, Somil books seat A1 and Arjun joins the waitlist. When Somil cancels, Arjun gets the seat. The final minute shows reporting, the GitHub Actions run and the Azure deployment.

| Time | What to watch |
| --- | --- |
| 0:00 | Browse the catalogue, then create and publish an event as the organiser. |
| 1:00 | Register as a participant, choose seat A1 and check the booking confirmation. |
| 2:12 | Join the waitlist and see who gets the seat after a cancellation. |
| 3:00 | Check a participant in and compare bookings with attendance. |
| 3:36 | Manage roles, reminders and reports as the super admin. |
| 4:12 | View the repository, deployment workflow and live Azure app. |

<details>
<summary>View deployment screenshots</summary>

The Azure resource group contains the app, hosting plan, SQL database, SQL server and deployment identity.

![Central India resource group](docs/evidence/Resources.png)

The App Service overview shows the original Linux deployment. The live app now runs on the B1 plan with Always On and uses Azure SQL Basic.

![Azure App Service overview](docs/evidence/AppService.png)

The public catalogue offers event filters, account sign-in and the demo role menu.

![EventDesk on Azure](docs/evidence/Catalogue.jpg)

</details>

## Local setup

Install Node.js 24 and the .NET 10 SDK. Before the first run, set the `AdminPassword` environment variable in your terminal. Use at least 10 characters, including uppercase and lowercase letters, a digit and a symbol. Keep the password out of Git.

Run these commands from the repository root.

```sh
npm ci --prefix web
npm run build --prefix web
dotnet test
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile --project src --urls http://127.0.0.1:5090
```

Open http://127.0.0.1:5090. On the first run, EventDesk creates a SQLite database in `src` with 12 sample events. Nine have seat charts.

For local staff sign-in, use `somil@eventdesk.com` for Super Admin or `org@eventdesk.com` for Event Organiser. Both start with the password you set in the terminal.

To try registration, choose **Create account**. New accounts start as Participants. Save the one-time recovery code somewhere private. Staff can generate a code from their profile.

## Architecture

The React interface is in `web`. Vite builds it, and the ASP.NET Core app in `src` serves it alongside the C# Web API. The API reads and writes data through Entity Framework Core.

### What if two people pick C4?

Both can see C4 as available on their screens. Picking it highlights the seat. The booking happens when they press **Confirm**.

The API processes booking changes for the same event one at a time. It checks the seat again before saving, so whoever confirms second has to pick another seat. The database also has two uniqueness rules. A seat can have only one confirmed booking, and a participant can have only one active registration for that event.

When someone cancels, the first person on the waitlist gets the vacant place. The cancellation and promotion happen in one transaction, so both changes are saved together. The booking rules are in [Reservations.cs](src/Reservations.cs) and the database constraints are in [Store.cs](src/Store.cs).

### Who can change a booking?

Participants can cancel their own bookings. Organisers can manage the roster and view reports for events they run. Super Admin has access across events.

ASP.NET Core Identity hashes passwords. The API limits sign-in attempts, issues a signed JWT at login and checks the user's current role on protected requests. [Accounts.cs](src/Accounts.cs) handles sign-in and member management. [Calendar.cs](src/Calendar.cs) checks who can manage each event.

The inbox shows saved alerts and calculates reminders from upcoming bookings. Before removing a member, cancel their upcoming registrations. EventDesk anonymises their past records and transfers events they organise to the admin who removes them.

## Tests and deployment

`dotnet test` checks the booking rules. On each push and pull request, [GitHub Actions](.github/workflows/build.yml) also runs the API against SQL Server. The tests cover competing bookings, cancellations, role permissions, password recovery, attendance and reminders.

To deploy, run the workflow manually from `main` and select `production`. It publishes the tested build to Azure App Service, then checks the home page, health endpoint and event list. The [deployment guide](docs/demo.md) covers the Azure settings and how GitHub gets permission to deploy.
