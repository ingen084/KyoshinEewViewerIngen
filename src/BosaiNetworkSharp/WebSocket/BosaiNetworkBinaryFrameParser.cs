using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BosaiNetworkSharp.WebSocket;

/// <summary>
/// BosaiNetwork バイナリ WebSocket プロトコルのフレームパーサーおよび展開ユーティリティ
/// </summary>
public static class BosaiNetworkBinaryFrameParser
{
	public const byte MessageTypePing = 0x01;
	public const byte MessageTypePong = 0x02;
	public const byte MessageTypeConnectedV1 = 0x03;
	public const byte MessageTypeDataV1 = 0x04;
	public const byte MessageTypeMigrateV1 = 0x05;

	public static readonly byte[] PingPayload = [MessageTypePing];
	public static readonly byte[] PongPayload = [MessageTypePong];

	/// <summary>
	/// 展開後ボディの最大許容サイズ (16 MB)
	/// </summary>
	private const int MaxDecompressedBytes = 16 * 1024 * 1024;

	/// <summary>
	/// バイナリフレームを解析する
	/// </summary>
	public static BosaiNetworkBinaryFrame Parse(ReadOnlySpan<byte> frame)
	{
		if (frame.IsEmpty)
			throw new FormatException("空のバイナリフレームを受信しました。");

		var messageType = frame[0];
		return messageType switch
		{
			// 仕様: ping / pong は先頭 1 バイトのみで判別し、厳密な長さ比較はしない
			MessageTypePing => new BosaiNetworkPingFrame(),
			MessageTypePong => new BosaiNetworkPongFrame(),
			MessageTypeConnectedV1 => ParseConnectedV1(frame),
			MessageTypeDataV1 => ParseDataV1(frame),
			MessageTypeMigrateV1 => ParseMigrateV1(frame),
			_ => new BosaiNetworkUnknownFrame(messageType),
		};
	}

	private static BosaiNetworkConnectedFrame ParseConnectedV1(ReadOnlySpan<byte> frame)
	{
		// 1B type + 16B UUID + 1B channelCount = 18B
		if (frame.Length < 18)
			throw new FormatException($"connected.v1 フレームの長さが不足しています ({frame.Length} bytes)。");

		var connectionId = new Guid(frame.Slice(1, 16), bigEndian: true);
		var channelCount = frame[17];
		var channels = new string[channelCount];
		var offset = 18;
		for (var i = 0; i < channelCount; i++)
		{
			if (offset >= frame.Length)
				throw new FormatException("connected.v1 のチャンネル長を読み取れませんでした。");
			var len = frame[offset++];
			if (offset + len > frame.Length)
				throw new FormatException("connected.v1 のチャンネル名が途中で切れています。");
			channels[i] = Encoding.ASCII.GetString(frame.Slice(offset, len));
			offset += len;
		}
		return new BosaiNetworkConnectedFrame(connectionId, channels);
	}

	private static BosaiNetworkDataFrame ParseDataV1(ReadOnlySpan<byte> frame)
	{
		// 1B type + 2B headerLength = 3B
		if (frame.Length < 3)
			throw new FormatException($"data.v1 フレームの長さが不足しています ({frame.Length} bytes)。");

		var headerLength = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(1, 2));
		// 仕様: 後方互換のためボディ開始位置は必ず 3 + H で計算する
		var bodyOffset = 3 + headerLength;
		if (bodyOffset > frame.Length)
			throw new FormatException($"data.v1 のヘッダ長がフレーム長を超えています (header={headerLength}, frame={frame.Length})。");

		// 最低ヘッダ: format(1) + compression(1) + flags(1) + id(32) + channelLen(1) + dataTypeLen(1) = 37B
		if (headerLength < 37)
			throw new FormatException($"data.v1 のヘッダ長が不足しています ({headerLength} bytes)。");

		var format = (BosaiNetworkDataFormat)frame[3];
		var compression = (BosaiNetworkCompression)frame[4];
		var flags = frame[5];
		var isResent = (flags & 0x01) != 0;
		var isTrainingOrTest = (flags & 0x02) != 0;
		var id = Convert.ToHexStringLower(frame.Slice(6, 32));

		var channelLen = frame[38];
		var dataTypeLenOffset = 39 + channelLen;
		if (dataTypeLenOffset >= bodyOffset)
			throw new FormatException("data.v1 のチャンネル名がヘッダ長を超えています。");

		var channel = Encoding.ASCII.GetString(frame.Slice(39, channelLen));
		var dataTypeLen = frame[dataTypeLenOffset];
		var dataTypeEnd = dataTypeLenOffset + 1 + dataTypeLen;
		if (dataTypeEnd > bodyOffset)
			throw new FormatException("data.v1 の dataTypeCode がヘッダ長を超えています。");

		var dataTypeCode = dataTypeLen > 0
			? Encoding.ASCII.GetString(frame.Slice(dataTypeLenOffset + 1, dataTypeLen))
			: "";

		var body = frame.Slice(bodyOffset).ToArray();
		return new BosaiNetworkDataFrame(
			format,
			compression,
			isResent,
			isTrainingOrTest,
			id,
			channel,
			dataTypeCode,
			body);
	}

	private static BosaiNetworkMigrateFrame ParseMigrateV1(ReadOnlySpan<byte> frame)
	{
		// 1B type + 4B expiresInMs + 2B urlLength = 7B
		if (frame.Length < 7)
			throw new FormatException($"migrate.v1 フレームの長さが不足しています ({frame.Length} bytes)。");

		var expiresInMs = BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(1, 4));
		var urlLen = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(5, 2));
		if (7 + urlLen > frame.Length)
			throw new FormatException("migrate.v1 の URL がフレーム長を超えています。");

		var url = Encoding.ASCII.GetString(frame.Slice(7, urlLen));
		return new BosaiNetworkMigrateFrame(expiresInMs, url);
	}

	/// <summary>
	/// 圧縮形式に応じて電文ボディを展開する
	/// </summary>
	public static byte[] DecompressBody(BosaiNetworkDataFrame frame)
		=> DecompressBody(frame.Body, frame.Compression);

	/// <summary>
	/// 圧縮形式に応じて電文ボディを展開する
	/// </summary>
	public static byte[] DecompressBody(byte[] body, BosaiNetworkCompression compression)
	{
		switch (compression)
		{
			case BosaiNetworkCompression.None:
				return body;

			case BosaiNetworkCompression.Gzip:
			{
				using var input = new MemoryStream(body, writable: false);
				using var gzip = new GZipStream(input, CompressionMode.Decompress);
				return ReadStreamWithLimit(gzip, MaxDecompressedBytes);
			}

			case BosaiNetworkCompression.Zip:
			{
				using var input = new MemoryStream(body, writable: false);
				using var archive = new ZipArchive(input, ZipArchiveMode.Read);
				if (archive.Entries.Count == 0)
					throw new InvalidDataException("ZIP アーカイブ内にエントリが存在しません。");
				using var entryStream = archive.Entries[0].Open();
				return ReadStreamWithLimit(entryStream, MaxDecompressedBytes);
			}

			default:
				throw new NotSupportedException($"未対応の圧縮形式です: 0x{(byte)compression:X2}");
		}
	}

	private static byte[] ReadStreamWithLimit(Stream stream, int maxBytes)
	{
		using var output = new MemoryStream();
		var buffer = new byte[16 * 1024];
		int read;
		while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
		{
			if (output.Length + read > maxBytes)
				throw new InvalidDataException($"展開後のデータサイズが上限 ({maxBytes} bytes) を超えました。");
			output.Write(buffer, 0, read);
		}
		return output.ToArray();
	}
}
