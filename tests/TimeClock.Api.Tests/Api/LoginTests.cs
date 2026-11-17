using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TimeClock.Api.Tests.Api;

/// <summary>POST /api/auth/login (Decision 11).</summary>
[Collection(SqlServerCollection.Name)]
public sealed class LoginTests(SqlServerFixture database) : IDisposable
{
    private const string Password = "Correct-Horse-Battery-9!";

    private readonly ApiFactory _factory = new(
        database.ConnectionString, new ApiFactoryOptions { IncludeProbeController = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> LoginAsync(object body)
    {
        using var client = _factory.CreateClient();
        return await client.PostAsJsonAsync("/api/auth/login", body, Ct);
    }

    [Fact]
    public async Task Valid_credentials_return_a_working_bearer_token()
    {
        var employee = await database.AddEmployeeAsync(Password);

        var response = await LoginAsync(new { username = employee.Username, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Bearer", body.GetProperty("tokenType").GetString());
        Assert.Equal("Test Employee", body.GetProperty("displayName").GetString());
        Assert.True(body.GetProperty("expiresAtUtc").GetDateTime() > new DateTime(2026, 1, 1));

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/test-probe/unmarked", Ct)).StatusCode);
    }

    [Fact]
    public async Task Username_lookup_is_case_insensitive()
    {
        var employee = await database.AddEmployeeAsync(Password);

        var response = await LoginAsync(new { username = employee.Username.ToUpperInvariant(), password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Pins current behavior (plan 007), not an invariant: the username is not trimmed, and SQL
    // Server's "=" ignores trailing spaces (ANSI padding) but not leading ones. Usernames are
    // unique under the same comparison, so this cannot match a different employee.
    [Theory]
    [InlineData("{0} ", HttpStatusCode.OK)]
    [InlineData("{0}   ", HttpStatusCode.OK)]
    [InlineData(" {0}", HttpStatusCode.Unauthorized)]
    [InlineData("\t{0}", HttpStatusCode.Unauthorized)]
    public async Task Username_with_surrounding_spaces_follows_sql_server_comparison(string pattern, HttpStatusCode expected)
    {
        var employee = await database.AddEmployeeAsync(Password);

        var response = await LoginAsync(new { username = string.Format(pattern, employee.Username), password = Password });

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_identical_responses()
    {
        var employee = await database.AddEmployeeAsync(Password);

        var wrongPassword = await LoginAsync(new { username = employee.Username, password = "wrong-password" });
        var unknownUser = await LoginAsync(new { username = "nobody-" + Guid.NewGuid().ToString("N"), password = Password });

        var first = await ProblemAssert.IsProblemAsync(wrongPassword, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        var second = await ProblemAssert.IsProblemAsync(unknownUser, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(WithoutTraceId(first), WithoutTraceId(second));
    }

    [Theory]
    [InlineData("""{"username":"someone"}""")]
    [InlineData("""{"password":"something"}""")]
    [InlineData("""{"username":"","password":""}""")]
    [InlineData("""{"username":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","password":"x"}""")] // 65 chars
    [InlineData("""{"username": """)]                                                                                  // malformed JSON
    public async Task Invalid_login_body_is_400_validation_failed(string json)
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(
            "/api/auth/login", new StringContent(json, Encoding.UTF8, "application/json"), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task Non_json_login_body_is_415_unsupported_media_type()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(
            "/api/auth/login", new StringContent("username=a&password=b", Encoding.UTF8, "text/plain"), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE");
    }

    [Fact]
    public async Task Passwords_and_tokens_never_reach_the_logs()
    {
        var employee = await database.AddEmployeeAsync(Password);
        var response = await LoginAsync(new { username = employee.Username, password = Password });
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("accessToken").GetString()!;
        // A password typed into the username field must not be logged either.
        await LoginAsync(new { username = Password, password = "wrong" });
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await client.GetAsync("/test-probe/unmarked", Ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token + "tampered");
        await client.GetAsync("/test-probe/unmarked", Ct);

        var logs = _factory.Logs.Entries;
        Assert.NotEmpty(logs);
        Assert.DoesNotContain(logs, entry => entry.Contains(Password));
        Assert.DoesNotContain(logs, entry => entry.Contains(token));
        Assert.DoesNotContain(logs, entry => entry.Contains(token.Split('.')[2])); // the signature part alone
    }

    private static string WithoutTraceId(JsonElement problem)
    {
        var node = JsonNode.Parse(problem.GetRawText())!.AsObject();
        node.Remove("traceId");
        return node.ToJsonString();
    }

    public void Dispose() => _factory.Dispose();
}
