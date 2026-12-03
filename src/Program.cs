using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
bool local = builder.Environment.IsDevelopment();
string? sql = config.GetConnectionString("Desk");
if (!local && string.IsNullOrEmpty(sql)) throw new Exception("Set ConnectionStrings__Desk.");
builder.Services.AddDbContext<Store>(o =>
{
    if (sql == null) o.UseSqlite(config["LocalDatabase"] ?? "Data Source=desk.db");
    else o.UseSqlServer(sql);
});
builder.Services.AddIdentityCore<Person>(o =>
{
    o.Password.RequiredLength = 10;
    o.User.RequireUniqueEmail = true;
}).AddEntityFrameworkStores<Store>().AddDefaultTokenProviders();
builder.Services.AddDataProtection();
var bytes = config["SigningKey"] is string secret ? Convert.FromBase64String(secret) : local ? RandomNumberGenerator.GetBytes(32) : Array.Empty<byte>();
if (bytes.Length < 32) throw new Exception("Set SigningKey to 32 random bytes encoded as Base64.");
var key = new SymmetricSecurityKey(bytes);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new() { ValidIssuer = "EventDesk", ValidAudience = "desk", IssuerSigningKey = key, ValidateIssuerSigningKey = true, RoleClaimType = "role", ValidAlgorithms = ["HS256"] };
    o.Events.OnTokenValidated = async ctx =>
    {
        var db = ctx.HttpContext.RequestServices.GetRequiredService<Store>();
        var person = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == ctx.Principal!.FindFirstValue("sub"));
        if (person == null || person.SecurityStamp != ctx.Principal!.FindFirstValue("version") || person.Role != ctx.Principal!.FindFirstValue("role")) ctx.Fail("Sign in again.");
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new() { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'";
    try { await next(); }
    catch (Conflict ex) { ctx.Response.StatusCode = 409; await ctx.Response.WriteAsJsonAsync(new { error = ex.Message }); }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", async (Store db) => await db.Database.CanConnectAsync() ? Results.Ok(new { status = "healthy" }) : Results.StatusCode(503));
Accounts.Map(app, key);
Calendar.Map(app);
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Store>();
    if (sql != null) await db.Database.MigrateAsync();
    else await db.Database.EnsureCreatedAsync();
    await Bootstrap.Run(db, scope.ServiceProvider.GetRequiredService<UserManager<Person>>(), config, local);
}
app.Run();
