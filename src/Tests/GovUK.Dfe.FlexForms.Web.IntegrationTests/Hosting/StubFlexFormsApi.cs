using System.Text.Json;
using WireMock;
using WireMock.Logging;
using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using WireMock.Types;
using WireMock.Util;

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

    /// <summary>
    /// Requests the Web host sent that match <paramref name="method"/> and the <paramref name="path"/>
    /// wildcard, oldest first.
    /// </summary>
    public IReadOnlyList<IRequestMessage> Received(string method, string path)
    {
        var matcher = new WildcardMatcher(path, ignoreCase: true);
        return _server.LogEntries
            .Select(e => e.RequestMessage)
            .Where(r => string.Equals(r.Method, method, StringComparison.OrdinalIgnoreCase)
                        && matcher.IsPerfectMatch(r.Path))
            .ToList();
    }

    /// <summary>Stubs a response. Giving <paramref name="id"/> replaces the stub given that id before.</summary>
    public void Respond(IRequestBuilder request, object? body, int status = 200, int priority = 10, Guid? id = null)
    {
        var response = Response.Create().WithStatusCode(status);
        if (body is not null)
        {
            response = response
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body, body.GetType(), Json));
        }

        var stub = _server.Given(request).AtPriority(priority);
        if (id is { } guid)
        {
            stub = stub.WithGuid(guid);
        }

        stub.RespondWith(response);
    }

    /// <summary>
    /// Stubs an HTML answer from something in front of the API, such as the Application Gateway firewall:
    /// the generated client cannot read it as JSON.
    /// </summary>
    public void RespondWithGatewayPage(IRequestBuilder request, int status, string html, int priority = 1)
        => _server.Given(request).AtPriority(priority).RespondWith(Response.Create()
            .WithStatusCode(status)
            .WithHeader("Content-Type", "text/html")
            .WithHeader("Server", "Microsoft-Azure-Application-Gateway/v2")
            .WithBody(html));

    /// <summary>
    /// Stubs a 200 whose body <paramref name="body"/> makes as each request arrives, for an endpoint that
    /// answers with what the Web host sent it earlier.
    /// </summary>
    public void Respond(IRequestBuilder request, Func<object> body, int priority = 10)
        => _server.Given(request).AtPriority(priority).RespondWith(Response.Create().WithCallback(_ =>
        {
            var value = body();
            return new ResponseMessage
            {
                StatusCode = 200,
                Headers = new Dictionary<string, WireMockList<string>> { ["Content-Type"] = new("application/json") },
                BodyData = new BodyData
                {
                    BodyAsString = JsonSerializer.Serialize(value, value.GetType(), Json),
                    DetectedBodyType = BodyType.String,
                },
            };
        }));

    /// <summary>Removes the stub given <paramref name="id"/>, so the ones under it answer again.</summary>
    public void Remove(Guid id) => _server.DeleteMapping(id);

    public void Dispose() => _server.Stop();
}
