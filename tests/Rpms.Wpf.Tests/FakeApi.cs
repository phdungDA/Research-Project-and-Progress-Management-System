using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;
using Rpms.Wpf.Execution;

namespace Rpms.Wpf.Tests;

/// <summary>An ApiClient whose HTTP calls are answered by a function; every request is recorded.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) },
    };

    private readonly Func<HttpRequestMessage, string?, HttpResponseMessage> _respond;

    public FakeApi(Func<HttpRequestMessage, string?, HttpResponseMessage> respond)
    {
        _respond = respond;
        Client = new ApiClient(new HttpClient(this), new Uri("http://localhost/"), new SessionStore());
    }

    public ApiClient Client { get; }

    /// <summary>"METHOD path" of every request, and its body text.</summary>
    public List<(string Call, string? Body)> Requests { get; } = [];

    public IEnumerable<string> Calls => Requests.Select(r => r.Call);

    public static HttpResponseMessage Ok(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body, body.GetType(), options: Json) };

    public static HttpResponseMessage Problem(HttpStatusCode status, string errorCode, string detail, object? errors = null) =>
        new(status)
        {
            Content = JsonContent.Create(new Dictionary<string, object?>
            {
                ["status"] = (int)status, ["errorCode"] = errorCode, ["detail"] = detail, ["errors"] = errors,
            }, options: Json),
        };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        var path = request.RequestUri!.PathAndQuery.Replace("/api/v1/", string.Empty);
        Requests.Add(($"{request.Method} {path}", body));
        return _respond(request, body);
    }

    public static CurrentUserResponse User(params string[] roles) => new(1, "u@example.com", "User", 1, 1, roles);

    public static ExecutionRoles Pi => ExecutionRoles.From(User("ROLE_PI"));

    public static ExecutionRoles Researcher => ExecutionRoles.From(User("ROLE_RES"));

    public static ExecutionRoles Office => ExecutionRoles.From(User("ROLE_RO"));
}
