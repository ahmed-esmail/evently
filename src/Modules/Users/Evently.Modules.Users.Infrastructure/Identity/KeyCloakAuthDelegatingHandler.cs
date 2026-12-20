using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Evently.Modules.Users.Infrastructure.Identity;

internal sealed class KeyCloakAuthDelegatingHandler(IOptions<KeyCloakOptions> options) : DelegatingHandler
{
    private static readonly TimeSpan TokenRefreshBuffer = TimeSpan.FromSeconds(30);

    private readonly KeyCloakOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private AuthToken? _cachedToken;
    private DateTimeOffset _cachedTokenExpiresAtUtc = DateTimeOffset.MinValue;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        AuthToken authorizationToken = await GetAuthorizationTokenAsync(cancellationToken);

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authorizationToken.AccessToken);

        HttpResponseMessage httpResponseMessage = await base.SendAsync(request, cancellationToken);

        httpResponseMessage.EnsureSuccessStatusCode();

        return httpResponseMessage;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tokenLock.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task<AuthToken> GetAuthorizationTokenAsync(CancellationToken cancellationToken)
    {
        if (_cachedToken is not null && DateTimeOffset.UtcNow < _cachedTokenExpiresAtUtc)
        {
            return _cachedToken;
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_cachedToken is not null && DateTimeOffset.UtcNow < _cachedTokenExpiresAtUtc)
            {
                return _cachedToken;
            }

            var authRequestParameters = new KeyValuePair<string, string>[]
            {
                new("client_id", _options.ConfidentialClientId),
                new("client_secret", _options.ConfidentialClientSecret),
                new("scope", "openid"),
                new("grant_type", "client_credentials")
            };

            using var authRequestContent = new FormUrlEncodedContent(authRequestParameters);

            using var authRequest = new HttpRequestMessage(HttpMethod.Post, new Uri(_options.TokenUrl));

            authRequest.Content = authRequestContent;

            using HttpResponseMessage authorizationResponse = await base.SendAsync(authRequest, cancellationToken);

            authorizationResponse.EnsureSuccessStatusCode();

            AuthToken? token = await authorizationResponse.Content.ReadFromJsonAsync<AuthToken>(cancellationToken);
            ArgumentNullException.ThrowIfNull(token);

            int lifetimeSeconds = token.ExpiresIn > 0 ? token.ExpiresIn : 60;
            TimeSpan ttl = TimeSpan.FromSeconds(lifetimeSeconds) - TokenRefreshBuffer;
            if (ttl < TimeSpan.FromSeconds(5))
            {
                ttl = TimeSpan.FromSeconds(5);
            }

            _cachedToken = token;
            _cachedTokenExpiresAtUtc = DateTimeOffset.UtcNow.Add(ttl);

            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    internal sealed class AuthToken
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
    }
}
