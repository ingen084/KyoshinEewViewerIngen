using BosaiNetworkSharp;
using BosaiNetworkSharp.JsonModels.Eew;
using BosaiNetworkSharp.WebSocket;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.JmaXmlParser;
using KyoshinEewViewer.Series.KyoshinMonitor.Models;
using KyoshinMonitorLib;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using EewHypocenterModel = KyoshinEewViewer.Series.KyoshinMonitor.Models.EewHypocenter;
using EewModel = KyoshinEewViewer.Series.KyoshinMonitor.Models.Eew;

namespace KyoshinEewViewer.Series.KyoshinMonitor.Services.Eew;

/// <summary>
/// BosaiNetwork から受信した EEW 電文 (JMA XML / BosaiNetwork-JSON) を EewController へ渡す
/// </summary>
internal sealed class BosaiNetworkEewReceiver
{
	private static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);
	private static readonly TimeSpan MaxResentAge = TimeSpan.FromMinutes(3);

	private ILogger Logger { get; }
	private KyoshinEewViewerConfiguration Config { get; }
	private IEewController EewController { get; }
	private Func<DateTime> GetCurrentTime { get; }

	public BosaiNetworkEewReceiver(
		ILogger<BosaiNetworkEewReceiver> logger,
		KyoshinEewViewerConfiguration config,
		IEewController eewController,
		Func<DateTime> getCurrentTime)
	{
		Logger = logger;
		Config = config;
		EewController = eewController;
		GetCurrentTime = getCurrentTime;
	}

	public void Receive(BosaiNetworkDataFrame frame)
	{
		var sw = Stopwatch.StartNew();
		try
		{
			var payload = BosaiNetworkBinaryFrameParser.DecompressBody(frame);
			switch (frame.Format)
			{
				case BosaiNetworkDataFormat.Xml:
					ReceiveXml(payload, frame.DataTypeCode, frame.IsResent);
					break;

				case BosaiNetworkDataFormat.BosaiNetworkJson:
					ReceiveJson(payload, frame.IsResent);
					break;

				default:
					Logger.LogDebug("未対応の BosaiNetwork 電文フォーマットを無視しました: {Format} ({Channel})", frame.Format, frame.Channel);
					break;
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork の EEW 電文処理中にエラーが発生しました: {Channel} {Id}", frame.Channel, frame.Id);
		}
		finally
		{
			Logger.LogDebug("BosaiNetwork EEW 処理時間: {TotalMilliseconds:0.000}ms", sw.Elapsed.TotalMilliseconds);
		}
	}

	private void ReceiveXml(byte[] xmlBytes, string dataTypeCode, bool isResent)
	{
		if (string.Equals(dataTypeCode, "VXSE42", StringComparison.OrdinalIgnoreCase))
		{
			Logger.LogInformation("BosaiNetwork から緊急地震速報配信テスト電文 (VXSE42) を受信しました");
			return;
		}

		if (string.Equals(dataTypeCode, "VXSE43", StringComparison.OrdinalIgnoreCase))
		{
			ReceiveXmlWarning(xmlBytes, isResent);
			return;
		}

		if (string.Equals(dataTypeCode, "VXSE45", StringComparison.OrdinalIgnoreCase))
		{
			ReceiveXmlForecast(xmlBytes, isResent);
			return;
		}

		// dataTypeCode が未設定または未知の場合は予報ビューでタイトルを確認し、警報なら読み直す
		using var stream = new MemoryStream(xmlBytes, writable: false);
		var report = JmaXml.Read<EewForecastView>(stream);
		if (report.Control.Title == "緊急地震速報（警報）")
		{
			ReceiveXmlWarning(xmlBytes, isResent);
			return;
		}
		ProcessXmlForecastReport(report, isResent);
	}

	private void ReceiveXmlForecast(byte[] xmlBytes, bool isResent)
	{
		using var stream = new MemoryStream(xmlBytes, writable: false);
		var report = JmaXml.Read<EewForecastView>(stream);
		ProcessXmlForecastReport(report, isResent);
	}

	private void ProcessXmlForecastReport(JmaXmlDocument<EewForecastView> report, bool isResent)
	{
		if (report.Control.Title == "緊急地震速報配信テスト")
		{
			Logger.LogInformation("BosaiNetwork から緊急地震速報のテスト電文を受信しました: {EventId} / {EditorialOffice}", report.Head.EventId, report.Control.EditorialOffice);
			return;
		}

		if (!TryResolveXmlStatus(report.Control.Status, out var isTraining))
			return;

		if (report.Control.Title != "緊急地震速報（地震動予報）")
		{
			if (report.Control.Title != "緊急地震速報（予報）")
				Logger.LogWarning("BosaiNetwork から EEW 予報以外の電文を受信しました: {Title}", report.Control.Title);
			return;
		}

		if (string.IsNullOrWhiteSpace(report.Head.EventId))
		{
			LogInvalid("EventId がありません", null);
			return;
		}

		var receiveTime = ResolveReceiveTime(report.Head.ReportDateTime, isResent, out var isExpired);
		if (isExpired)
			return;

		if (report.Head.InfoType == "取消")
		{
			Logger.LogInformation("BosaiNetwork から EEW 取消報を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);
			EewController.Cancelled(EewModel.GetKey(report.Head.EventId, isTraining), receiveTime);
			return;
		}

		Logger.LogInformation("BosaiNetwork から EEW 予報電文を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);

		var eew = EewJmaXmlConverter.CreateForecastEew(report, EewSource.BosaiNetwork, "BosaiNetwork", isTraining, receiveTime);
		EewController.Update(eew, receiveTime);
	}

	private void ReceiveXmlWarning(byte[] xmlBytes, bool isResent)
	{
		using var stream = new MemoryStream(xmlBytes, writable: false);
		var report = JmaXml.Read<EewWarningView>(stream);

		if (!TryResolveXmlStatus(report.Control.Status, out var isTraining))
			return;

		if (report.Control.Title != "緊急地震速報（警報）")
		{
			Logger.LogWarning("BosaiNetwork から EEW 警報以外の電文を受信しました: {Title}", report.Control.Title);
			return;
		}

		if (string.IsNullOrWhiteSpace(report.Head.EventId))
		{
			LogInvalid("EventId がありません", null);
			return;
		}

		var receiveTime = ResolveReceiveTime(report.Head.ReportDateTime, isResent, out var isExpired);
		if (isExpired)
			return;

		if (report.Head.InfoType == "取消")
		{
			Logger.LogInformation("BosaiNetwork から EEW 警報の取消報を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);
			EewController.WarningCancelled(EewModel.GetKey(report.Head.EventId, isTraining), receiveTime);
			return;
		}

		Logger.LogInformation("BosaiNetwork から EEW 警報電文を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);

		var eew = EewJmaXmlConverter.CreateWarningEew(report, EewSource.BosaiNetwork, "BosaiNetwork", isTraining, receiveTime);
		EewController.UpdateWarning(eew, receiveTime);
	}

	internal void ReceiveJson(ReadOnlySpan<byte> utf8Json, bool isResent)
	{
		var message = JsonSerializer.Deserialize(utf8Json, BosaiNetworkJsonSerializerContext.Default.BosaiNetworkEewMessage);
		ReceiveJson(message, isResent);
	}

	internal void ReceiveJson(BosaiNetworkEewMessage? message, bool isResent = false)
	{
		if (message == null)
		{
			LogInvalid("電文が空です", null);
			return;
		}

		if (string.Equals(message.Type, "eew_distribution_test", StringComparison.Ordinal))
		{
			Logger.LogInformation("BosaiNetwork から緊急地震速報配信テストを受信しました: {EventId}", message.EventId);
			return;
		}

		var isWarningTelegram = string.Equals(message.Type, "eew_warning", StringComparison.Ordinal);
		if (!isWarningTelegram && !string.Equals(message.Type, "eew_forecast", StringComparison.Ordinal))
		{
			Logger.LogDebug("EEW 以外の BosaiNetwork-JSON 電文を無視しました: {Type}", message.Type);
			return;
		}

		if (!TryResolveJsonStatus(message.Status, out var isTraining))
			return;

		if (string.IsNullOrWhiteSpace(message.EventId))
		{
			LogInvalid("eventId がありません", null);
			return;
		}

		var receiveTime = ResolveReceiveTime(message.ReportTime, isResent, out var isExpired);
		if (isExpired)
			return;

		var key = EewModel.GetKey(message.EventId, isTraining);
		if (string.Equals(message.InfoType, "cancel", StringComparison.Ordinal))
		{
			if (isWarningTelegram)
			{
				Logger.LogInformation("BosaiNetwork から EEW 警報の取消報を受信しました: {EventId} ({Status})", message.EventId, message.Status);
				EewController.WarningCancelled(key, receiveTime);
				return;
			}
			Logger.LogInformation("BosaiNetwork から EEW 取消報を受信しました: {EventId} ({Status})", message.EventId, message.Status);
			EewController.Cancelled(key, receiveTime);
			return;
		}

		if (message.Data is not { } data)
		{
			LogInvalid("data がありません", message.EventId);
			return;
		}
		if (data.Hypocenter is not { } hypocenter)
		{
			LogInvalid("hypocenter がありません", message.EventId);
			return;
		}
		if (message.SerialNo is not { } serialNo)
		{
			LogInvalid("serialNo がありません", message.EventId);
			return;
		}
		if ((data.OriginTime ?? data.ArrivalTime) is not { } occurrenceTime)
		{
			LogInvalid("originTime / arrivalTime がありません", message.EventId);
			return;
		}

		var isPaid = string.Equals(message.Edition, "paid", StringComparison.OrdinalIgnoreCase);
		var source = isPaid ? EewSource.BosaiNetwork : EewSource.BosaiNetworkFree;
		var baseDisplaySource = !string.IsNullOrWhiteSpace(message.EditorialOffice)
			? $"BosaiNetwork({message.EditorialOffice})"
			: "BosaiNetwork";
		var displaySource = isWarningTelegram ? $"{baseDisplaySource} 警報電文" : baseDisplaySource;

		var maxIntensityRange = data.ForecastIntensity?.MaxIntensity;
		var maxIntensity = ParseJsonIntensity(maxIntensityRange?.From);
		var isIntensityOver = string.Equals(maxIntensityRange?.To, "over", StringComparison.OrdinalIgnoreCase);

		var intensityForecastMap = BuildJsonForecastMap(data.Regions);
		var warningAreas = BuildJsonWarningAreas(data.Regions, serialNo, isWarningTelegram);

		var isTemporary = string.Equals(hypocenter.Type, "plum", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(hypocenter.Type, "level", StringComparison.OrdinalIgnoreCase);

		var eew = new EewModel
		{
			Id = message.EventId,
			IsTraining = isTraining,
			Source = source,
			DisplaySource = displaySource,
			ReceiveTime = receiveTime,
			SerialNo = serialNo,
			IsFinal = !isWarningTelegram && data.IsLastInfo,
			MaxIntensity = maxIntensity,
			IsIntensityOver = isIntensityOver,
			Hypocenter = new EewHypocenterModel
			{
				OccurrenceTime = ToJstDateTime(occurrenceTime),
				Place = hypocenter.Name,
				Location = ToLocation(hypocenter.Coordinates),
				Magnitude = hypocenter.Magnitude is { } mag && float.IsFinite(mag) ? mag : null,
				Depth = hypocenter.Depth ?? -1,
				IsTemporary = isTemporary,
				Accuracy = hypocenter.Accuracy == null ? null : new EewHypocenterAccuracy
				{
					IsLocked = ParseRank(hypocenter.Accuracy.EpicenterRank2) == 9,
					LocationAccuracy = ParseRank(hypocenter.Accuracy.EpicenterRank),
					DepthAccuracy = ParseRank(hypocenter.Accuracy.DepthRank),
					MagnitudeAccuracy = ParseRank(hypocenter.Accuracy.MagnitudeRank),
				},
			},
			IntensityForecastMap = intensityForecastMap,
			WarningAreas = warningAreas,
			IsWarning = isWarningTelegram || data.IsWarning,
		};

		if (isWarningTelegram)
		{
			Logger.LogInformation("BosaiNetwork から EEW 警報電文 (JSON) を受信しました: {EventId} ({Status})", message.EventId, message.Status);
			EewController.UpdateWarning(eew, receiveTime);
		}
		else
		{
			Logger.LogInformation("BosaiNetwork から EEW 予報電文 (JSON) を受信しました: {EventId} ({Status})", message.EventId, message.Status);
			EewController.Update(eew, receiveTime);
		}
	}

	private bool TryResolveXmlStatus(string status, out bool isTraining)
	{
		isTraining = false;
		if (status == "通常")
			return true;
		if (status == "訓練")
		{
			if (!Config.BosaiNetwork.ReceiveTraining)
			{
				Logger.LogInformation("BosaiNetwork から訓練電文を受信しましたが、訓練報を受信しない設定のため処理しませんでした");
				return false;
			}
			isTraining = true;
			return true;
		}
		return false;
	}

	private bool TryResolveJsonStatus(string? status, out bool isTraining)
	{
		isTraining = false;
		if (string.Equals(status, "normal", StringComparison.Ordinal))
			return true;
		if (string.Equals(status, "exercise", StringComparison.Ordinal))
		{
			if (!Config.BosaiNetwork.ReceiveTraining)
			{
				Logger.LogInformation("BosaiNetwork から訓練電文を受信しましたが、訓練報を受信しない設定のため処理しませんでした");
				return false;
			}
			isTraining = true;
			return true;
		}
		return false;
	}

	private DateTime ResolveReceiveTime(DateTimeOffset? reportTime, bool isResent, out bool isExpired)
	{
		isExpired = false;
		var now = GetCurrentTime();
		if (!isResent || reportTime is not { } rt)
			return now;

		var reportJst = ToJstDateTime(rt);
		if (now - reportJst >= MaxResentAge)
		{
			Logger.LogDebug("再送された電文は期限切れのためスキップしました: {ReportTime:yyyy/MM/dd HH:mm:ss}", reportJst);
			isExpired = true;
			return reportJst;
		}
		// 未来時刻にならないよう現在時刻を上限にする
		return reportJst < now ? reportJst : now;
	}

	private static Dictionary<int, JmaIntensity>? BuildJsonForecastMap(BosaiNetworkEewRegion[]? regions)
	{
		if (regions is not { Length: > 0 })
			return null;

		Dictionary<int, JmaIntensity>? map = null;
		foreach (var region in regions)
		{
			if (!int.TryParse(region.Code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
				continue;
			var intensity = ResolveJsonRegionIntensity(region.Intensity);
			if (!IsValidIntensity(intensity))
				continue;
			map ??= [];
			if (!map.TryGetValue(code, out var current) || current < intensity)
				map[code] = intensity;
		}
		return map;
	}

	private static EewWarningAreas? BuildJsonWarningAreas(BosaiNetworkEewRegion[]? regions, int serialNo, bool isWarningTelegram)
	{
		if (regions is not { Length: > 0 })
			return null;

		var warningRegions = regions
			.Where(r => r.IsWarning && int.TryParse(r.Code, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
			.Select(r => (Code: int.Parse(r.Code!, NumberStyles.Integer, CultureInfo.InvariantCulture), r.Name))
			.DistinctBy(r => r.Code)
			.ToArray();

		if (warningRegions.Length == 0)
			return null;

		return new EewWarningAreas
		{
			DisplaySource = isWarningTelegram ? "BosaiNetwork 警報電文" : "BosaiNetwork 予報電文",
			SerialNo = serialNo,
			Codes = warningRegions.Select(r => r.Code).ToArray(),
			Names = EewAreaGroups.Compressor.Compress(warningRegions.Select(r => r.Name).OfType<string>().ToArray()),
			IsWarningTelegram = isWarningTelegram,
		};
	}

	private static JmaIntensity ResolveJsonRegionIntensity(BosaiNetworkIntensityRange? range)
	{
		if (range == null)
			return JmaIntensity.Unknown;
		if (string.Equals(range.To, "over", StringComparison.OrdinalIgnoreCase))
			return ParseJsonIntensity(range.From);

		var to = ParseJsonIntensity(range.To);
		return IsValidIntensity(to) ? to : ParseJsonIntensity(range.From);
	}

	private static JmaIntensity ParseJsonIntensity(string? value)
	{
		if (string.IsNullOrWhiteSpace(value) || string.Equals(value, "unknown", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "over", StringComparison.OrdinalIgnoreCase))
			return JmaIntensity.Unknown;
		return value.ToJmaIntensity();
	}

	private static bool IsValidIntensity(JmaIntensity intensity)
		=> intensity is >= JmaIntensity.Int0 and <= JmaIntensity.Int7;

	private static Location? ToLocation(BosaiNetworkCoordinates? coordinates)
	{
		if (coordinates?.Latitude is not { } lat || coordinates.Longitude is not { } lon)
			return null;
		if (!double.IsFinite(lat.Value) || !double.IsFinite(lon.Value))
			return null;
		if (lat.Value is < -90 or > 90 || lon.Value is < -180 or > 180)
			return null;
		return new Location((float)lat.Value, (float)lon.Value);
	}

	private static int ParseRank(string? rank)
		=> int.TryParse(rank, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

	private static DateTime ToJstDateTime(DateTimeOffset value)
		=> value.ToOffset(JstOffset).DateTime;

	private void LogInvalid(string reason, string? eventId)
		=> Logger.LogWarning("BosaiNetwork の EEW に必要な情報が欠けているため処理しませんでした: {Reason} {EventId}", reason, eventId);
}
