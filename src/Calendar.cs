using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
public record Details(string Title, string Venue, string Category, DateTimeOffset Start, int Capacity, bool Numbered);
public static class Calendar
{
    static void Apply(Programme e, Details d)
    {
        if (new[] { d.Title, d.Venue, d.Category }.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 120) || d.Start <= DateTimeOffset.UtcNow || d.Capacity < 1 || d.Capacity > (d.Numbered ? 120 : 10000)) throw new Conflict("Check the text, date and capacity. Numbered events allow up to 120 seats.");
        if ((e.Capacity != d.Capacity || e.Numbered != d.Numbered) && e.Tickets.Any(t => t.State != "Cancelled"))
            throw new Conflict("Seating and capacity can change only when there are no active bookings or waitlisted participants.");
        e.Title = d.Title.Trim(); e.Venue = d.Venue.Trim(); e.Category = d.Category.Trim(); e.Start = d.Start.UtcDateTime; e.Numbered = d.Numbered; e.Capacity = d.Capacity;
    }
    static bool Manages(ClaimsPrincipal p, Programme e) => p.IsInRole(Accounts.Admin) || (p.IsInRole(Accounts.Host) && p.Id() == e.Host);
    // Take a write lock before reading the roster so two confirmations cannot oversell.
    static async Task<IResult> Update(Store db, int id, ClaimsPrincipal p, bool staff, Func<Programme, Task<IResult>> action)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await db.Users.Where(u => u.Id == p.Id() && u.Role == p.FindFirstValue("role")).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, u => u.Role)) == 0) return Results.Forbid();
        await db.Programmes.Where(e => e.Id == id).ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, e => e.Status));
        var show = await db.Programmes.Include(e => e.Tickets).SingleOrDefaultAsync(e => e.Id == id);
        if (show == null) return Results.NotFound();
        if (staff && !Manages(p, show)) return Results.Forbid();
        var result = await action(show);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return result;
    }
    static void Notify(Store db, Ticket t, string message) => db.Alerts.Add(new Alert { Recipient = t.PersonId, Text = message });
    public static void Map(WebApplication app)
    {
        var events = app.MapGroup("/api/events");
        events.MapGet("", async (Store db, ClaimsPrincipal p) =>
        {
            bool admin = p.IsInRole(Accounts.Admin), host = p.IsInRole(Accounts.Host);
            string? user = p.FindFirstValue("sub");
            return await db.Programmes.Where(e => admin || host && e.Host == user || e.Status == "Published").OrderBy(e => e.Start)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.Category,
                e.Start,
                e.Venue,
                e.Numbered,
                e.Status,
                e.Capacity,
                manage = admin || host && e.Host == user,
                waiting = e.Tickets.Count(t => t.State == "Waitlisted"),
                booked = e.Tickets.Where(t => t.State == "Confirmed").Select(t => t.Seat).ToList(),
                mine = e.Tickets.Where(t => t.PersonId == user && t.State != "Cancelled").Select(t => t.State).FirstOrDefault()
            }).ToListAsync();
        });
        var staff = app.MapGroup("/api/staff").RequireAuthorization(x => x.RequireRole(Accounts.Host, Accounts.Admin));
        staff.MapPost("", async (Details d, ClaimsPrincipal p, Store db) =>
        {
            var e = new Programme { Host = p.Id() }; Apply(e, d); db.Add(e); await db.SaveChangesAsync(); return e.Id;
        });
        staff.MapPut("/{id:int}", (int id, Details d, ClaimsPrincipal p, Store db) => Update(db, id, p, true, e =>
        {
            if (e.Status == "Cancelled" || e.Start <= DateTime.UtcNow) throw new Conflict("Event closed.");
            Apply(e, d); return Task.FromResult(Results.NoContent());
        }));
        staff.MapPost("/{id:int}/{state}", (int id, string state, ClaimsPrincipal p, Store db) => Update(db, id, p, true, e =>
        {
            if (state == "Delete" && e.Status == "Draft") db.Remove(e);
            else if (e.Start <= DateTime.UtcNow) throw new Conflict("Event closed.");
            else if (state == "Publish" && e.Status == "Draft") e.Status = "Published";
            else if (state == "Cancel" && e.Status == "Published")
            {
                e.Status = "Cancelled";
                foreach (var t in e.Tickets.Where(t => t.State != "Cancelled"))
                {
                    t.State = "Cancelled"; t.Present = false; Notify(db, t, "Event cancelled · " + e.Title);
                }
            }
            else throw new Conflict("Invalid event transition.");
            return Task.FromResult(Results.NoContent());
        }));
        events.MapPost("/{id:int}/reserve", (int id, int? seat, ClaimsPrincipal p, Store db) => Update(db, id, p, false, e =>
        {
            var ticket = Reservations.Reserve(e, p.Id(), seat);
            Notify(db, ticket, ticket.State + " · " + e.Title);
            return Task.FromResult(Results.Ok(new { ticket.State, ticket.Seat }));
        })).RequireAuthorization(x => x.RequireRole(Accounts.Guest));
        events.MapDelete("/{id:int}/ticket/{number:int}", (int id, int number, ClaimsPrincipal p, Store db) => Update(db, id, p, false, async e =>
        {
            var t = e.Tickets.SingleOrDefault(t => t.Id == number);
            if (t == null) return Results.NotFound();
            if (t.PersonId != p.Id() && !Manages(p, e)) return Results.Forbid();
            var next = Reservations.Cancel(e, t);
            Notify(db, t, "Booking cancelled · " + e.Title);
            if (next != null)
            {
                await db.SaveChangesAsync();
                next.State = "Confirmed"; next.Seat = t.Seat;
                Notify(db, next, "Waitlist booking confirmed · " + e.Title);
            }
            return Results.NoContent();
        })).RequireAuthorization();
        staff.MapGet("/{id:int}", async (int id, Store db, ClaimsPrincipal p) =>
        {
            var show = await db.Programmes.FindAsync(id);
            if (show == null || !Manages(p, show)) return Results.Forbid();
            return Results.Ok(await db.Tickets.Where(t => t.ProgrammeId == id).OrderBy(t => t.Id).Select(t => new { t.Id, t.Person.Name, t.Person.Email, t.Present, t.Seat, t.State }).ToListAsync());
        });
        staff.MapPut("/{id:int}/attendance/{number:int}", (int id, int number, bool present, Store db, ClaimsPrincipal p) => Update(db, id, p, true, e =>
        {
            var t = e.Tickets.SingleOrDefault(t => t.Id == number && t.State == "Confirmed") ?? throw new Conflict("Confirmed booking required.");
            t.Present = present; return Task.FromResult(Results.NoContent());
        }));
        staff.MapGet("/reports", async (Store db, ClaimsPrincipal p) => await db.Programmes.Where(e => p.IsInRole(Accounts.Admin) || e.Host == p.Id())
        .Select(e => new { e.Id, e.Title, e.Capacity, confirmed = e.Tickets.Count(t => t.State == "Confirmed"), waiting = e.Tickets.Count(t => t.State == "Waitlisted"), cancelled = e.Tickets.Count(t => t.State == "Cancelled"), attended = e.Tickets.Count(t => t.Present) }).ToListAsync());
        app.MapGet("/api/tickets", async (Store db, ClaimsPrincipal p) => await db.Tickets.Where(t => t.PersonId == p.Id()).OrderByDescending(t => t.Id).Select(t => new { t.Id, t.ProgrammeId, t.Programme.Title, t.Programme.Start, t.State, t.Seat, t.Present }).ToListAsync()).RequireAuthorization();
        app.MapGet("/api/inbox", async (Store db, ClaimsPrincipal p) =>
        {
            var end = DateTime.UtcNow.AddHours((await db.Preferences.SingleAsync()).Hours);
            var reminders = await db.Tickets.Where(t => t.PersonId == p.Id() && t.State == "Confirmed" && t.Programme.Start > DateTime.UtcNow && t.Programme.Start <= end).Select(t => "Upcoming · " + t.Programme.Title).ToListAsync();
            return reminders.Concat(await db.Alerts.Where(a => a.Recipient == p.Id()).OrderByDescending(a => a.Id).Select(a => a.Text).Take(100).ToListAsync());
        }).RequireAuthorization();
    }
}
