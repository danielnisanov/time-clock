using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace TimeClock.Api.Tests.Api;

/// <summary>JWT validation and the authenticated-by-default policy (Decision 11).</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AuthenticationTests(SqlServerFixture database) : IDisposable
{
    private const string UnmarkedEndpoint = "/test-probe/unmarked";

    private readonly ApiFactory _factory = new(
        database.ConnectionString, new ApiFactoryOptions { IncludeProbeController = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> GetWithTokenAsync(string? token, string path = UnmarkedEndpoint)
    {
        using var client = _factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.GetAsync(path, Ct);
    }

    [Fact]
    public async Task Unmarked_endpoint_requires_authentication()
    {
        // The probe action has no [Authorize] and no [AllowAnonymous]: only the fallback policy protects it.
        var response = await GetWithTokenAsync(token: null);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
    }

    [Fact]
    public async Task Unmarked_endpoint_accepts_a_token_issued_by_the_app()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);

        var response = await client.GetAsync(UnmarkedEndpoint, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Hand_made_token_with_valid_claims_is_accepted()
    {
        // Control for the rejection tests below: the same construction with correct values works.
        var employee = await database.AddEmployeeAsync();

        var response = await GetWithTokenAsync(
            TestTokens.Create(_factory.SigningKeyBytes, employee.Id, TestTokens.LongAgo, TestTokens.FarFuture));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public static TheoryData<string> RejectedTokenKinds => ["expired", "tampered", "wrong-key", "unsigned", "wrong-issuer", "wrong-audience", "garbage"];

    [Theory]
    [MemberData(nameof(RejectedTokenKinds))]
    public async Task Invalid_token_is_rejected_with_401(string kind)
    {
        var employee = await database.AddEmployeeAsync();
        var other = await database.AddEmployeeAsync();
        var key = _factory.SigningKeyBytes;
        var valid = TestTokens.Create(key, employee.Id, TestTokens.LongAgo, TestTokens.FarFuture);

        var token = kind switch
        {
            "expired" => TestTokens.Create(key, employee.Id, TestTokens.LongAgo, TestTokens.StillLongAgo),
            "tampered" => TestTokens.WithTamperedSubject(valid, other.Id),
            "wrong-key" => TestTokens.Create(new byte[32], employee.Id, TestTokens.LongAgo, TestTokens.FarFuture),
            "unsigned" => TestTokens.Unsigned(employee.Id),
            "wrong-issuer" => TestTokens.Create(key, employee.Id, TestTokens.LongAgo, TestTokens.FarFuture, issuer: "someone-else"),
            "wrong-audience" => TestTokens.Create(key, employee.Id, TestTokens.LongAgo, TestTokens.FarFuture, audience: "someone-else"),
            _ => "not-a-jwt",
        };

        var response = await GetWithTokenAsync(token);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        // IncludeErrorDetails = false: the reason is not disclosed.
        Assert.DoesNotContain(response.Headers.WwwAuthenticate, h => h.Parameter?.Contains("error") == true);
    }

    // Malformed or oversized Authorization headers (plan 007). TestServer does not apply Kestrel's
    // 32 KB header limit; the 431 above that limit was checked by hand against Docker Compose.
    public static TheoryData<string> MalformedAuthorizationHeaders =>
    [
        "Basic YW5uYS5rZWxsZXI6cGFzc3dvcmQ=",
        "Bearer",
        "Bearer ",
        "Bearer a.b.c",
        "Bearer " + new string('a', 20_000),
        "Bearer " + new string('a', 7_000) + "." + new string('b', 7_000) + "." + new string('c', 6_000),
    ];

    [Theory]
    [MemberData(nameof(MalformedAuthorizationHeaders))]
    public async Task Malformed_or_oversized_authorization_header_is_rejected_with_401(string header)
    {
        using var client = _factory.CreateClient();
        Assert.True(client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", header));

        var response = await client.GetAsync(UnmarkedEndpoint, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Token_of_a_deleted_employee_is_rejected_with_401()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);
        await using (var db = database.CreateContext())
        {
            db.Employees.Remove(await db.Employees.FindAsync([employee.Id], Ct) ?? throw new InvalidOperationException());
            await db.SaveChangesAsync(Ct);
        }

        var response = await client.GetAsync(UnmarkedEndpoint, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Health_is_anonymous()
    {
        var response = await GetWithTokenAsync(token: null, "/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Only_allowlisted_endpoints_are_anonymous()
    {
        // Uses the app without the probe controller: these are the real endpoints.
        using var plainFactory = new ApiFactory(database.ConnectionString);
        _ = plainFactory.CreateClient();

        var anonymous = plainFactory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .Order()
            .ToList();

        Assert.Equal(["/api/auth/login", "/health"], anonymous);
    }

    public void Dispose() => _factory.Dispose();
}
