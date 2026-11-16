using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Data;
using TimeClock.Api.Time;

// Fail fast: the Europe/Zurich rules are required to display shift times and to validate
// offsets returned by the time API, so the application must not start without them.
ZurichTimeZone.Load();

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("TimeClock")
    ?? throw new InvalidOperationException(
        "Connection string 'TimeClock' is not configured. See README.md for local setup.");

builder.Services.AddDbContext<TimeClockDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks().AddDbContextCheck<TimeClockDbContext>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
