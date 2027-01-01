using BosaiNetworkSharp.Authentication;
using BosaiNetworkSharp.Interfaces;
using Microsoft.Extensions.Logging;
using System;
using System.Net.Http;

namespace BosaiNetworkSharp;

/// <summary>
/// <see cref="BosaiNetworkV1ApiClient"/> を構築するビルダー
/// </summary>
public sealed class BosaiNetworkApiClientBuilder
{
	public static BosaiNetworkApiClientBuilder Default => new();

	private HttpClient? _httpClient;
	private string? _userAgent;
	private string? _apiBaseUrl;
	private BosaiNetworkCredential? _credential;
	private ILogger? _logger;

	public BosaiNetworkApiClientBuilder UseHttpClient(HttpClient httpClient)
	{
		_httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
		return this;
	}

	public BosaiNetworkApiClientBuilder UserAgent(string userAgent)
	{
		_userAgent = userAgent;
		return this;
	}

	public BosaiNetworkApiClientBuilder SetApiBaseUrl(string? apiBaseUrl)
	{
		_apiBaseUrl = apiBaseUrl;
		return this;
	}

	public BosaiNetworkApiClientBuilder UseCredential(BosaiNetworkCredential credential)
	{
		_credential = credential ?? throw new ArgumentNullException(nameof(credential));
		return this;
	}

	public BosaiNetworkApiClientBuilder UseLogger(ILogger? logger)
	{
		_logger = logger;
		return this;
	}

	public IBosaiNetworkV1ApiClient BuildV1ApiClient()
	{
		var credential = _credential ?? throw new InvalidOperationException("UseCredential で認証情報を設定してください。");
		var httpClient = _httpClient ?? new HttpClient();
		if (!string.IsNullOrWhiteSpace(_userAgent) && httpClient.DefaultRequestHeaders.UserAgent.Count == 0)
			httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", _userAgent);

		return new BosaiNetworkV1ApiClient(httpClient, credential, _apiBaseUrl, _logger);
	}
}
