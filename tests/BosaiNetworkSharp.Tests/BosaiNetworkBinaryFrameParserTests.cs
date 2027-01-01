using BosaiNetworkSharp.WebSocket;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace BosaiNetworkSharp.Tests;

public class BosaiNetworkBinaryFrameParserTests
{
	[Fact(DisplayName = "pingとpongフレームを先頭バイトのみで解釈する")]
	public void PingとPongフレームを先頭バイトのみで解釈する()
	{
		Assert.IsType<BosaiNetworkPingFrame>(BosaiNetworkBinaryFrameParser.Parse([0x01]));
		// 将来の拡張バイトが付いていても先頭 1 バイトのみで解釈する
		Assert.IsType<BosaiNetworkPingFrame>(BosaiNetworkBinaryFrameParser.Parse([0x01, 0xFF, 0x00]));
		Assert.IsType<BosaiNetworkPongFrame>(BosaiNetworkBinaryFrameParser.Parse([0x02]));
		Assert.IsType<BosaiNetworkPongFrame>(BosaiNetworkBinaryFrameParser.Parse([0x02, 0x42]));
	}

	[Fact(DisplayName = "connected_v1フレームからUUIDと購読チャンネル一覧を解釈する")]
	public void ConnectedV1フレームからUUIDと購読チャンネル一覧を解釈する()
	{
		var expectedId = Guid.Parse("0193d5c4-7a2e-7c3d-9f1e-2b4a6c8d0e1f");
		var ch1 = Encoding.ASCII.GetBytes("telegram.eew.paid.raw");
		var ch2 = Encoding.ASCII.GetBytes("telegram.earthquake.free.json");

		using var ms = new MemoryStream();
		ms.WriteByte(0x03);
		ms.Write(expectedId.ToByteArray(bigEndian: true));
		ms.WriteByte(2);
		ms.WriteByte((byte)ch1.Length);
		ms.Write(ch1);
		ms.WriteByte((byte)ch2.Length);
		ms.Write(ch2);
		// 後方互換の末尾拡張バイト
		ms.Write([0xAA, 0xBB]);

		var frame = Assert.IsType<BosaiNetworkConnectedFrame>(BosaiNetworkBinaryFrameParser.Parse(ms.ToArray()));
		Assert.Equal(expectedId, frame.ConnectionId);
		Assert.Equal(["telegram.eew.paid.raw", "telegram.earthquake.free.json"], frame.Channels);
	}

	[Fact(DisplayName = "data_v1フレームのヘッダ拡張バイトをスキップして3足すHの位置からボディを読み取る")]
	public void DataV1フレームのヘッダ拡張バイトをスキップしてボディを読み取る()
	{
		var idBytes = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
		var channelBytes = Encoding.ASCII.GetBytes("telegram.eew.paid.raw");
		var dataTypeBytes = Encoding.ASCII.GetBytes("VXSE45");
		var extraHeaderBytes = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
		var bodyBytes = Encoding.UTF8.GetBytes("<Report/>");

		var headerLen = (ushort)(1 + 1 + 1 + 32 + 1 + channelBytes.Length + 1 + dataTypeBytes.Length + extraHeaderBytes.Length);
		using var ms = new MemoryStream();
		ms.WriteByte(0x04);
		Span<byte> lenBuf = stackalloc byte[2];
		BinaryPrimitives.WriteUInt16BigEndian(lenBuf, headerLen);
		ms.Write(lenBuf);
		ms.WriteByte((byte)BosaiNetworkDataFormat.Xml);
		ms.WriteByte((byte)BosaiNetworkCompression.None);
		// resent(0x01) + training(0x02) + 未定義ビット(0x80)
		ms.WriteByte(0x83);
		ms.Write(idBytes);
		ms.WriteByte((byte)channelBytes.Length);
		ms.Write(channelBytes);
		ms.WriteByte((byte)dataTypeBytes.Length);
		ms.Write(dataTypeBytes);
		ms.Write(extraHeaderBytes);
		ms.Write(bodyBytes);

		var frame = Assert.IsType<BosaiNetworkDataFrame>(BosaiNetworkBinaryFrameParser.Parse(ms.ToArray()));
		Assert.Equal(BosaiNetworkDataFormat.Xml, frame.Format);
		Assert.Equal(BosaiNetworkCompression.None, frame.Compression);
		Assert.True(frame.IsResent);
		Assert.True(frame.IsTrainingOrTest);
		Assert.Equal(Convert.ToHexStringLower(idBytes), frame.Id);
		Assert.Equal("telegram.eew.paid.raw", frame.Channel);
		Assert.Equal("VXSE45", frame.DataTypeCode);
		Assert.Equal(bodyBytes, frame.Body);
	}

	[Fact(DisplayName = "migrate_v1フレームと未知フレーム種別を解釈する")]
	public void MigrateV1フレームと未知フレーム種別を解釈する()
	{
		// 改変URLを使用する
		var urlBytes = Encoding.ASCII.GetBytes("wss://d02.tokyo.wsbosainetwork.invalid/v1/websocket?ticket=bnm_test");
		using var ms = new MemoryStream();
		ms.WriteByte(0x05);
		Span<byte> buf = stackalloc byte[6];
		BinaryPrimitives.WriteUInt32BigEndian(buf[..4], 30000);
		BinaryPrimitives.WriteUInt16BigEndian(buf[4..6], (ushort)urlBytes.Length);
		ms.Write(buf);
		ms.Write(urlBytes);

		var migrate = Assert.IsType<BosaiNetworkMigrateFrame>(BosaiNetworkBinaryFrameParser.Parse(ms.ToArray()));
		Assert.Equal(30000u, migrate.ExpiresInMs);
		Assert.Equal("wss://d02.tokyo.wsbosainetwork.invalid/v1/websocket?ticket=bnm_test", migrate.Url);

		var unknown = Assert.IsType<BosaiNetworkUnknownFrame>(BosaiNetworkBinaryFrameParser.Parse([0x7F, 0x01, 0x02]));
		Assert.Equal(0x7F, unknown.MessageType);
	}

	[Fact(DisplayName = "非圧縮_Gzip_Zipの各ボディを展開できる")]
	public void 非圧縮_Gzip_Zipの各ボディを展開できる()
	{
		var raw = Encoding.UTF8.GetBytes("{\"type\":\"eew_forecast\",\"test\":true}");

		Assert.Equal(raw, BosaiNetworkBinaryFrameParser.DecompressBody(raw, BosaiNetworkCompression.None));

		byte[] gzipped;
		using (var ms = new MemoryStream())
		{
			using (var gz = new GZipStream(ms, CompressionMode.Compress, leaveOpen: true))
				gz.Write(raw);
			gzipped = ms.ToArray();
		}
		Assert.Equal(raw, BosaiNetworkBinaryFrameParser.DecompressBody(gzipped, BosaiNetworkCompression.Gzip));

		byte[] zipped;
		using (var ms = new MemoryStream())
		{
			using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
			{
				var entry = archive.CreateEntry("telegram.xml");
				using var entryStream = entry.Open();
				entryStream.Write(raw);
			}
			zipped = ms.ToArray();
		}
		Assert.Equal(raw, BosaiNetworkBinaryFrameParser.DecompressBody(zipped, BosaiNetworkCompression.Zip));
	}

	[Fact(DisplayName = "不正なバイナリフレームはFormatExceptionを投げる")]
	public void 不正なバイナリフレームはFormatExceptionを投げる()
	{
		byte[][] invalidFrames =
		[
			[],
			[0x03, 0x00, 0x01],
			[0x04, 0x00],
			[0x04, 0x01, 0x00, 0x01], // ヘッダ長がフレーム長超過
			[0x05, 0x00, 0x00, 0x00, 0x01, 0x00, 0x10, (byte)'a'], // URL 長超過
		];

		foreach (var frame in invalidFrames)
			Assert.Throws<FormatException>(() => BosaiNetworkBinaryFrameParser.Parse(frame));
	}
}
