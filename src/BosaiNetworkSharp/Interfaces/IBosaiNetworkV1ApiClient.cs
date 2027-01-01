using BosaiNetworkSharp.ApiResponses.V1;
using System.Threading;
using System.Threading.Tasks;

namespace BosaiNetworkSharp.Interfaces;

/// <summary>
/// BosaiNetwork REST API v1 クライアントのインターフェース
/// </summary>
public interface IBosaiNetworkV1ApiClient
{
	Task<WebSocketChannelsResponse> GetWebSocketChannelsAsync(CancellationToken cancellationToken = default);

	Task<WebSocketTicketResponse> CreateWebSocketTicketAsync(
		string protocol,
		string[] channels,
		string? region = null,
		CancellationToken cancellationToken = default);

	Task<ContractResponse> GetContractAsync(CancellationToken cancellationToken = default);
}
