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
}
