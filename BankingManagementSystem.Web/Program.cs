using BankingManagementSystem.Infrastructure;
using BankingManagementSystem.Infrastructure.Data;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Listen on Render's PORT environment variable, falling back to port 8080 when no URLs are configured.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}
else if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS"))
         && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS"))
         && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS")))
{
    builder.WebHost.UseUrls("http://0.0.0.0:8080");
}

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
builder.Services.AddInfrastructure(builder.Configuration);

// Trust Render's reverse proxy headers (X-Forwarded-For, X-Forwarded-Proto)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();

var runningInContainer = string.Equals(
    Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"),
    "true",
    StringComparison.OrdinalIgnoreCase);

if (runningInContainer)
{
    var connectionString = app.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;
    if (connectionString.Contains("SQLEXPRESS", StringComparison.OrdinalIgnoreCase)
        || connectionString.Contains("Trusted_Connection=True", StringComparison.OrdinalIgnoreCase))
    {
        var startupLogger = app.Services.GetRequiredService<ILogger<Program>>();
        startupLogger.LogWarning(
            "DefaultConnection targets a local Windows SQL Server instance. Set ConnectionStrings__DefaultConnection in your deployment environment.");
    }
}

// Seed initial database and demo users (with brief startup retries inside containers for remote/serverless SQL wakeup)
var maxSeedAttempts = runningInContainer ? 3 : 1;
for (var attempt = 1; attempt <= maxSeedAttempts; attempt++)
{
    try
    {
        await DbInitializer.SeedAsync(app.Services);
        break;
    }
    catch (Exception ex) when (attempt < maxSeedAttempts)
    {
        var logger = app.Services.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Database initialization attempt {Attempt}/{MaxAttempts} failed; retrying in 5s.", attempt, maxSeedAttempts);
        await Task.Delay(TimeSpan.FromSeconds(5));
    }
    catch (Exception ex)
    {
        var logger = app.Services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the database.");
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

app.UseStatusCodePagesWithReExecute("/Home/NotFoundPage", "?code={0}");

// Render terminates TLS at the edge proxy and forwards HTTP to the container.
if (!runningInContainer && string.IsNullOrWhiteSpace(port))
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
