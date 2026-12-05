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
builder.Services.AddScoped<Preview>();
builder.Services.AddDbContext<Store>((services, o) =>
{
    if (services.GetRequiredService<Preview>().Connection is string demo) o.UseSqlite(demo);
    else if (sql == null) o.UseSqlite(config["LocalDatabase"] ?? "Data Source=desk.db");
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
        if (ctx.Principal!.FindFirstValue("preview") is string id &&
            !ctx.HttpContext.RequestServices.GetRequiredService<Preview>().Select(id))
        {
            ctx.Fail("Demo expired.");
            return;
        }
        var db = ctx.HttpContext.RequestServices.GetRequiredService<Store>();
        var person = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == ctx.Principal!.FindFirstValue("sub"));
        if (person == null || person.SecurityStamp != ctx.Principal!.FindFirstValue("version") || person.Role != ctx.Principal!.FindFirstValue("role")) ctx.Fail("Sign in again.");
    };
});
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new() { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
var setupLock = new SemaphoreSlim(1, 1);
bool ready = false;

// Let the page and SQLite demo start even if Azure SQL is still resuming.
// Only one live request at a time may apply migrations and seed the database.
async Task EnsureReady(CancellationToken cancelled)
{
    if (Volatile.Read(ref ready)) return;
    await setupLock.WaitAsync(cancelled);
    try
    {
        if (ready) return;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        if (sql != null) await db.Database.MigrateAsync();
        else await db.Database.EnsureCreatedAsync();
        await Bootstrap.Run(db, scope.ServiceProvider.GetRequiredService<UserManager<Person>>(), config, local);
        Volatile.Write(ref ready, true);
    }
    finally { setupLock.Release(); }
}
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'";
    try { await next(); }
    catch (Exception ex) when (!ctx.Response.HasStarted &&
        ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 40613 or 40197 or 40501 or -2 })
    {
        app.Logger.LogWarning("SQL temporarily unavailable for {Path}", ctx.Request.Path);
        ctx.Response.StatusCode = 503;
        ctx.Response.Headers.RetryAfter = "5";
        await ctx.Response.WriteAsJsonAsync(new { error = "Database temporarily unavailable. Check the result before trying again." });
    }
    catch (Conflict ex) { ctx.Response.StatusCode = 409; await ctx.Response.WriteAsJsonAsync(new { error = ex.Message }); }
});
app.UseDefaultFiles();
// Compress only public, fingerprinted Vite assets. Never cache API responses.
app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/assets"), branch => branch.UseResponseCompression());
app.UseStaticFiles(new StaticFileOptions {
    OnPrepareResponse = file => {
        if (file.Context.Request.Path.StartsWithSegments("/assets"))
            file.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
        else if (file.File.Name.EndsWith(".jpg"))
            file.Context.Response.Headers.CacheControl = "public,max-age=3600";
        else file.Context.Response.Headers.CacheControl = "no-cache";
    }
});
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Headers.ContainsKey("Authorization") && ctx.User.Identity?.IsAuthenticated != true)
    {
        ctx.Response.StatusCode = 401;
        return;
    }
    if (ctx.User.HasClaim(c => c.Type == "preview") && ctx.Request.Path.StartsWithSegments("/api/account"))
    {
        ctx.Response.StatusCode = 403;
        return;
    }
    await next();
});
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path;
    bool demo = ctx.User.HasClaim(c => c.Type == "preview") || path == "/api/preview";
    if (sql != null && path.StartsWithSegments("/api/account") && !demo)
    {
        // Retry a resuming connection before the handler runs. Never replay credentials or writes.
        var db = ctx.RequestServices.GetRequiredService<Store>();
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                await EnsureReady(ctx.RequestAborted);
                await db.Database.OpenConnectionAsync(ctx.RequestAborted);
                break;
            }
            catch (Exception ex) when (attempt < 2 &&
                ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 40613 })
            {
                await Task.Delay(3000, ctx.RequestAborted);
            }
        }
    }
    else if (path == "/health" || (path.StartsWithSegments("/api") && !demo))
        await EnsureReady(ctx.RequestAborted);
    await next();
});
Preview.Map(app, key);
app.MapGet("/health", async (Store db) => await db.Database.CanConnectAsync() ? Results.Ok(new { status = "healthy" }) : Results.StatusCode(503));
Accounts.Map(app, key);
Calendar.Map(app);
app.Run();
