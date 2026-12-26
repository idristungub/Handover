using System.Reflection;
using System.Threading.RateLimiting;
using Handover.Web.Data;
using Handover.Web.Support;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<HandoverDb>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<RuleFilter>();
    // Every form must carry a hidden token, so other websites cannot submit forms for a logged-in user.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

// Login cookies are encrypted. In a web farm every server needs the same keys, or a cookie from one fails on the next.
var protection = builder.Services.AddDataProtection().SetApplicationName("Handover");
if (builder.Configuration["DataProtection:KeyFolder"] is { Length: > 0 } keyFolder)
    protection.PersistKeysToFileSystem(new DirectoryInfo(keyFolder));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "Handover";
    options.LoginPath = "/Account/Login";
    options.ExpireTimeSpan = TimeSpan.FromHours(1);
});
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

if (args.Contains("--install-database"))
{
    DatabaseInstaller.Install(app.Configuration);
    Console.WriteLine("The database is ready.");
    return;
}
if (app.Environment.IsDevelopment())
{
    DatabaseInstaller.Install(app.Configuration);
    if (app.Configuration.GetValue<bool>("Demo:LoadData"))
        await DemoData.LoadAsync(app.Services.GetRequiredService<HandoverDb>(), DateTime.UtcNow);
}
else
{
    app.UseExceptionHandler("/error.html").UseHsts();
}

app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    // Vue builds its templates in the browser, which needs 'unsafe-eval'. Scripts still only load from this site.
    headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self' 'unsafe-eval'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'";
    headers.XContentTypeOptions = "nosniff";
    return next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
app.MapGet("/health", async (HandoverDb db) =>
{
    var healthy = await db.IsHealthyAsync();
    return Results.Json(new { status = healthy ? "Healthy" : "Unhealthy", version }, statusCode: healthy ? 200 : 503);
}).AllowAnonymous();
app.MapControllerRoute("default", "{controller=Tickets}/{action=Index}/{id?}");

app.Run();

public partial class Program;
