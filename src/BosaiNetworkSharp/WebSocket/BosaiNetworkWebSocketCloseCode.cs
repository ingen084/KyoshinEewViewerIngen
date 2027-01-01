namespace BosaiNetworkSharp.WebSocket;

/// <summary>
/// BosaiNetwork WebSocket の仕様で定義されたクローズコード定数
/// </summary>
public static class BosaiNetworkWebSocketCloseCode
{
	/// <summary>正常終了</summary>
	public const int NormalClosure = 1000;
	/// <summary>不正なメッセージを送信した (クライアント修正まで再接続しない)</summary>
	public const int InvalidMessage = 1008;
	/// <summary>計画メンテナンス・サーバー再起動</summary>
	public const int ServerClosed = 1012;
	/// <summary>ダッシュボード・API からの切断要求、またはアカウント停止</summary>
	public const int DisconnectRequested = 4001;
	/// <summary>API キーまたは OAuth 認可が失効した</summary>
	public const int CredentialRevoked = 4002;
	/// <summary>契約変更によりチャンネル権限または同時接続上限が変化した</summary>
	public const int SubscriptionChanged = 4003;
	/// <summary>pong 応答タイムアウト</summary>
	public const int PongTimeout = 4100;
	/// <summary>送信キューオーバーフロー</summary>
	public const int SendQueueOverflow = 4101;
}
