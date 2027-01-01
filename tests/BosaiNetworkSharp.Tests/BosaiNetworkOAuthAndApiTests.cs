using BosaiNetworkSharp.Authentication;
using BosaiNetworkSharp.Exceptions;
using System.Net;
using System.Text;
using System.Text.Json;

namespace BosaiNetworkSharp.Tests;

public class BosaiNetworkOAuthAndApiTests
{
	private const string FakeAuthBaseUrl = "https://authbosainetwork.invalid";
	private const string FakeApiBaseUrl = "https://apibosainetwork.invalid";

	private static readonly string[] TestScopes =
	[
		BosaiNetworkConstants.Scopes.OfflineAccess,
		BosaiNetworkConstants.Scopes.WebSocketConnect,
		BosaiNetworkConstants.Scopes.ContractRead,
		BosaiNetworkConstants.Scopes.TelegramsRead,
	];

	[Fact(DisplayName = "PKCEのcode_challengeと認可URLを仕様通りに生成する")]
	public void PKCEのcode_challengeと認可URLを仕様通りに生成する()
	{
		// RFC 7636 Appendix B テストベクター
		var challenge = BosaiNetworkSimpleOAuthAuthenticator.CreateCodeChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk");
		Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", challenge);

		var url = BosaiNetworkSimpleOAuthAuthenticator.BuildAuthorizeUrl(
			FakeAuthBaseUrl,
			"TestClientId",
			"http://127.0.0.1:54321/",
			TestScopes,
			"state-xyz",
			challenge,
			FakeApiBaseUrl);

		var uri = new Uri(url);
		Assert.Equal("/oauth2/authorize", uri.AbsolutePath);
		var query = BosaiNetworkSimpleOAuthAuthenticator.ParseQueryString(uri.Query.TrimStart('?'));
		Assert.Equal("code", query["response_type"]);
		Assert.Equal("TestClientId", query["client_id"]);
		Assert.Equal("http://127.0.0.1:54321/", query["redirect_uri"]);
		Assert.Equal("offline_access websocket:connect contract:read telegrams:read", query["scope"]);
		Assert.Equal("state-xyz", query["state"]);
		Assert.Equal(challenge, query["code_challenge"]);
		Assert.Equal("S256", query["code_challenge_method"]);
		Assert.Equal(FakeApiBaseUrl, query["resource"]);
	}

	[Fact(DisplayName = "OAuthコールバックパラメータのstateとissを検証する")]
	public void OAuthコールバックパラメータのstateとissを検証する()
	{
		var ok = BosaiNetworkSimpleOAuthAuthenticator.ValidateCallbackParameters(
			new Dictionary<string, string>
			{
				["code"] = "auth-code-123",
				["state"] = "expected-state",
				["iss"] = FakeAuthBaseUrl,
			},
			"expected-state",
			FakeAuthBaseUrl);
		Assert.True(ok.IsSuccess);
		Assert.Equal("auth-code-123", ok.Code);

		var badState = BosaiNetworkSimpleOAuthAuthenticator.ValidateCallbackParameters(
			new Dictionary<string, string> { ["code"] = "c", ["state"] = "wrong", ["iss"] = FakeAuthBaseUrl },
			"expected-state",
			FakeAuthBaseUrl);
		Assert.False(badState.IsSuccess);
		Assert.Equal("invalid_state", badState.ErrorCode);

		var badIss = BosaiNetworkSimpleOAuthAuthenticator.ValidateCallbackParameters(
			new Dictionary<string, string> { ["code"] = "c", ["state"] = "expected-state", ["iss"] = "https://other.invalid" },
			"expected-state",
			FakeAuthBaseUrl);
		Assert.False(badIss.IsSuccess);
		Assert.Equal("invalid_issuer", badIss.ErrorCode);

		var denied = BosaiNetworkSimpleOAuthAuthenticator.ValidateCallbackParameters(
			new Dictionary<string, string> { ["error"] = "access_denied", ["error_description"] = "denied" },
			"expected-state",
			FakeAuthBaseUrl);
		Assert.False(denied.IsSuccess);
		Assert.Equal("access_denied", denied.ErrorCode);
	}

	[Fact(DisplayName = "トークンリフレッシュを直列化しローテーションされたリフレッシュトークンを即座に通知する")]
	public async Task トークンリフレッシュを直列化しローテーションされたリフレッシュトークンを即座に通知する()
	{
		var refreshCallCount = 0;
		var receivedRefreshTokens = new List<string>();
		var savedRefreshTokens = new List<string?>();
		var handler = new StubHttpMessageHandler(async (req, ct) =>
		{
			Assert.Equal($"{FakeAuthBaseUrl}/oauth2/token", req.RequestUri?.ToString());
			var body = await req.Content!.ReadAsStringAsync(ct);
			var form = BosaiNetworkSimpleOAuthAuthenticator.ParseQueryString(body);
			Assert.Equal("refresh_token", form["grant_type"]);
			Assert.Equal(FakeApiBaseUrl, form["resource"]);
			receivedRefreshTokens.Add(form["refresh_token"]);

			var n = Interlocked.Increment(ref refreshCallCount);
			await Task.Delay(30, ct);
			return JsonResponse(HttpStatusCode.OK, new
			{
				access_token = $"access-{n}",
				token_type = "Bearer",
				expires_in = 300,
				refresh_token = $"refresh-{n}",
			});
		});

		using var httpClient = new HttpClient(handler);
		var timeProvider = new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
		using var credential = new BosaiNetworkOAuthRefreshTokenCredential(
			httpClient,
			"TestClientId",
			"refresh-0",
			authBaseUrl: FakeAuthBaseUrl,
			resourceUri: FakeApiBaseUrl,
			onRefreshTokenUpdated: token => savedRefreshTokens.Add(token),
			timeProvider: timeProvider);

		// 並行に複数回呼ばれてもリフレッシュ要求は 1 回のみ実行される
		var tokens = await Task.WhenAll(
			credential.GetAccessTokenAsync(),
			credential.GetAccessTokenAsync(),
			credential.GetAccessTokenAsync());

		Assert.Equal(1, refreshCallCount);
		Assert.All(tokens, t => Assert.Equal("access-1", t));
		Assert.Equal(["refresh-0"], receivedRefreshTokens);
		Assert.Equal(["refresh-1"], savedRefreshTokens);

		// 有効期限が近づくと新しいリフレッシュトークンでローテーションする
		timeProvider.Advance(TimeSpan.FromSeconds(280));
		var nextToken = await credential.GetAccessTokenAsync();
		Assert.Equal("access-2", nextToken);
		Assert.Equal(2, refreshCallCount);
		Assert.Equal(["refresh-0", "refresh-1"], receivedRefreshTokens);
		Assert.Equal(["refresh-1", "refresh-2"], savedRefreshTokens);
	}

	[Fact(DisplayName = "APIが401を返したときトークンを更新して1回だけリトライし_invalid_grantでは認証例外を投げる")]
	public async Task APIが401を返したときトークンを更新してリトライする()
	{
		var apiCallCount = 0;
		var tokenCallCount = 0;
		var handler = new StubHttpMessageHandler((req, _) =>
		{
			var url = req.RequestUri!.ToString();
			if (url.EndsWith("/oauth2/token", StringComparison.Ordinal))
			{
				var n = ++tokenCallCount;
				return Task.FromResult(JsonResponse(HttpStatusCode.OK, new
				{
					access_token = $"access-{n}",
					token_type = "Bearer",
					expires_in = 300,
					refresh_token = $"refresh-{n}",
				}));
			}

			if (url.EndsWith("/v1/websocket/channels", StringComparison.Ordinal))
			{
				apiCallCount++;
				if (req.Headers.Authorization?.Parameter == "access-1")
					return Task.FromResult(JsonResponse(HttpStatusCode.Unauthorized, new { status = "error", error = "invalid_token" }));

				Assert.Equal("access-2", req.Headers.Authorization?.Parameter);
				return Task.FromResult(JsonResponse(HttpStatusCode.OK, new
				{
					channels = new[]
					{
						new { id = "telegram.eew.paid.raw", protocols = new[] { "binary" }, available = true },
					},
				}));
			}

			throw new InvalidOperationException($"Unexpected URL: {url}");
		});

		using var httpClient = new HttpClient(handler);
		using var credential = new BosaiNetworkOAuthRefreshTokenCredential(
			httpClient,
			"TestClientId",
			"refresh-0",
			authBaseUrl: FakeAuthBaseUrl,
			resourceUri: FakeApiBaseUrl);

		var api = BosaiNetworkApiClientBuilder.Default
			.UseHttpClient(httpClient)
			.UserAgent("BosaiNetworkSharp.Tests/1.0")
			.SetApiBaseUrl(FakeApiBaseUrl)
			.UseCredential(credential)
			.BuildV1ApiClient();

		var channels = await api.GetWebSocketChannelsAsync();

		Assert.Equal(2, tokenCallCount);
		Assert.Equal(2, apiCallCount);
		Assert.Single(channels.Channels!);

		// invalid_grant 時は BosaiNetworkAuthenticationException
		var invalidHandler = new StubHttpMessageHandler((_, _) =>
			Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, new { error = "invalid_grant", error_description = "expired" })));
		using var invalidHttp = new HttpClient(invalidHandler);
		using var invalidCredential = new BosaiNetworkOAuthRefreshTokenCredential(
			invalidHttp,
			"TestClientId",
			"expired-refresh",
			authBaseUrl: FakeAuthBaseUrl,
			resourceUri: FakeApiBaseUrl);

		var ex = await Assert.ThrowsAsync<BosaiNetworkAuthenticationException>(() => invalidCredential.GetAccessTokenAsync());
		Assert.Equal("invalid_grant", ex.ErrorCode);
	}

	[Fact(DisplayName = "RevokeAsyncでトークン失効APIへPOSTし保持トークンを破棄する")]
	public async Task RevokeAsyncでトークン失効APIへPOSTし保持トークンを破棄する()
	{
		Dictionary<string, string>? revokeForm = null;
		string? updatedToken = "initial";
		var handler = new StubHttpMessageHandler(async (req, ct) =>
		{
			Assert.Equal($"{FakeAuthBaseUrl}/oauth2/revoke", req.RequestUri?.ToString());
			revokeForm = BosaiNetworkSimpleOAuthAuthenticator.ParseQueryString(await req.Content!.ReadAsStringAsync(ct));
			return JsonResponse(HttpStatusCode.OK, new { });
		});

		using var httpClient = new HttpClient(handler);
		using var credential = new BosaiNetworkOAuthRefreshTokenCredential(
			httpClient,
			"TestClientId",
			"refresh-to-revoke",
			authBaseUrl: FakeAuthBaseUrl,
			resourceUri: FakeApiBaseUrl,
			onRefreshTokenUpdated: t => updatedToken = t);

		await credential.RevokeAsync();

		Assert.False(credential.HasRefreshToken);
		Assert.Null(updatedToken);
		Assert.NotNull(revokeForm);
		Assert.Equal("refresh-to-revoke", revokeForm["token"]);
		Assert.Equal("TestClientId", revokeForm["client_id"]);
		Assert.Equal("refresh_token", revokeForm["token_type_hint"]);
	}

	[Fact(DisplayName = "loopbackコールバックでfaviconリクエストを無視して認可コード交換と資格情報生成を完了する")]
	public async Task Loopbackコールバックで認可コード交換と資格情報生成を完了する()
	{
		string? exchangedCode = null;
		string? exchangedVerifier = null;
		string? exchangedRedirectUri = null;
		string? savedRefreshToken = null;

		var tokenHandler = new StubHttpMessageHandler(async (req, ct) =>
		{
			Assert.Equal($"{FakeAuthBaseUrl}/oauth2/token", req.RequestUri?.ToString());
			var form = BosaiNetworkSimpleOAuthAuthenticator.ParseQueryString(await req.Content!.ReadAsStringAsync(ct));
			Assert.Equal("authorization_code", form["grant_type"]);
			Assert.Equal(FakeApiBaseUrl, form["resource"]);
			exchangedCode = form["code"];
			exchangedVerifier = form["code_verifier"];
			exchangedRedirectUri = form["redirect_uri"];
			return JsonResponse(HttpStatusCode.OK, new
			{
				access_token = "access-initial",
				token_type = "Bearer",
				expires_in = 300,
				refresh_token = "refresh-initial",
			});
		});

		using var apiHttpClient = new HttpClient(tokenHandler);
		using var browserHttpClient = new HttpClient();

		string? capturedChallenge = null;
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
		using var credential = await BosaiNetworkSimpleOAuthAuthenticator.AuthorizeAndCreateCredentialAsync(
			apiHttpClient,
			"TestClientId",
			TestScopes,
			authorizeUrl =>
			{
				var authUri = new Uri(authorizeUrl);
				var query = BosaiNetworkSimpleOAuthAuthenticator.ParseQueryString(authUri.Query.TrimStart('?'));
				var redirectUri = query["redirect_uri"];
				var state = query["state"];
				capturedChallenge = query["code_challenge"];

				_ = Task.Run(async () =>
				{
					// ブラウザの favicon.ico 要求を模倣 (404 となり待機が継続すること)
					using var faviconRes = await browserHttpClient.GetAsync($"{redirectUri}favicon.ico", cts.Token);
					Assert.Equal(HttpStatusCode.NotFound, faviconRes.StatusCode);

					var callbackUrl = $"{redirectUri}?code=test-auth-code&state={Uri.EscapeDataString(state)}&iss={Uri.EscapeDataString(FakeAuthBaseUrl)}";
					using var callbackRes = await browserHttpClient.GetAsync(callbackUrl, cts.Token);
					Assert.Equal(HttpStatusCode.OK, callbackRes.StatusCode);
				}, cts.Token);
			},
			authBaseUrl: FakeAuthBaseUrl,
			resourceUri: FakeApiBaseUrl,
			appDisplayName: "BosaiNetworkSharp.Tests",
			onRefreshTokenUpdated: token => savedRefreshToken = token,
			cancellationToken: cts.Token);

		Assert.Equal("access-initial", await credential.GetAccessTokenAsync(cancellationToken: cts.Token));
		Assert.Equal("refresh-initial", savedRefreshToken);
		Assert.Equal("test-auth-code", exchangedCode);
		Assert.StartsWith("http://127.0.0.1:", exchangedRedirectUri);
		Assert.Equal(capturedChallenge, BosaiNetworkSimpleOAuthAuthenticator.CreateCodeChallenge(exchangedVerifier!));
	}

	private static HttpResponseMessage JsonResponse(HttpStatusCode status, object body)
		=> new(status)
		{
			Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
		};

	private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> handler(request, cancellationToken);
	}

	private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
	{
		private DateTimeOffset _now = start;
		public void Advance(TimeSpan delta) => _now += delta;
		public override DateTimeOffset GetUtcNow() => _now;
	}
}
