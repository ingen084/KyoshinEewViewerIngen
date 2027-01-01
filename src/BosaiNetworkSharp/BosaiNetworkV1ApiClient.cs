using BosaiNetworkSharp.ApiParameters.V1;
using BosaiNetworkSharp.ApiResponses.V1;
using BosaiNetworkSharp.Authentication;
using BosaiNetworkSharp.Exceptions;
using BosaiNetworkSharp.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace BosaiNetworkSharp;

/// <summary>
/// BosaiNetwork REST API v1 クライアント
/// </summary>
public sealed class BosaiNetworkV1ApiClient : IBosaiNetworkV1ApiClient
{
	private HttpClient HttpClient { get; }
	private BosaiNetworkCredential Credential { get; }
	private string ApiBaseUrl { get; }
	private ILogger Logger { get; }

	public BosaiNetworkV1ApiClient(
		HttpClient httpClient,
		BosaiNetworkCredential credential,
		string? apiBaseUrl = null,
		ILogger? logger = null)
	{
		HttpClient = httpClient;
		Credential = credential;
		ApiBaseUrl = BosaiNetworkSimpleOAuthAuthenticator.NormalizeBaseUrl(apiBaseUrl, BosaiNetworkConstants.DefaultApiBaseUrl);
		Logger = logger ?? NullLogger.Instance;
	}

	public Task<WebSocketChannelsResponse> GetWebSocketChannelsAsync(CancellationToken cancellationToken = default)
		=> SendAuthorizedJsonAsync(
			HttpMethod.Get,
			"/v1/websocket/channels",
			requestPayload: null,
			BosaiNetworkJsonSerializerContext.Default.WebSocketChannelsResponse,
			cancellationToken);

	public Task<WebSocketTicketResponse> CreateWebSocketTicketAsync(
		string protocol,
		string[] channels,
		string? region = null,
		CancellationToken cancellationToken = default)
	{
		var requestBody = new WebSocketTicketRequest
		{
			Protocol = protocol,
			Channels = channels,
			Region = string.IsNullOrWhiteSpace(region) ? null : region.Trim(),
		};
		var payload = JsonSerializer.Serialize(requestBody, BosaiNetworkJsonSerializerContext.Default.WebSocketTicketRequest);
		return SendAuthorizedJsonAsync(
			HttpMethod.Post,
			"/v1/websocket/tickets",
			payload,
			BosaiNetworkJsonSerializerContext.Default.WebSocketTicketResponse,
			cancellationToken);
	}

	public Task<ContractResponse> GetContractAsync(CancellationToken cancellationToken = default)
		=> SendAuthorizedJsonAsync(
			HttpMethod.Get,
			"/v1/contract",
			requestPayload: null,
			BosaiNetworkJsonSerializerContext.Default.ContractResponse,
			cancellationToken);

	private async Task<TResponse> SendAuthorizedJsonAsync<TResponse>(
		HttpMethod method,
		string path,
		string? requestPayload,
		JsonTypeInfo<TResponse> responseTypeInfo,
		CancellationToken cancellationToken)
	{
		var url = $"{ApiBaseUrl}{path}";

		string? failedToken = null;
		for (var attempt = 0; attempt < 2; attempt++)
		{
			using var request = new HttpRequestMessage(method, url);
			var usedToken = await Credential.ApplyAuthenticationHeaderAsync(request, failedToken, cancellationToken).ConfigureAwait(false);
			if (requestPayload != null)
				request.Content = new StringContent(requestPayload, Encoding.UTF8, "application/json");

			using var response = await HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
			var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

			if (response.IsSuccessStatusCode)
			{
				var parsed = JsonSerializer.Deserialize(body, responseTypeInfo);
				if (parsed == null)
					throw new BosaiNetworkApiException(response.StatusCode, "API レスポンスの解析に失敗しました。");
				return parsed;
			}

			BosaiNetworkErrorResponse? errorResponse = null;
			try { errorResponse = JsonSerializer.Deserialize(body, BosaiNetworkJsonSerializerContext.Default.BosaiNetworkErrorResponse); }
			catch { }
			var errorCode = errorResponse?.Error ?? errorResponse?.Code;

			// 初回で 401 が返った場合はトークンを更新して 1 回だけリトライする
			if (attempt == 0 && response.StatusCode == HttpStatusCode.Unauthorized && errorCode is null or "invalid_token")
			{
				Logger.LogDebug("API リクエストが 401 を返したため、アクセストークンを更新して再試行します: {Path}", path);
				failedToken = usedToken;
				continue;
			}

			var detail = errorResponse?.Detail ?? errorCode ?? $"HTTP {(int)response.StatusCode}";
			throw new BosaiNetworkApiException(
				response.StatusCode,
				$"BosaiNetwork API リクエストに失敗しました: {method} {path} ({(int)response.StatusCode} {detail})",
				errorCode,
				errorResponse);
		}

		throw new BosaiNetworkAuthenticationException("認証トークンの更新に失敗しました。");
	}
}
