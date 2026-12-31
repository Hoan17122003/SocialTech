using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace SocialBackEnd.Infrastructure.Notifications;

public sealed class OAuth2AccessTokenProvider : IEmailAccessTokenProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Refreshed early, so a token cannot expire between here and the mail server.
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(1);

    private readonly IHttpClientFactory _httpClients;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTime _validUntilUtc;
    private readonly SmtpOptions _smtpOptions;
    private readonly ILogger<OAuth2AccessTokenProvider> _logger;

    public OAuth2AccessTokenProvider(
        IHttpClientFactory httpClients,
        IOptions<SmtpOptions> smtpOptions,
        ILogger<OAuth2AccessTokenProvider> logger)
    {
        _httpClients = httpClients ?? throw new ArgumentNullException(nameof(httpClients));
        _smtpOptions = smtpOptions?.Value ?? throw new ArgumentNullException(nameof(smtpOptions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Returns the current token and asks for a new one only when it is about to expire.</summary>
    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        // One request even when several connections open at once.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_token is null || DateTime.UtcNow >= _validUntilUtc)
            {
                var response = await RequestTokenAsync(cancellationToken);
                _token = response.AccessToken;
                // Without a lifetime in the answer the token counts as expired, so it is used only once.
                _validUntilUtc = DateTime.UtcNow.AddSeconds(response.ExpiresIn) - ExpiryMargin;
            }

            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OAuth2TokenResponse> RequestTokenAsync(CancellationToken cancellationToken)
    {
        var oauthOptions = _smtpOptions.OAuth2;

        var formValues = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "refresh_token"),
            new("client_id", oauthOptions.ClientId),
            new("client_secret", oauthOptions.ClientSecret),
            new("refresh_token", oauthOptions.RefreshToken)
        };

        if (!string.IsNullOrWhiteSpace(oauthOptions.Scope))
        {
            formValues.Add(new KeyValuePair<string, string>("scope", oauthOptions.Scope));
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, oauthOptions.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(formValues)
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var httpClient = _httpClients.CreateClient();
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Failed to acquire OAuth2 access token. Status: {StatusCode}. Body: {Body}", response.StatusCode, payload);
            throw new InvalidOperationException("Failed to acquire OAuth2 access token for SMTP authentication.");
        }

        var tokenResponse = JsonSerializer.Deserialize<OAuth2TokenResponse>(payload, JsonOptions)
            ?? throw new InvalidOperationException("OAuth2 token response could not be parsed.");

        if (string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
        {
            throw new InvalidOperationException("OAuth2 token response did not contain an access token.");
        }

        return tokenResponse;
    }

    private sealed record OAuth2TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
