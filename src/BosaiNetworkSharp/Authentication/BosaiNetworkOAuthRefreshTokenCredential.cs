using BosaiNetworkSharp.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BosaiNetworkSharp.Authentication;

/// <summary>
/// OAuth 2.1 リフレッシュトークン (Strict Token Rotation) による認証資格情報
/// </summary>
public sealed class BosaiNetworkOAuthRefreshTokenCredential : BosaiNetworkCredential
{
	private static readonly TimeSpan AccessTokenExpiryMargin = TimeSpan.FromSeconds(30);

	private HttpClient HttpClient { get; }
	private ILogger Logger { get; }
	private TimeProvider TimeProvider { get; }
	private string ClientId { get; }
	private string AuthBaseUrl { get; }
	private string ResourceUri { get; }
	private Action<string?>? OnRefreshTokenUpdated { get; }

	// Strict Token Rotation のため、トークン更新は必ず直列化する
	private readonly SemaphoreSlim _tokenLock = new(1, 1);
	private string? _refreshToken;
	private string? _accessToken;
	private DateTimeOffset _accessTokenExpiresAt = DateTimeOffset.MinValue;
	private bool _disposed;

	/// <summary>
	/// リフレッシュトークンが更新・破棄されたときに発生するイベント
	/// </summary>
	public event Action<string?>? RefreshTokenUpdated;

	public BosaiNetworkOAuthRefreshTokenCredential(
		HttpClient httpClient,
		string clientId,
		string? refreshToken,
		string? authBaseUrl = null,
		string? resourceUri = null,
		Action<string?>? onRefreshTokenUpdated = null,
		TimeProvider? timeProvider = null,
		ILogger? logger = null)
	{
		HttpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
		ClientId = string.IsNullOrWhiteSpace(clientId) ? throw new ArgumentException("clientId が空です。", nameof(clientId)) : clientId;
		AuthBaseUrl = BosaiNetworkSimpleOAuthAuthenticator.NormalizeBaseUrl(authBaseUrl, BosaiNetworkConstants.DefaultAuthBaseUrl);
		ResourceUri = BosaiNetworkSimpleOAuthAuthenticator.NormalizeBaseUrl(resourceUri, BosaiNetworkConstants.DefaultResourceUri);
		OnRefreshTokenUpdated = onRefreshTokenUpdated;
		TimeProvider = timeProvider ?? TimeProvider.System;
		Logger = logger ?? NullLogger.Instance;
		_refreshToken = string.IsNullOrWhiteSpace(refreshToken) ? null : refreshToken;
	}

	public string? RefreshToken
	{
		get
		{
			_tokenLock.Wait();
			try { return _refreshToken; }
			finally { _tokenLock.Release(); }
		}
	}

	public bool HasRefreshToken
	{
		get
		{
			_tokenLock.Wait();
			try { return !string.IsNullOrWhiteSpace(_refreshToken); }
			finally { _tokenLock.Release(); }
		}
	}

	/// <summary>
	/// 保持しているリフレッシュトークンを置き換える (アクセストークンキャッシュはクリアする)
	/// </summary>
	public void SetRefreshToken(string? refreshToken)
	{
		_tokenLock.Wait();
		try
		{
			_refreshToken = string.IsNullOrWhiteSpace(refreshToken) ? null : refreshToken;
			_accessToken = null;
			_accessTokenExpiresAt = DateTimeOffset.MinValue;
		}
		finally
		{
			_tokenLock.Release();
		}
	}

	/// <summary>
	/// 認可コード交換等で取得したトークンレスポンスを反映する
	/// </summary>
	public void ApplyTokenResponse(OAuthTokenResponse response, bool requireRefreshToken = false)
	{
		_tokenLock.Wait();
		try
		{
			ApplyTokenResponseLocked(response, requireRefreshToken);
		}
		finally
		{
			_tokenLock.Release();
		}
	}

	public override async Task<string> GetAccessTokenAsync(string? failedAccessToken = null, CancellationToken cancellationToken = default)
	{
		await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			var now = TimeProvider.GetUtcNow();
			if (!string.IsNullOrEmpty(_accessToken)
				&& _accessToken != failedAccessToken
				&& now + AccessTokenExpiryMargin < _accessTokenExpiresAt)
			{
				return _accessToken;
			}

			if (string.IsNullOrWhiteSpace(_refreshToken))
				throw new BosaiNetworkAuthenticationException("リフレッシュトークンが設定されていません。", "missing_refresh_token");

			Logger.LogDebug("BosaiNetwork のアクセストークンを更新します");
			var tokenResponse = await RefreshTokenCoreAsync(_refreshToken, cancellationToken).ConfigureAwait(false);
			ApplyTokenResponseLocked(tokenResponse, requireRefreshToken: false);

			return _accessToken ?? throw new BosaiNetworkAuthenticationException("アクセストークンを取得できませんでした。");
		}
		finally
		{
			_tokenLock.Release();
		}
	}

	public override async Task RevokeAsync(CancellationToken cancellationToken = default)
	{
		string? refreshTokenToRevoke;
		await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			refreshTokenToRevoke = _refreshToken;
			_refreshToken = null;
			_accessToken = null;
			_accessTokenExpiresAt = DateTimeOffset.MinValue;
			NotifyRefreshTokenUpdated(null);
		}
		finally
		{
			_tokenLock.Release();
		}

		if (string.IsNullOrWhiteSpace(refreshTokenToRevoke))
			return;

		using var content = new FormUrlEncodedContent(new Dictionary<string, string>
		{
			["token"] = refreshTokenToRevoke,
			["client_id"] = ClientId,
			["token_type_hint"] = "refresh_token",
		});

		using var response = await HttpClient.PostAsync($"{AuthBaseUrl}/oauth2/revoke", content, cancellationToken).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
		{
			var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			Logger.LogWarning("BosaiNetwork のトークン失効 API がエラーを返しました: {StatusCode} {Body}", (int)response.StatusCode, body);
		}
		else
		{
			Logger.LogInformation("BosaiNetwork のリフレッシュトークンを失効させました");
		}
	}

	private void ApplyTokenResponseLocked(OAuthTokenResponse response, bool requireRefreshToken)
	{
		if (string.IsNullOrWhiteSpace(response.AccessToken))
			throw new BosaiNetworkAuthenticationException("トークンレスポンスに access_token が含まれていません。");
		if (requireRefreshToken && string.IsNullOrWhiteSpace(response.RefreshToken))
			throw new BosaiNetworkAuthenticationException("トークンレスポンスに refresh_token が含まれていません。");

		_accessToken = response.AccessToken;
		var expiresIn = response.ExpiresIn > 0 ? response.ExpiresIn : 300;
		_accessTokenExpiresAt = TimeProvider.GetUtcNow().AddSeconds(expiresIn);

		// Strict Token Rotation: 新しいリフレッシュトークンを受け取ったら即座に通知して永続化する
		if (!string.IsNullOrWhiteSpace(response.RefreshToken) && response.RefreshToken != _refreshToken)
		{
			_refreshToken = response.RefreshToken;
			NotifyRefreshTokenUpdated(_refreshToken);
		}
	}

	private void NotifyRefreshTokenUpdated(string? token)
	{
		OnRefreshTokenUpdated?.Invoke(token);
		RefreshTokenUpdated?.Invoke(token);
	}

	private async Task<OAuthTokenResponse> RefreshTokenCoreAsync(string refreshToken, CancellationToken cancellationToken)
	{
		using var content = new FormUrlEncodedContent(new Dictionary<string, string>
		{
			["grant_type"] = "refresh_token",
			["client_id"] = ClientId,
			["refresh_token"] = refreshToken,
			["resource"] = ResourceUri,
		});

		return await PostTokenRequestAsync(HttpClient, AuthBaseUrl, content, cancellationToken).ConfigureAwait(false);
	}

	internal static async Task<OAuthTokenResponse> PostTokenRequestAsync(
		HttpClient httpClient,
		string authBaseUrl,
		FormUrlEncodedContent content,
		CancellationToken cancellationToken)
	{
		using var response = await httpClient.PostAsync($"{authBaseUrl}/oauth2/token", content, cancellationToken).ConfigureAwait(false);
		var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			OAuthErrorResponse? error = null;
			try { error = JsonSerializer.Deserialize(body, BosaiNetworkJsonSerializerContext.Default.OAuthErrorResponse); }
			catch { }

			var errorCode = error?.Error;
			var detail = error?.ErrorDescription ?? errorCode ?? $"HTTP {(int)response.StatusCode}";

			if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized
				&& errorCode is "invalid_grant" or "invalid_client" or "unauthorized_client" or "access_denied" or "invalid_token")
			{
				throw new BosaiNetworkAuthenticationException($"OAuth トークン取得に失敗しました ({detail})", errorCode);
			}

			throw new BosaiNetworkApiException(response.StatusCode, $"OAuth トークンエンドポイントがエラーを返しました ({detail})", errorCode);
		}

		var tokenResponse = JsonSerializer.Deserialize(body, BosaiNetworkJsonSerializerContext.Default.OAuthTokenResponse);
		if (tokenResponse == null)
			throw new BosaiNetworkAuthenticationException("トークンレスポンスの解析に失敗しました。");

		return tokenResponse;
	}

	public override void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_tokenLock.Dispose();
		base.Dispose();
	}
}
