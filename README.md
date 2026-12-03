# EventDesk

XYZ Events registration and attendance portal. React and Vite serve a single-page interface from an ASP.NET Core 10 web application.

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
