using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Novolis.Avalonia.Mobile;
using Novolis.IO.GitHub;

namespace StellarCartography;

/// <summary>Reads and writes the one universe file on GitHub. Other files in the repository stay put.</summary>
public sealed class GitHubUniverseSync(ISecureTokenStore tokens, IDeviceFlowPresenter presenter, UniverseSettings settings)
{
    public const string TokenKey = "github.universe";
    readonly GitHubDeviceAuth _device = new();
    readonly HttpClient _http = new(new SocketsHttpHandler());

    public async Task<string?> TokenAsync(CancellationToken cancellationToken)
    {
        var token = await tokens.GetAsync(TokenKey, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    public async Task SignInAsync(CancellationToken cancellationToken)
    {
        var clientId = settings.GitHubClientId;
        if (string.IsNullOrWhiteSpace(clientId))
            throw new InvalidOperationException("Set a GitHub client id in universe.settings.json.");

        var scope = clientId.StartsWith("Iv", StringComparison.OrdinalIgnoreCase) ? null : "repo";
        var device = await _device.RequestDeviceCodeAsync(clientId, scope, cancellationToken).ConfigureAwait(false);
        await presenter.PresentAsync(device.UserCode, device.VerificationUriComplete, cancellationToken).ConfigureAwait(false);
        var token = await _device.WaitForAccessTokenAsync(clientId, device, cancellationToken).ConfigureAwait(false);
        await tokens.SetAsync(TokenKey, token, cancellationToken).ConfigureAwait(false);
    }

    public async Task<UniverseDocument?> PullAsync(CancellationToken cancellationToken)
    {
        var token = await TokenAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Sign in before pulling the universe.");
        var (body, _) = await GetAsync(token, cancellationToken).ConfigureAwait(false);
        return body is null ? null : UniverseDocument.FromJson(body);
    }

    public async Task PushAsync(UniverseDocument document, CancellationToken cancellationToken)
    {
        var token = await TokenAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Sign in before pushing the universe.");
        var (_, sha) = await GetAsync(token, cancellationToken).ConfigureAwait(false);
        var payload = new Dictionary<string, string>
        {
            ["message"] = "Update the universe chart",
            ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(document.ToJson())),
            ["branch"] = "main",
        };
        if (!string.IsNullOrWhiteSpace(sha))
            payload["sha"] = sha;

        using var request = new HttpRequestMessage(HttpMethod.Put, ContentsUri())
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        Authorize(request, token);
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(GitHubFailure((int)response.StatusCode, text));
    }

    async Task<(string? Body, string? Sha)> GetAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ContentsUri());
        Authorize(request, token);
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return (null, null);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(GitHubFailure((int)response.StatusCode, text));

        using var json = JsonDocument.Parse(text);
        var sha = json.RootElement.TryGetProperty("sha", out var shaElement) ? shaElement.GetString() : null;
        if (!json.RootElement.TryGetProperty("content", out var contentElement))
            return (null, sha);
        var encoded = contentElement.GetString() ?? "";
        var bytes = Convert.FromBase64String(string.Concat(encoded.Where(ch => !char.IsWhiteSpace(ch))));
        return (Encoding.UTF8.GetString(bytes), sha);
    }

    Uri ContentsUri() => new($"https://api.github.com/repos/{settings.Owner}/{settings.Repo}/contents/{settings.GitHubPath}");

    static void Authorize(HttpRequestMessage request, string token)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.ParseAdd("Novolis.StellarCartography");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    static string GitHubFailure(int status, string body)
    {
        if (status is 401 or 403)
            return "GitHub refused the universe file. The signed-in app needs contents access to frankhaugen/books. " + Trim(body);
        return "GitHub returned " + status.ToString(System.Globalization.CultureInfo.InvariantCulture) + ". " + Trim(body);
    }

    static string Trim(string body) => body.Length <= 280 ? body : body[..280];
}
