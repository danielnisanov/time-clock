using System.Text.RegularExpressions;

namespace TimeClock.Api.Tests;

/// <summary>
/// Guards the enforcement of the local-clock ban (Decision 9): the analyzer setup cannot be
/// weakened silently, and every suppression carries an allowed CLAUDE.md rule 1 marker.
/// </summary>
public sealed partial class ClockBanEnforcementTests
{
    private static readonly string[] RequiredBannedSymbols =
    [
        "P:System.DateTime.Now",
        "P:System.DateTime.UtcNow",
        "P:System.DateTime.Today",
        "P:System.DateTimeOffset.Now",
        "P:System.DateTimeOffset.UtcNow",
        "P:System.TimeProvider.System",
        "T:System.Diagnostics.Stopwatch",
        "P:System.Environment.TickCount",
        "P:System.Environment.TickCount64",
    ];

    // The only allowed form of a suppression, one line, with an allowed category and a reason.
    [GeneratedRegex(@"^\s*#pragma warning disable RS0030 // CLAUDE\.md rule 1 exception: (jwt-lifetime|logging-diagnostics) - \S.*$")]
    private static partial Regex AllowedDisable();

    [GeneratedRegex(@"^\s*#pragma warning restore RS0030\s*$")]
    private static partial Regex Restore();

    private static string ApiProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TimeClock.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "src", "Backend", "TimeClock.Api");
    }

    [Fact]
    public void Banned_symbols_list_contains_every_local_clock_api()
    {
        var entries = File.ReadAllLines(Path.Combine(ApiProjectDirectory(), "BannedSymbols.txt"))
            .Select(line => line.Split(';')[0].Trim())
            .ToHashSet();

        Assert.All(RequiredBannedSymbols, symbol => Assert.Contains(symbol, entries));
    }

    [Fact]
    public void Analyzer_is_referenced_and_violations_are_errors()
    {
        var project = File.ReadAllText(Path.Combine(ApiProjectDirectory(), "TimeClock.Api.csproj"));

        Assert.Contains("Microsoft.CodeAnalysis.BannedApiAnalyzers", project);
        Assert.Contains("<AdditionalFiles Include=\"BannedSymbols.txt\" />", project);
        Assert.Matches(@"<WarningsAsErrors>[^<]*RS0030[^<]*</WarningsAsErrors>", project);
    }

    [Fact]
    public void Every_suppression_is_a_marked_allowed_exception()
    {
        var violations = Directory
            .EnumerateFiles(ApiProjectDirectory(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(path => File.ReadLines(path).Select((line, index) => (path, line, number: index + 1)))
            .Where(x => x.line.Contains("RS0030") && !AllowedDisable().IsMatch(x.line) && !Restore().IsMatch(x.line))
            .Select(x => $"{Path.GetFileName(x.path)}:{x.number}: {x.line.Trim()}")
            .ToList();

        Assert.Empty(violations);
    }
}
