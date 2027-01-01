using KyoshinEewViewer.JmaXmlParser;
using KyoshinEewViewer.Series.KyoshinMonitor.Models;
using KyoshinMonitorLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EewHypocenterModel = KyoshinEewViewer.Series.KyoshinMonitor.Models.EewHypocenter;
using EewModel = KyoshinEewViewer.Series.KyoshinMonitor.Models.Eew;

namespace KyoshinEewViewer.Series.KyoshinMonitor.Services.Eew;

/// <summary>
/// 気象庁防災情報 XML (VXSE45 / VXSE43) を <see cref="EewModel"/> へ変換する
/// </summary>
internal static class EewJmaXmlConverter
{
	private static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);

	public static EewModel CreateForecastEew(
		JmaXmlDocument<EewForecastView> report,
		EewSource source,
		string sourcePrefix,
		bool isTraining,
		DateTime receiveTime)
	{
		var earthquake = report.EewBody.Earthquake ?? throw new InvalidDataException("Earthquake 要素が見つかりません");
		var warningAreas = report.EewBody.Intensity?.Forecast?.Prefs
			.SelectMany(p => p.Areas.Where(a => a.Category.Kind.CodeAsInt is 10 or 11 or 19))
			.ToArray();

		return new EewModel
		{
			Id = report.Head.EventId,
			IsTraining = isTraining,
			Source = source,
			DisplaySource = $"{sourcePrefix}({report.Control.EditorialOffice})",
			ReceiveTime = receiveTime,
			SerialNo = report.Head.SerialAsInt,
			IsFinal = report.EewBody.NextAdvisory == "この情報をもって、緊急地震速報：最終報とします。",
			MaxIntensity = report.EewBody.Intensity?.Forecast?.ForecastIntFrom.ToJmaIntensity() ?? JmaIntensity.Unknown,
			IsIntensityOver = report.EewBody.Intensity?.Forecast?.ForecastIntTo == "over",
			Hypocenter = new EewHypocenterModel
			{
				OccurrenceTime = ToJstDateTime(earthquake.OriginTime ?? earthquake.ArrivalTime),
				Place = earthquake.Hypocenter.Area.Name,
				Location = CoordinateConverter.GetLocation(earthquake.Hypocenter.Area.Coordinate.Value),
				Magnitude = earthquake.Magnitude.ValueAsFloat is { } m && !float.IsNaN(m) ? m : null,
				Depth = CoordinateConverter.GetDepth(earthquake.Hypocenter.Area.Coordinate.Value) ?? -1,
				IsTemporary = earthquake.Condition == "仮定震源要素",
				Accuracy = new EewHypocenterAccuracy
				{
					IsLocked = earthquake.Hypocenter.Accuracy.EpicenterRank2AsInt == 9,
					LocationAccuracy = earthquake.Hypocenter.Accuracy.EpicenterRankAsInt,
					DepthAccuracy = earthquake.Hypocenter.Accuracy.DepthRankAsInt,
					MagnitudeAccuracy = earthquake.Hypocenter.Accuracy.MagnitudeCalculationRankAsInt,
				},
			},
			IntensityForecastMap = BuildForecastMap(report.EewBody.Intensity?.Forecast),
			WarningAreas = warningAreas is { Length: > 0 } ? new EewWarningAreas
			{
				DisplaySource = $"{sourcePrefix} 予報電文",
				SerialNo = report.Head.SerialAsInt,
				Codes = warningAreas.Select(a => a.CodeAsInt).Distinct().ToArray(),
				Names = EewAreaGroups.Compressor.Compress(warningAreas.Select(a => a.Name).ToArray()),
			} : null,
			IsWarning = report.EewBody.Comments?.WarningCommentCode.Contains("0201") ?? false,
		};
	}

	public static EewModel CreateWarningEew(
		JmaXmlDocument<EewWarningView> report,
		EewSource source,
		string sourcePrefix,
		bool isTraining,
		DateTime receiveTime)
	{
		var earthquake = report.EewBody.Earthquake ?? throw new InvalidDataException("Earthquake 要素が見つかりません");
		var warningAreas = report.EewBody.Intensity?.Forecast?.Prefs
			.SelectMany(p => p.Areas.Where(a => a.Category.Kind.CodeAsInt is 10 or 11 or 19))
			.ToArray();

		return new EewModel
		{
			Id = report.Head.EventId,
			IsTraining = isTraining,
			Source = source,
			DisplaySource = $"{sourcePrefix}({report.Control.EditorialOffice}) 警報電文",
			ReceiveTime = receiveTime,
			SerialNo = report.Head.SerialAsInt,
			IsFinal = report.EewBody.NextAdvisory == "この情報をもって、緊急地震速報：最終報とします。",
			MaxIntensity = report.EewBody.Intensity?.Forecast?.ForecastIntFrom.ToJmaIntensity() ?? JmaIntensity.Unknown,
			IsIntensityOver = report.EewBody.Intensity?.Forecast?.ForecastIntTo == "over",
			Hypocenter = new EewHypocenterModel
			{
				OccurrenceTime = ToJstDateTime(earthquake.OriginTime ?? earthquake.ArrivalTime),
				Place = earthquake.Hypocenter.Area.Name,
				Location = CoordinateConverter.GetLocation(earthquake.Hypocenter.Area.Coordinate.Value),
				Magnitude = earthquake.Magnitude.ValueAsFloat is { } m && !float.IsNaN(m) ? m : null,
				Depth = CoordinateConverter.GetDepth(earthquake.Hypocenter.Area.Coordinate.Value) ?? -1,
				IsTemporary = earthquake.Condition == "仮定震源要素",
			},
			IsWarning = true,
			WarningAreas = new EewWarningAreas
			{
				DisplaySource = $"{sourcePrefix} 警報電文",
				SerialNo = report.Head.SerialAsInt,
				Codes = warningAreas?.Select(a => a.CodeAsInt).Distinct().ToArray() ?? [],
				Names = EewAreaGroups.Compressor.Compress(warningAreas?.Select(a => a.Name).ToArray() ?? []),
				IsWarningTelegram = true,
			},
		};
	}

	private static Dictionary<int, JmaIntensity>? BuildForecastMap(
		JmaXmlParser.Data.Eew.IntensityForecast<EewForecastView>? forecast)
	{
		if (forecast == null)
			return null;

		Dictionary<int, JmaIntensity>? map = null;
		foreach (var pref in forecast.Prefs)
		{
			foreach (var area in pref.Areas)
			{
				var intensity = (area.ForecastIntTo == "over" ? area.ForecastIntFrom : area.ForecastIntTo).ToJmaIntensity();
				if (intensity is < JmaIntensity.Int0 or > JmaIntensity.Int7)
					continue;
				map ??= [];
				if (!map.TryGetValue(area.CodeAsInt, out var current) || current < intensity)
					map[area.CodeAsInt] = intensity;
			}
		}
		return map;
	}

	private static DateTime ToJstDateTime(DateTimeOffset value)
		=> value.ToOffset(JstOffset).DateTime;
}
