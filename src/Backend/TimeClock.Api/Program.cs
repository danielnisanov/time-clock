using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Auth;
using TimeClock.Api.Data;
using TimeClock.Api.Errors;
using TimeClock.Api.Shifts;
using TimeClock.Api.Time;

// Fail fast: the Europe/Zurich rules are required to display shift times and to validate
// offsets returned by the time API, so the application must not start without them.
ZurichTimeZone.Load();

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("TimeClock")
    ?? throw new InvalidOperationException(
        "Connection string 'TimeClock' is not configured. See README.md for local setup.");

builder.Services.AddDbContext<TimeClockDbContext>(options =>
{
    options.UseSqlServer(connectionString);

    // Demo employees exist only in Development (CLAUDE.md rule 2). EF Core runs the seed
    // when migrations are applied at startup.
    if (builder.Environment.IsDevelopment())
    {
        options.UseAsyncSeeding(DevelopmentSeed.SeedAsync);
    }
});
builder.Services.AddAuthoritativeTime(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddScoped<ShiftService>();
builder.Services.AddProblemDetails(ApiProblemDetails.Configure);
builder.Services.AddExceptionHandler<TimeServiceUnavailableExceptionHandler>();
builder.Services.AddHealthChecks().AddDbContextCheck<TimeClockDbContext>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Decision 8: the schema is migrated automatically only in Development. Every other
    // environment applies migrations with an explicit command.
    await using (var scope = app.Services.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<TimeClockDbContext>();
        await db.Database.MigrateAsync();
    }

    app.MapOpenApi();
}

app.UseExceptionHandler();
// Bodyless error responses (404, 405, 401 challenges) become ProblemDetails with a code.
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
// Anonymous by design (Decision 11): only login and /health skip the fallback policy.
app.MapHealthChecks("/health").AllowAnonymous();

await app.RunAsync();

/// <summary>Entry point; partial so integration tests can use WebApplicationFactory.</summary>
public partial class Program;
