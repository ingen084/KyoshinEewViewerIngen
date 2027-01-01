using System.Text.Json.Serialization;

namespace BosaiNetworkSharp.Authentication;

public class OAuthTokenResponse
{
	[JsonPropertyName("access_token")]
	public string? AccessToken { get; set; }

	[JsonPropertyName("token_type")]
	public string? TokenType { get; set; }

	[JsonPropertyName("expires_in")]
	public int ExpiresIn { get; set; }

	[JsonPropertyName("refresh_token")]
	public string? RefreshToken { get; set; }

	[JsonPropertyName("scope")]
	public string? Scope { get; set; }

	[JsonPropertyName("id_token")]
	public string? IdToken { get; set; }
}

public class OAuthErrorResponse
{
	[JsonPropertyName("error")]
	public string? Error { get; set; }

	[JsonPropertyName("error_description")]
	public string? ErrorDescription { get; set; }
}
