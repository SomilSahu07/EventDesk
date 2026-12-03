using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

public class Person : IdentityUser
{
    public string Name { get; set; } = "";
    public string Role { get; set; } = "Participant";
}
public class Programme
{
    public int Id { get; set; }
    public string Host { get; set; } = "";
    public string Title { get; set; } = "";
    public string Venue { get; set; } = "";
    public string Category { get; set; } = "";
    public DateTime Start { get; set; }
    public int Capacity { get; set; }
    public bool Numbered { get; set; }
    public string Status { get; set; } = "Draft";
    public List<Ticket> Tickets { get; set; } = [];
}
public class Ticket
{
    public int Id { get; set; }
    public int ProgrammeId { get; set; }
    public Programme Programme { get; set; } = null!;
    public string PersonId { get; set; } = "";
    public Person Person { get; set; } = null!;
    public int? Seat { get; set; }
    [MaxLength(16)] public string State { get; set; } = "Confirmed";
    public bool Present { get; set; }
}
public class Alert
{
    public int Id { get; set; }
    public string Recipient { get; set; } = "";
    public string Text { get; set; } = "";
}
public class Preferences
{
    public int Id { get; set; }
    public int Hours { get; set; } = 24;
}
public class Store(DbContextOptions<Store> options) : IdentityDbContext<Person>(options)
{
    public DbSet<Programme> Programmes => Set<Programme>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Preferences> Preferences => Set<Preferences>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Ticket>().HasIndex(t => new { t.ProgrammeId, t.PersonId }).IsUnique().HasFilter("[State] <> 'Cancelled'");
        model.Entity<Ticket>().HasIndex(t => new { t.ProgrammeId, t.Seat }).IsUnique().HasFilter("[State] = 'Confirmed' AND [Seat] IS NOT NULL");
    }
}
public class Design : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<Store>
{
    public Store CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<Store>().UseSqlServer("Server=localhost;Database=EventDesk").Options);
}
