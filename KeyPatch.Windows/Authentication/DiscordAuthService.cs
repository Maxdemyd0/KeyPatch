using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KeyPatch.Windows.Authentication;

public sealed class DiscordAuthService : IDisposable
{
    public const string RedirectUri = "http://127.0.0.1:53682/callback/";

    private readonly string _clientId;
    private readonly HttpClient _httpClient = new();

    public DiscordAuthService(string clientId)
    {
        _clientId = clientId;
    }

    public async Task<DiscordUser> SignInAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_clientId))
        {
            throw new InvalidOperationException(
                "Set KEYPATCH_DISCORD_CLIENT_ID to your Discord application ID first.");
        }

        string state = CreateRandomUrlSafeValue();
        string verifier = CreateRandomUrlSafeValue();
        string challenge = Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        using HttpListener listener = new();
        listener.Prefixes.Add(RedirectUri);
        listener.Start();

        string authorizeUrl = "https://discord.com/oauth2/authorize?" +
            $"client_id={Uri.EscapeDataString(_clientId)}&" +
            "response_type=code&scope=identify&" +
            $"redirect_uri={Uri.EscapeDataString(RedirectUri)}&" +
            $"state={Uri.EscapeDataString(state)}&" +
            $"code_challenge={Uri.EscapeDataString(challenge)}&code_challenge_method=S256";

        Process.Start(new ProcessStartInfo(authorizeUrl) { UseShellExecute = true });

        HttpListenerContext context = await listener.GetContextAsync()
            .WaitAsync(TimeSpan.FromMinutes(3), cancellationToken);

        string responseHtml;
        try
        {
            string? error = context.Request.QueryString["error"];
            string? returnedState = context.Request.QueryString["state"];
            string? code = context.Request.QueryString["code"];

            if (error is not null)
            {
                throw new InvalidOperationException($"Discord authorization failed: {error}.");
            }

            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(state),
                    Encoding.UTF8.GetBytes(returnedState ?? string.Empty)))
            {
                throw new InvalidOperationException("Discord returned an invalid OAuth state.");
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new InvalidOperationException("Discord did not return an authorization code.");
            }

            string accessToken = await ExchangeCodeAsync(code, verifier, cancellationToken);
            DiscordUser user = await GetCurrentUserAsync(accessToken, cancellationToken);

            responseHtml = "<h2>Signed in to KeyPatch</h2><p>You can close this tab.</p>";
            await WriteBrowserResponseAsync(context.Response, responseHtml, cancellationToken);
            return user;
        }
        catch
        {
            responseHtml = "<h2>KeyPatch sign-in failed</h2><p>Return to KeyPatch for details.</p>";
            await WriteBrowserResponseAsync(context.Response, responseHtml, cancellationToken);
            throw;
        }
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    private async Task<string> ExchangeCodeAsync(
        string code,
        string verifier,
        CancellationToken cancellationToken)
    {
        using FormUrlEncodedContent content = new(new Dictionary<string, string>
        {
            ["client_id"] = _clientId,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = verifier
        });

        using HttpResponseMessage response = await _httpClient.PostAsync(
            "https://discord.com/api/v10/oauth2/token",
            content,
            cancellationToken);
        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        response.EnsureSuccessStatusCode();

        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("access_token").GetString() ??
            throw new InvalidOperationException("Discord returned no access token.");
    }

    private async Task<DiscordUser> GetCurrentUserAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(
            HttpMethod.Get,
            "https://discord.com/api/v10/users/@me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using JsonDocument document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken));
        JsonElement root = document.RootElement;

        string id = root.GetProperty("id").GetString()!;
        string username = root.GetProperty("username").GetString()!;
        string displayName = root.TryGetProperty("global_name", out JsonElement globalName) &&
            globalName.ValueKind == JsonValueKind.String
                ? globalName.GetString()!
                : username;
        string? avatarHash = root.TryGetProperty("avatar", out JsonElement avatar) &&
            avatar.ValueKind == JsonValueKind.String
                ? avatar.GetString()
                : null;
        string avatarUrl = avatarHash is null
            ? $"https://cdn.discordapp.com/embed/avatars/{GetDefaultAvatarIndex(id)}.png"
            : $"https://cdn.discordapp.com/avatars/{id}/{avatarHash}.png?size=128";

        return new DiscordUser(id, username, displayName, avatarUrl);
    }

    private static int GetDefaultAvatarIndex(string userId)
    {
        return (int)((ulong.Parse(userId) >> 22) % 6);
    }

    private static async Task WriteBrowserResponseAsync(
        HttpListenerResponse response,
        string html,
        CancellationToken cancellationToken)
    {
        if (response.OutputStream.CanWrite)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(html);
            response.ContentType = "text/html; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes, cancellationToken);
            response.Close();
        }
    }

    private static string CreateRandomUrlSafeValue()
    {
        return Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
