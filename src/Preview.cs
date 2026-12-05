using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;

// Only a validated JWT can select an existing preview. Closing the last
// connection discards the SQLite database, including all evaluator changes.
public sealed class Preview
{
    static readonly MemoryCache Sessions = new(new MemoryCacheOptions { SizeLimit = 32 });
    public string? Id { get; private set; }
    public string? Connection { get; private set; }
    public bool Select(string id)
    {
        if (!Sessions.TryGetValue(id, out string? connection) || connection == null) return false;
        Id = id;
        Connection = connection;
        return true;
    }

    public static void Map(WebApplication app, SymmetricSecurityKey key)
    {
        app.MapPost("/api/preview", async (Change input, Preview preview) =>
        {
            if (input.Value is not (Accounts.Admin or Accounts.Host or Accounts.Guest))
                return Results.BadRequest();
            if (preview.Id == null)
            {
                var id = Guid.NewGuid().ToString("N");
                var connection = $"Data Source={id};Mode=Memory;Cache=Shared;Pooling=False";
                var keeper = new SqliteConnection(connection);
                keeper.Open();
                Sessions.Set(id, connection, new MemoryCacheEntryOptions()
                    .SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(30))
                    .RegisterPostEvictionCallback((_, _, _, _) => keeper.Dispose()));
                if (!preview.Select(id)) throw new Conflict("Demo is busy. Try again shortly.");
                using var fresh = new Store(new DbContextOptionsBuilder<Store>().UseSqlite(connection).Options);
                fresh.Database.EnsureCreated();
                fresh.Database.ExecuteSqlRaw("PRAGMA max_page_count=1024");
                Person Add(string login, string role, string name = "Somil")
                {
                    var email = login + "@demo.invalid";
                    var person = new Person { Name = name, Role = role, Email = email, UserName = email,
                        NormalizedEmail = email.ToUpperInvariant(), NormalizedUserName = email.ToUpperInvariant() };
                    fresh.Add(person);
                    return person;
                }
                Add("somil.admin", Accounts.Admin);
                Add("somil.participant", Accounts.Guest);
                var guest = Add("ravi", Accounts.Guest, "Ravi");
                Bootstrap.AddProgrammes(fresh, Add("somil.organiser", Accounts.Host).Id);
                fresh.Add(new Preferences());
                var full = fresh.Programmes.Local.First(e => !e.Numbered);
                full.Capacity = 1;
                fresh.Tickets.Add(new Ticket { Programme = full, Person = guest });
                fresh.SaveChanges();
            }
            // Always open the isolated store explicitly, even when starting from a live login.
            using var db = new Store(new DbContextOptionsBuilder<Store>().UseSqlite(preview.Connection!).Options);
            var u = db.Users.OrderByDescending(x => x.UserName!.StartsWith("somil.")).ThenBy(x => x.UserName).FirstOrDefault(x => x.Role == input.Value)
                ?? throw new Conflict("No demo member has this role. Exit and start a fresh demo.");
            var jwt = new JwtSecurityToken("EventDesk", "desk",
                [new("preview", preview.Id!), new("sub", u.Id), new("version", u.SecurityStamp!), new("role", u.Role)],
                expires: DateTime.UtcNow.AddMinutes(30), signingCredentials: new(key, "HS256"));
            return Results.Ok(new {
                token = new JwtSecurityTokenHandler().WriteToken(jwt),
                person = new { u.Id, u.Name, u.Email, u.Role },
                events = await Calendar.List(db, u.Id, u.Role == Accounts.Admin, u.Role == Accounts.Host)
            });
        }).RequireRateLimiting("login");
    }
}
