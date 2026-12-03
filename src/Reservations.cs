public static class Reservations
{
    public static Ticket Reserve(Programme p, string person, int? seat)
    {
        if (p.Status != "Published" || p.Start <= DateTime.UtcNow) throw new Conflict("Registration is closed.");
        if (p.Tickets.Any(t => t.PersonId == person && t.State != "Cancelled")) throw new Conflict("Already registered.");
        var active = p.Tickets.Where(t => t.State == "Confirmed").ToList();
        bool full = active.Count >= p.Capacity;
        if (seat.HasValue && (!p.Numbered || seat < 1 || seat > p.Capacity || full || active.Any(t => t.Seat == seat)))
            throw new Conflict("Seat unavailable. Choose another.");
        if (!full && p.Numbered && seat == null) throw new Conflict("Select a seat first.");
        var ticket = new Ticket { PersonId = person, Seat = seat, State = full ? "Waitlisted" : "Confirmed" };
        p.Tickets.Add(ticket);
        return ticket;
    }
    public static Ticket? Cancel(Programme p, Ticket ticket)
    {
        if (ticket.State == "Cancelled" || p.Start <= DateTime.UtcNow) throw new Conflict("Cancellation is closed.");
        bool freesPlace = ticket.State == "Confirmed";
        ticket.State = "Cancelled";
        ticket.Present = false;
        return freesPlace ? p.Tickets.Where(t => t.State == "Waitlisted").MinBy(t => t.Id) : null;
    }
}
public class Conflict(string message) : Exception(message);
