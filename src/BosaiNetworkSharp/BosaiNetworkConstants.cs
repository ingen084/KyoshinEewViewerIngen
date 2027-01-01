namespace BosaiNetworkSharp;

/// <summary>
/// BosaiNetwork API・OAuth・チャンネルの既定値および定数
/// </summary>
public static class BosaiNetworkConstants
{
	public const string DefaultAuthBaseUrl = "https://auth.api.bosai.network";
	public const string DefaultApiBaseUrl = "https://api.bosai.network";
	public const string DefaultResourceUri = "https://api.bosai.network";

	/// <summary>
	/// OAuth スコープ定数
	/// </summary>
	public static class Scopes
	{
		public const string OpenId = "openid";
		public const string OfflineAccess = "offline_access";
		public const string TelegramsRead = "telegrams:read";
		public const string WebSocketConnect = "websocket:connect";
		public const string WebSocketList = "websocket:list";
		public const string WebSocketDelete = "websocket:delete";
		public const string ContractRead = "contract:read";
	}

	/// <summary>
	/// WebSocket チャンネル名定数
	/// </summary>
	public static class Channels
	{
		public const string TelegramEewFreeJson = "telegram.eew.free.json";
		public const string TelegramEewPaidJson = "telegram.eew.paid.json";
		public const string TelegramEewPaidRaw = "telegram.eew.paid.raw";
	}

	/// <summary>
	/// WebSocket プロトコル種別定数
	/// </summary>
	public static class Protocols
	{
		public const string Json = "json";
		public const string Binary = "binary";
	}
}
