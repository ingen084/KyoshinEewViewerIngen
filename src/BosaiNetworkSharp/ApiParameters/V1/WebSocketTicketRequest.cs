using System.Text.Json.Serialization;

namespace BosaiNetworkSharp.ApiParameters.V1;

public class WebSocketTicketRequest
{
	[JsonPropertyName("protocol")]
	public required string Protocol { get; init; }

	[JsonPropertyName("channels")]
	public required string[] Channels { get; init; }

	[JsonPropertyName("region")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Region { get; init; }
}
