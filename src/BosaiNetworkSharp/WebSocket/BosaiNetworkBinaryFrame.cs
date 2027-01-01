using System;

namespace BosaiNetworkSharp.WebSocket;

/// <summary>
/// BosaiNetwork バイナリプロトコルの電文フォーマット
/// </summary>
public enum BosaiNetworkDataFormat : byte
{
	BosaiNetworkJson = 0x01,
	Xml = 0x02,
	Bufr = 0x03,
	AlphaNumeric = 0x04,
}

/// <summary>
/// BosaiNetwork バイナリプロトコルの圧縮形式
/// </summary>
public enum BosaiNetworkCompression : byte
{
	None = 0x00,
	Gzip = 0x01,
	Zip = 0x02,
}

public abstract record BosaiNetworkBinaryFrame;

public sealed record BosaiNetworkPingFrame : BosaiNetworkBinaryFrame;

public sealed record BosaiNetworkPongFrame : BosaiNetworkBinaryFrame;

public sealed record BosaiNetworkConnectedFrame(Guid ConnectionId, string[] Channels) : BosaiNetworkBinaryFrame;

public sealed record BosaiNetworkDataFrame(
	BosaiNetworkDataFormat Format,
	BosaiNetworkCompression Compression,
	bool IsResent,
	bool IsTrainingOrTest,
	string Id,
	string Channel,
	string DataTypeCode,
	byte[] Body) : BosaiNetworkBinaryFrame;

public sealed record BosaiNetworkMigrateFrame(uint ExpiresInMs, string Url) : BosaiNetworkBinaryFrame;

public sealed record BosaiNetworkUnknownFrame(byte MessageType) : BosaiNetworkBinaryFrame;
