using System.Net;

namespace TimeClock.Api.Tests.Api;

/// <summary>Framework-generated errors are ProblemDetails with a code (Decision 10).</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ErrorResponseTests(SqlServerFixture database) : IDisposable
{
    private readonly ApiFactory _factory = new(
        database.ConnectionString, new ApiFactoryOptions { IncludeProbeController = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unhandled_exception_is_500_internal_error_without_details()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/test-probe/throw", Ct);

        var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError, "INTERNAL_ERROR");
        Assert.DoesNotContain("Secret internal detail", problem.GetRawText());
        Assert.DoesNotContain("InvalidOperationException", problem.GetRawText());
    }

    [Fact]
    public async Task Unknown_route_without_token_is_401_so_routes_cannot_be_probed_anonymously()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/does-not-exist", Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Unknown_route_with_token_is_404_not_found()
    {
        using var client = _factory.CreateClientFor(await database.AddEmployeeAsync());

        var response = await client.GetAsync("/api/does-not-exist", Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Wrong_method_with_token_is_405_method_not_allowed()
    {
        using var client = _factory.CreateClientFor(await database.AddEmployeeAsync());

        var response = await client.DeleteAsync("/test-probe/unmarked", Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED");
    }

    public void Dispose() => _factory.Dispose();
}
