public class ReservationsTests
{
    static Programme Open() => new() { Capacity = 1, Numbered = true, Start = DateTime.UtcNow.AddDays(1), Status = "Published" };
    [Fact]
    public void CancellationSelectsEarliestWaitingTicket()
    {
        var p = Open();
        var booked = Reservations.Reserve(p, "a", 1);
        var first = Reservations.Reserve(p, "b", null); first.Id = 2;
        Reservations.Reserve(p, "c", null).Id = 3;
        Assert.Equal("Waitlisted", first.State);
        Assert.Same(first, Reservations.Cancel(p, booked));
        Assert.Equal("Cancelled", booked.State);
    }
    [Fact]
    public void SeatAndParticipantMustBeUnique()
    {
        var p = Open(); p.Capacity = 2;
        Reservations.Reserve(p, "a", 1);
        Assert.Throws<Conflict>(() => Reservations.Reserve(p, "a", 2));
        Assert.Throws<Conflict>(() => Reservations.Reserve(p, "b", 1));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(null)]
    public void InvalidNumberedSelectionFails(int? seat) => Assert.Throws<Conflict>(() => Reservations.Reserve(Open(), "a", seat));
    [Fact]
    public void DraftCannotAcceptBookings()
    {
        var p = Open(); p.Status = "Draft";
        Assert.Throws<Conflict>(() => Reservations.Reserve(p, "a", 1));
    }
}
