using System.Text.Json;
using WireMock.Logging;
using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// WireMock stand-in for the FlexForms API: the platform endpoints the Web host bootstraps from
/// (host config, tenant resolution, tenant config) and the business endpoints pages call.
/// Paths match case-insensitively, as ASP.NET Core routing does.
/// </summary>
public sealed class StubFlexFormsApi : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly WireMockServer _server = WireMockServer.Start();

    public string BaseUrl => _server.Url!;

    public IEnumerable<ILogEntry> Requests => _server.LogEntries;

    /// <summary>Requests no stub matched. A page that renders should leave none.</summary>
    public IReadOnlyList<string> UnmatchedRequests => _server.LogEntries
        .Where(e => e.MappingGuid is null)
        .Select(e => $"{e.RequestMessage.Method} {e.RequestMessage.Path}{e.RequestMessage.RawQuery}")
        .ToList();

    public static IRequestBuilder Request(string method, string path)
        => WireMock.RequestBuilders.Request.Create()
            .WithPath(new WildcardMatcher(path, ignoreCase: true))
            .UsingMethod(method);

    /// <summary>A request made with <paramref name="user"/>'s exchanged API token.</summary>
    public static IRequestBuilder Request(string method, string path, TestUser user)
        => Request(method, path).WithHeader("Authorization", $"Bearer {user.ApiToken}");

    public void Get(string path, object body) => Respond(Request("GET", path), body);

    public void Respond(IRequestBuilder request, object? body, int status = 200, int priority = 10)
    {
        var response = Response.Create().WithStatusCode(status);
        if (body is not null)
        {
            response = response
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body, body.GetType(), Json));
        }

        _server.Given(request).AtPriority(priority).RespondWith(response);
    }

    public void Dispose() => _server.Stop();
}
