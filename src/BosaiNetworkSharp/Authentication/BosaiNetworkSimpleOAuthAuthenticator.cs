using BosaiNetworkSharp.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BosaiNetworkSharp.Authentication;

/// <summary>
/// BosaiNetwork OAuth 2.1 (Authorization Code + PKCE / RFC 8252 loopback) 簡易認可ヘルパー
/// </summary>
public static class BosaiNetworkSimpleOAuthAuthenticator
{
	private const int MaxCallbackRequestBytes = 16 * 1024;

	/// <summary>
	/// ブラウザで OAuth 2.1 認可を行い、取得したトークンレスポンスを返す
	/// </summary>
	public static async Task<OAuthTokenResponse> AuthorizeAsync(
		HttpClient httpClient,
		string clientId,
		string[] scopes,
		Action<string> openBrowser,
		string? authBaseUrl = null,
		string? resourceUri = null,
		string? appDisplayName = null,
		ILogger? logger = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(httpClient);
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(openBrowser);
		if (string.IsNullOrWhiteSpace(clientId))
			throw new ArgumentException("clientId が空です。", nameof(clientId));

		var effectiveLogger = logger ?? NullLogger.Instance;
		var normalizedAuthBaseUrl = NormalizeBaseUrl(authBaseUrl, BosaiNetworkConstants.DefaultAuthBaseUrl);
		var normalizedResourceUri = NormalizeBaseUrl(resourceUri, BosaiNetworkConstants.DefaultResourceUri);
		var displayName = string.IsNullOrWhiteSpace(appDisplayName) ? "アプリケーション" : appDisplayName;

		var codeVerifier = CreateRandomBase64Url(32);
		var codeChallenge = CreateCodeChallenge(codeVerifier);
		var state = CreateRandomBase64Url(32);

		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var redirectUri = $"http://127.0.0.1:{port}/";

		var authorizeUrl = BuildAuthorizeUrl(normalizedAuthBaseUrl, clientId, redirectUri, scopes, state, codeChallenge, normalizedResourceUri);
		effectiveLogger.LogInformation("BosaiNetwork の OAuth 認可を開始します (ポート: {Port})", port);
		openBrowser(authorizeUrl);

		var code = await WaitForCallbackCodeAsync(listener, state, normalizedAuthBaseUrl, displayName, cancellationToken).ConfigureAwait(false);

		using var content = new FormUrlEncodedContent(new Dictionary<string, string>
		{
			["grant_type"] = "authorization_code",
			["client_id"] = clientId,
			["code"] = code,
			["code_verifier"] = codeVerifier,
			["redirect_uri"] = redirectUri,
			["resource"] = normalizedResourceUri,
		});

		var tokenResponse = await BosaiNetworkOAuthRefreshTokenCredential
			.PostTokenRequestAsync(httpClient, normalizedAuthBaseUrl, content, cancellationToken)
			.ConfigureAwait(false);

		effectiveLogger.LogInformation("BosaiNetwork の OAuth 認可が完了しました");
		return tokenResponse;
	}

	/// <summary>
	/// ブラウザで OAuth 2.1 認可を行い、初期化済みの <see cref="BosaiNetworkOAuthRefreshTokenCredential"/> を返す
	/// </summary>
	public static async Task<BosaiNetworkOAuthRefreshTokenCredential> AuthorizeAndCreateCredentialAsync(
		HttpClient httpClient,
		string clientId,
		string[] scopes,
		Action<string> openBrowser,
		string? authBaseUrl = null,
		string? resourceUri = null,
		string? appDisplayName = null,
		Action<string?>? onRefreshTokenUpdated = null,
		TimeProvider? timeProvider = null,
		ILogger? logger = null,
		CancellationToken cancellationToken = default)
	{
		var response = await AuthorizeAsync(
			httpClient,
			clientId,
			scopes,
			openBrowser,
			authBaseUrl,
			resourceUri,
			appDisplayName,
			logger,
			cancellationToken).ConfigureAwait(false);

		var credential = new BosaiNetworkOAuthRefreshTokenCredential(
			httpClient,
			clientId,
			refreshToken: null,
			authBaseUrl: authBaseUrl,
			resourceUri: resourceUri,
			onRefreshTokenUpdated: onRefreshTokenUpdated,
			timeProvider: timeProvider,
			logger: logger);

		try
		{
			credential.ApplyTokenResponse(response, requireRefreshToken: true);
			return credential;
		}
		catch
		{
			credential.Dispose();
			throw;
		}
	}

	private static async Task<string> WaitForCallbackCodeAsync(
		TcpListener listener,
		string expectedState,
		string expectedIssuer,
		string appDisplayName,
		CancellationToken cancellationToken)
	{
		using var cancelRegistration = cancellationToken.Register(() =>
		{
			try { listener.Stop(); }
			catch { }
		});

		while (!cancellationToken.IsCancellationRequested)
		{
			TcpClient client;
			try
			{
				client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (SocketException) when (cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(cancellationToken);
			}
			catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(cancellationToken);
			}

			using (client)
			await using (var stream = client.GetStream())
			{
				var requestLine = await ReadHttpRequestLineAsync(stream, cancellationToken).ConfigureAwait(false);
				if (string.IsNullOrWhiteSpace(requestLine))
					continue;

				var parts = requestLine.Split(' ');
				if (parts.Length < 2)
				{
					await WriteHttpResponseAsync(stream, 400, "Bad Request", BuildHtmlPage(appDisplayName, "認証エラー", "不正なリクエストを受信しました。"), cancellationToken).ConfigureAwait(false);
					continue;
				}

				var target = parts[1];
				var queryIndex = target.IndexOf('?');
				var path = queryIndex >= 0 ? target[..queryIndex] : target;
				var queryString = queryIndex >= 0 ? target[(queryIndex + 1)..] : "";

				// favicon.ico 等の付随リクエストは無視してコールバックを待ち続ける
				if (path != "/")
				{
					await WriteHttpResponseAsync(stream, 404, "Not Found", "Not Found", cancellationToken, contentType: "text/plain; charset=utf-8").ConfigureAwait(false);
					continue;
				}

				var query = ParseQueryString(queryString);
				var validation = ValidateCallbackParameters(query, expectedState, expectedIssuer);
				if (!validation.IsSuccess)
				{
					await WriteHttpResponseAsync(stream, 400, "Bad Request", BuildHtmlPage(appDisplayName, "認証に失敗しました", validation.ErrorMessage!), cancellationToken).ConfigureAwait(false);
					throw new BosaiNetworkAuthenticationException(validation.ErrorMessage!, validation.ErrorCode);
				}

				await WriteHttpResponseAsync(
					stream,
					200,
					"OK",
					BuildHtmlPage(appDisplayName, "BosaiNetwork の認証が完了しました", $"このページを閉じて {appDisplayName} に戻ってください。"),
					cancellationToken).ConfigureAwait(false);
				return validation.Code!;
			}
		}

		throw new OperationCanceledException(cancellationToken);
	}

	private static async Task<string?> ReadHttpRequestLineAsync(NetworkStream stream, CancellationToken cancellationToken)
	{
		var buffer = new byte[4096];
		using var ms = new MemoryStream();
		while (ms.Length < MaxCallbackRequestBytes)
		{
			var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, MaxCallbackRequestBytes - (int)ms.Length)), cancellationToken).ConfigureAwait(false);
			if (read <= 0)
				break;
			ms.Write(buffer, 0, read);

			var data = ms.GetBuffer().AsSpan(0, (int)ms.Length);
			if (data.IndexOf("\r\n\r\n"u8) >= 0 || data.IndexOf("\n\n"u8) >= 0)
				break;
		}

		if (ms.Length == 0)
			return null;

		var text = Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length);
		var lineEnd = text.IndexOfAny(['\r', '\n']);
		return lineEnd >= 0 ? text[..lineEnd] : text;
	}

	private static async Task WriteHttpResponseAsync(
		NetworkStream stream,
		int statusCode,
		string reasonPhrase,
		string body,
		CancellationToken cancellationToken,
		string contentType = "text/html; charset=utf-8")
	{
		var bodyBytes = Encoding.UTF8.GetBytes(body);
		var header = $"HTTP/1.1 {statusCode} {reasonPhrase}\r\n"
			+ $"Content-Type: {contentType}\r\n"
			+ $"Content-Length: {bodyBytes.Length}\r\n"
			+ "Connection: close\r\n"
			+ "Cache-Control: no-store\r\n\r\n";
		var headerBytes = Encoding.ASCII.GetBytes(header);
		await stream.WriteAsync(headerBytes, cancellationToken).ConfigureAwait(false);
		await stream.WriteAsync(bodyBytes, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	private static string BuildHtmlPage(string appDisplayName, string title, string message)
		=> $$"""
		<!DOCTYPE html>
		<html lang="ja">
		<head>
			<meta charset="utf-8">
			<meta name="viewport" content="width=device-width, initial-scale=1">
			<title>{{WebUtility.HtmlEncode(title)}} - {{WebUtility.HtmlEncode(appDisplayName)}}</title>
			<style>
				body { font-family: sans-serif; max-width: 560px; margin: 48px auto; padding: 0 20px; color: #121417; line-height: 1.6; }
				h1 { font-size: 1.4rem; color: #1745E8; }
			</style>
		</head>
		<body>
			<h1>{{WebUtility.HtmlEncode(title)}}</h1>
			<p>{{WebUtility.HtmlEncode(message)}}</p>
		</body>
		</html>
		""";

	public static string BuildAuthorizeUrl(
		string authBaseUrl,
		string clientId,
		string redirectUri,
		string[] scopes,
		string state,
		string codeChallenge,
		string resourceUri)
	{
		var query = new StringBuilder();
		AppendParam(query, "response_type", "code");
		AppendParam(query, "client_id", clientId);
		AppendParam(query, "redirect_uri", redirectUri);
		AppendParam(query, "scope", string.Join(" ", scopes));
		AppendParam(query, "state", state);
		AppendParam(query, "code_challenge", codeChallenge);
		AppendParam(query, "code_challenge_method", "S256");
		AppendParam(query, "resource", resourceUri);
		return $"{NormalizeBaseUrl(authBaseUrl, BosaiNetworkConstants.DefaultAuthBaseUrl)}/oauth2/authorize?{query}";

		static void AppendParam(StringBuilder sb, string key, string value)
		{
			if (sb.Length > 0)
				sb.Append('&');
			sb.Append(Uri.EscapeDataString(key));
			sb.Append('=');
			sb.Append(Uri.EscapeDataString(value));
		}
	}

	internal static (bool IsSuccess, string? Code, string? ErrorCode, string? ErrorMessage) ValidateCallbackParameters(
		Dictionary<string, string> query,
		string expectedState,
		string expectedIssuer)
	{
		if (query.TryGetValue("error", out var error) && !string.IsNullOrWhiteSpace(error))
		{
			var desc = query.TryGetValue("error_description", out var d) && !string.IsNullOrWhiteSpace(d) ? d : error;
			return (false, null, error, $"認証が拒否または中断されました ({desc})。");
		}

		if (!query.TryGetValue("state", out var state) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState)))
			return (false, null, "invalid_state", "state パラメータの検証に失敗しました。");

		// RFC 9700 §4.4: 認可レスポンスの iss を検証する
		var normalizedExpectedIssuer = NormalizeBaseUrl(expectedIssuer, BosaiNetworkConstants.DefaultAuthBaseUrl);
		if (!query.TryGetValue("iss", out var issuer) || !string.Equals(issuer.TrimEnd('/'), normalizedExpectedIssuer, StringComparison.Ordinal))
			return (false, null, "invalid_issuer", "iss パラメータの検証に失敗しました。");

		if (!query.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code))
			return (false, null, "missing_code", "認可コードが返されませんでした。");

		return (true, code, null, null);
	}

	internal static Dictionary<string, string> ParseQueryString(string queryString)
	{
		var result = new Dictionary<string, string>(StringComparer.Ordinal);
		if (string.IsNullOrEmpty(queryString))
			return result;

		foreach (var part in queryString.Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			var eqIndex = part.IndexOf('=');
			if (eqIndex < 0)
			{
				result[DecodeFormComponent(part)] = "";
				continue;
			}
			var key = DecodeFormComponent(part[..eqIndex]);
			var value = DecodeFormComponent(part[(eqIndex + 1)..]);
			result[key] = value;
		}
		return result;

		static string DecodeFormComponent(string value)
			=> Uri.UnescapeDataString(value.Replace('+', ' '));
	}

	public static string CreateRandomBase64Url(int byteLength)
		=> Base64UrlEncode(RandomNumberGenerator.GetBytes(byteLength));

	public static string CreateCodeChallenge(string codeVerifier)
		=> Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

	internal static string Base64UrlEncode(byte[] bytes)
		=> Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

	internal static string NormalizeBaseUrl(string? url, string fallback)
		=> (string.IsNullOrWhiteSpace(url) ? fallback : url.Trim()).TrimEnd('/');
}
