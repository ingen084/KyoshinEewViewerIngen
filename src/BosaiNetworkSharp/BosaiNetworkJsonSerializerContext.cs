using BosaiNetworkSharp.ApiParameters.V1;
using BosaiNetworkSharp.ApiResponses.V1;
using BosaiNetworkSharp.Authentication;
using BosaiNetworkSharp.JsonModels.Eew;
using System.Text.Json.Serialization;

namespace BosaiNetworkSharp;

/// <summary>
/// AOT・トリミング対応の JSON シリアライザーコンテキスト
/// </summary>
[JsonSerializable(typeof(OAuthTokenResponse))]
[JsonSerializable(typeof(OAuthErrorResponse))]
[JsonSerializable(typeof(BosaiNetworkErrorResponse))]
[JsonSerializable(typeof(WebSocketChannelsResponse))]
[JsonSerializable(typeof(WebSocketTicketRequest))]
[JsonSerializable(typeof(WebSocketTicketResponse))]
[JsonSerializable(typeof(ContractResponse))]
[JsonSerializable(typeof(BosaiNetworkEewMessage))]
public partial class BosaiNetworkJsonSerializerContext : JsonSerializerContext;
