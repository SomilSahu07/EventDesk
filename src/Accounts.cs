using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.IdentityModel.Tokens.Jwt;

public record Credentials(string Email, string Password, string? Name, string? Code);
public record Change(string Value);
public static class Accounts
{
    public const string Admin = "Super Admin", Host = "Event Organiser", Guest = "Participant";
    public static string Id(this ClaimsPrincipal caller) => caller.FindFirstValue("sub")!;
    static object View(Person u) => new { u.Id, u.Name, u.Email, u.Role };
    public static void Require(IdentityResult result)
    {
        if (!result.Succeeded) throw new Conflict(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
    static string Hash(string value) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    sealed record RecoveryCode(string Code);
    static async Task<RecoveryCode> Recovery(UserManager<Person> users, Person person)
    {
        string code = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        Require(await users.SetAuthenticationTokenAsync(person, "Desk", "Recovery", Hash(code)));
        return new(code);
    }
    static string IssueToken(Person u, SymmetricSecurityKey key)
    {
        var jwt = new JwtSecurityToken("EventDesk", "desk", [new("sub", u.Id), new("version", u.SecurityStamp!), new("role", u.Role)], expires: DateTime.UtcNow.AddHours(1), signingCredentials: new(key, "HS256"));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }
    public static void Map(WebApplication app, SymmetricSecurityKey key)
    {
        var auth = app.MapGroup("/api/account").RequireRateLimiting("login");
        auth.MapPost("/register", async (Credentials c, UserManager<Person> users, Store db) =>
        {
            if (string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 80 || string.IsNullOrWhiteSpace(c.Email) || c.Email.Length > 254 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(c.Email)) throw new Conflict("Enter your full name and email.");
            await using var tx = await db.Database.BeginTransactionAsync();
            var u = new Person { Name = c.Name.Trim(), Email = c.Email.Trim(), UserName = c.Email.Trim() };
            Require(await users.CreateAsync(u, c.Password ?? ""));
            var result = await Recovery(users, u);
            await tx.CommitAsync();
            return new { result.Code, token = IssueToken(u, key), person = View(u) };
        });
        auth.MapPost("/login", async (Credentials c, UserManager<Person> users) =>
        {
            var u = await users.FindByEmailAsync(c.Email?.Trim() ?? "");
            if (u == null || u.Role == "Removed" || await users.IsLockedOutAsync(u)) return Results.Unauthorized();
            if (!await users.CheckPasswordAsync(u, c.Password ?? ""))
            {
                await users.AccessFailedAsync(u);
                return Results.Unauthorized();
            }
            await users.ResetAccessFailedCountAsync(u);
            return Results.Ok(new { token = IssueToken(u, key), person = View(u) });
        });
        auth.MapPost("/reset", async (Credentials c, UserManager<Person> users, Store db) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var u = await users.FindByEmailAsync(c.Email?.Trim() ?? "");
            if (u == null || await users.GetAuthenticationTokenAsync(u, "Desk", "Recovery") != Hash(c.Code?.Trim() ?? "")) throw new Conflict("Check your email and recovery code.");
            Require(await users.ResetPasswordAsync(u, await users.GeneratePasswordResetTokenAsync(u), c.Password ?? ""));
            var result = await Recovery(users, u);
            await tx.CommitAsync();
            return result;
        });
        var me = app.MapGroup("/api/profile").RequireAuthorization();
        me.MapGet("", async (ClaimsPrincipal p, Store db) => View(await db.Users.SingleAsync(u => u.Id == p.Id())));
        me.MapPut("", async (Change c, ClaimsPrincipal p, UserManager<Person> users) =>
        {
            var u = (await users.FindByIdAsync(p.Id()))!;
            if (string.IsNullOrWhiteSpace(c.Value) || c.Value.Length > 80) throw new Conflict("Enter a name up to 80 characters.");
            u.Name = c.Value.Trim();
            Require(await users.UpdateAsync(u));
            return View(u);
        });
        me.MapPost("/code", async (ClaimsPrincipal p, UserManager<Person> users) => await Recovery(users, (await users.FindByIdAsync(p.Id()))!));
        var admin = app.MapGroup("/api/admin").RequireAuthorization(x => x.RequireRole(Admin));
        admin.MapGet("", async (Store db) => new { hours = (await db.Preferences.SingleAsync()).Hours, people = await db.Users.Where(u => u.Role != "Removed").OrderBy(u => u.Name).Select(u => new { u.Id, u.Email, u.Name, u.Role }).ToListAsync() });
        admin.MapPut("/hours/{hours:int}", async (int hours, Store db) =>
        {
            if (hours < 1 || hours > 168) throw new Conflict("Choose 1 to 168 hours.");
            (await db.Preferences.SingleAsync()).Hours = hours;
            await db.SaveChangesAsync();
        });
        admin.MapDelete("/member/{id}", async (string id, ClaimsPrincipal p, Store db, UserManager<Person> users) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Preferences.ExecuteUpdateAsync(s => s.SetProperty(x => x.Hours, x => x.Hours));
            if (id == p.Id() || !await db.Users.AnyAsync(u => u.Id == p.Id() && u.Role == Admin)) throw new Conflict("Cannot delete this account.");
            await db.Users.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Role, x => x.Role));
            var member = await users.FindByIdAsync(id) ?? throw new Conflict("Member unavailable.");
            if (await db.Tickets.AnyAsync(t => t.PersonId == id && t.State != "Cancelled" && t.Programme.Start > DateTime.UtcNow))
                throw new Conflict("Cancel upcoming registrations from the roster first.");
            await db.Programmes.Where(e => e.Host == id).ExecuteUpdateAsync(s => s.SetProperty(e => e.Host, p.Id()));
            await db.Alerts.Where(x => x.Recipient == id).ExecuteDeleteAsync();
            Require(await users.RemoveAuthenticationTokenAsync(member, "Desk", "Recovery"));
            member.Name = "Deleted member";
            member.UserName = member.Email = id + "@deleted.invalid";
            member.PasswordHash = null;
            member.Role = "Removed";
            Require(await users.UpdateSecurityStampAsync(member));
            await tx.CommitAsync();
        });
        admin.MapPut("/role/{id}", async (string id, Change c, ClaimsPrincipal p, UserManager<Person> users, Store db) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Preferences.ExecuteUpdateAsync(s => s.SetProperty(x => x.Hours, x => x.Hours));
            if (id == p.Id() || c.Value is not (Admin or Host or Guest) || !await db.Users.AnyAsync(u => u.Id == p.Id() && u.Role == Admin)) throw new Conflict("Role change unavailable.");
            var person = await users.FindByIdAsync(id) ?? throw new Conflict("Member unavailable.");
            if (person.Role == "Removed") throw new Conflict("Member unavailable.");
            person.Role = c.Value;
            Require(await users.UpdateSecurityStampAsync(person));
            await tx.CommitAsync();
        });
    }
}
