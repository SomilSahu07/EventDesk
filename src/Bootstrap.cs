using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
public static class Bootstrap
{
    public static async Task Run(Store db, UserManager<Person> users, IConfiguration config, bool local)
    {
        if (await db.Preferences.AnyAsync()) return;
        await using var tx = await db.Database.BeginTransactionAsync();
        async Task<Person> Add(string email, string role, string password)
        {
            var person = new Person { UserName = email, Email = email, Role = role, Name = local ? "Somil Sahu" : "Administrator" };
            Accounts.Require(await users.CreateAsync(person, password));
            return person;
        }
        var password = config["AdminPassword"] ?? throw new Exception("Set AdminPassword on first launch.");
        await Add(config["AdminEmail"] ?? (local ? "somil@eventdesk.com" : throw new Exception("Set AdminEmail.")), Accounts.Admin, password);
        if (local)
        {
            var host = await Add("org@eventdesk.com", Accounts.Host, password);
            AddProgrammes(db, host.Id);
            void Show(string title, string category, string venue, int days, bool numbered = true)
            {
                db.Add(new Programme { Title = title, Category = category, Venue = venue, Host = host.Id, Status = "Published", Start = DateTime.UtcNow.Date.AddDays(days).AddHours(13), Capacity = numbered ? 48 : 20, Numbered = numbered });
            }
            Show("College Music Night", "Music", "Bharat Bhavan, Bhopal", 7);
            Show("Kathak Sandhya", "Dance", "Kamani Auditorium, Delhi", 10);
            Show("Hindi Movie Night", "Cinema", "Campus Auditorium, Pune", 13);
            Show("Matka Painting Workshop", "Workshop", "Jawahar Kala Kendra, Jaipur", 18, false);
        }
        db.Add(new Preferences());
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    internal static void AddProgrammes(Store db, string host)
    {
        void Add(string title, string category, string venue, int days, int hour, bool numbered = true)
        {
            db.Add(new Programme
            {
                Host = host,
                Title = title,
                Category = category,
                Venue = venue,
                Start = DateTime.UtcNow.Date.AddDays(days).AddHours(hour).AddMinutes(30),
                Status = "Published",
                Numbered = numbered,
                Capacity = numbered ? 64 : 30
            });
        }
        Add("Campus Placement Seminar", "Training", "University Auditorium, Indore", 3, 5);
        Add("Excel for Office Work", "Workshop", "IT Training Centre, Pune", 5, 4, false);
        Add("IPL Auction", "Sports", "Student Hall, Mumbai", 8, 9);
        Add("Music Concert", "Music", "Open Air Theatre, Bengaluru", 16, 13);
        Add("College Hackathon", "Hackathon", "Innovation Lab, Hyderabad", 11, 3, false);
        Add("Presentation Skills Workshop", "Training", "Business Centre, Gurugram", 14, 8);
        Add("Career Guidance Session", "Training", "College Seminar Hall, Lucknow", 19, 5);
        Add("Team Leadership Conference", "Conference", "Convention Centre, Chennai", 21, 4);
    }
}
