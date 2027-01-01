using System;
using System.Text.Json.Serialization;

namespace BosaiNetworkSharp.ApiResponses.V1;

public class BosaiNetworkErrorResponse
{
	[JsonPropertyName("status")]
	public string? Status { get; set; }

	[JsonPropertyName("error")]
	public string? Error { get; set; }

	[JsonPropertyName("code")]
	public string? Code { get; set; }

	[JsonPropertyName("detail")]
	public string? Detail { get; set; }

	[JsonPropertyName("channels")]
	public string[]? Channels { get; set; }

	[JsonPropertyName("connections")]
	public int? Connections { get; set; }

	[JsonPropertyName("maxConnections")]
	public int? MaxConnections { get; set; }
}

public class BosaiNetworkLocalizedName
{
	[JsonPropertyName("ja")]
	public string? Ja { get; set; }

	[JsonPropertyName("en")]
	public string? En { get; set; }
}

public class WebSocketChannelsResponse
{
	[JsonPropertyName("channels")]
	public BosaiNetworkChannelInfo[]? Channels { get; set; }
}

public class BosaiNetworkChannelInfo
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("name")]
	public BosaiNetworkLocalizedName? Name { get; set; }

	[JsonPropertyName("protocols")]
	public string[]? Protocols { get; set; }

	[JsonPropertyName("available")]
	public bool Available { get; set; }
}

public class WebSocketTicketResponse
{
	[JsonPropertyName("url")]
	public string? Url { get; set; }

	[JsonPropertyName("protocol")]
	public string? Protocol { get; set; }

	[JsonPropertyName("region")]
	public string? Region { get; set; }

	[JsonPropertyName("expiresAt")]
	public DateTimeOffset? ExpiresAt { get; set; }
}

public class ContractResponse
{
	[JsonPropertyName("items")]
	public ContractItem[]? Items { get; set; }

	[JsonPropertyName("channels")]
	public string[]? Channels { get; set; }

	[JsonPropertyName("maxConnections")]
	public int MaxConnections { get; set; }

	[JsonPropertyName("pastDueSince")]
	public string? PastDueSince { get; set; }

	[JsonPropertyName("url")]
	public string? Url { get; set; }
}

public class ContractItem
{
	[JsonPropertyName("id")]
	public string? Id { get; set; }

	[JsonPropertyName("name")]
	public BosaiNetworkLocalizedName? Name { get; set; }

	[JsonPropertyName("quantity")]
	public int Quantity { get; set; }
}
