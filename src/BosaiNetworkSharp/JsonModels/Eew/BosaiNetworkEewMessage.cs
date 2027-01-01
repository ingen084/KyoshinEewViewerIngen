using System;
using System.Text.Json.Serialization;

namespace BosaiNetworkSharp.JsonModels.Eew;

/// <summary>
/// BosaiNetwork-JSON 形式の緊急地震速報電文 (eew_warning / eew_forecast / eew_distribution_test)
/// </summary>
public class BosaiNetworkEewMessage
{
	[JsonPropertyName("type")]
	public string? Type { get; set; }

	[JsonPropertyName("version")]
	public string? Version { get; set; }

	[JsonPropertyName("edition")]
	public string? Edition { get; set; }

	[JsonPropertyName("status")]
	public string? Status { get; set; }

	[JsonPropertyName("infoType")]
	public string? InfoType { get; set; }

	[JsonPropertyName("reportTime")]
	public DateTimeOffset? ReportTime { get; set; }

	[JsonPropertyName("pressTime")]
	public DateTimeOffset? PressTime { get; set; }

	[JsonPropertyName("headline")]
	public string? Headline { get; set; }

	[JsonPropertyName("eventId")]
	public string? EventId { get; set; }

	[JsonPropertyName("serialNo")]
	public int? SerialNo { get; set; }

	[JsonPropertyName("editorialOffice")]
	public string? EditorialOffice { get; set; }

	[JsonPropertyName("publishingOffice")]
	public string? PublishingOffice { get; set; }

	[JsonPropertyName("data")]
	public BosaiNetworkEewData? Data { get; set; }
}

public class BosaiNetworkEewData
{
	[JsonPropertyName("isWarning")]
	public bool IsWarning { get; set; }

	[JsonPropertyName("isLastInfo")]
	public bool IsLastInfo { get; set; }

	[JsonPropertyName("originTime")]
	public DateTimeOffset? OriginTime { get; set; }

	[JsonPropertyName("arrivalTime")]
	public DateTimeOffset? ArrivalTime { get; set; }

	[JsonPropertyName("hypocenter")]
	public BosaiNetworkEewHypocenter? Hypocenter { get; set; }

	[JsonPropertyName("forecastIntensity")]
	public BosaiNetworkEewForecastIntensity? ForecastIntensity { get; set; }

	[JsonPropertyName("regions")]
	public BosaiNetworkEewRegion[]? Regions { get; set; }

	[JsonPropertyName("text")]
	public string? Text { get; set; }
}

public class BosaiNetworkEewHypocenter
{
	[JsonPropertyName("type")]
	public string? Type { get; set; }

	[JsonPropertyName("code")]
	public string? Code { get; set; }

	[JsonPropertyName("name")]
	public string? Name { get; set; }

	[JsonPropertyName("coordinates")]
	public BosaiNetworkCoordinates? Coordinates { get; set; }

	[JsonPropertyName("depth")]
	public int? Depth { get; set; }

	[JsonPropertyName("magnitude")]
	public float? Magnitude { get; set; }

	[JsonPropertyName("reduce")]
	public BosaiNetworkCodeName? Reduce { get; set; }

	[JsonPropertyName("accuracy")]
	public BosaiNetworkEewAccuracy? Accuracy { get; set; }

	[JsonPropertyName("landOrSea")]
	public string? LandOrSea { get; set; }
}

public class BosaiNetworkCoordinates
{
	[JsonPropertyName("latitude")]
	public BosaiNetworkCoordinateValue? Latitude { get; set; }

	[JsonPropertyName("longitude")]
	public BosaiNetworkCoordinateValue? Longitude { get; set; }
}

public class BosaiNetworkCoordinateValue
{
	[JsonPropertyName("value")]
	public double Value { get; set; }

	[JsonPropertyName("text")]
	public string? Text { get; set; }
}

public class BosaiNetworkCodeName
{
	[JsonPropertyName("code")]
	public string? Code { get; set; }

	[JsonPropertyName("name")]
	public string? Name { get; set; }
}

public class BosaiNetworkEewAccuracy
{
	[JsonPropertyName("epicenterRank")]
	public string? EpicenterRank { get; set; }

	[JsonPropertyName("epicenterRank2")]
	public string? EpicenterRank2 { get; set; }

	[JsonPropertyName("depthRank")]
	public string? DepthRank { get; set; }

	[JsonPropertyName("magnitudeRank")]
	public string? MagnitudeRank { get; set; }

	[JsonPropertyName("magnitudeStationCount")]
	public string? MagnitudeStationCount { get; set; }
}

public class BosaiNetworkEewForecastIntensity
{
	[JsonPropertyName("maxIntensity")]
	public BosaiNetworkIntensityRange? MaxIntensity { get; set; }

	[JsonPropertyName("maxLpgmIntensity")]
	public BosaiNetworkIntensityRange? MaxLpgmIntensity { get; set; }
}

public class BosaiNetworkIntensityRange
{
	[JsonPropertyName("from")]
	public string? From { get; set; }

	[JsonPropertyName("to")]
	public string? To { get; set; }
}

public class BosaiNetworkEewRegion
{
	[JsonPropertyName("code")]
	public string? Code { get; set; }

	[JsonPropertyName("name")]
	public string? Name { get; set; }

	[JsonPropertyName("isWarning")]
	public bool IsWarning { get; set; }

	[JsonPropertyName("intensity")]
	public BosaiNetworkIntensityRange? Intensity { get; set; }

	[JsonPropertyName("lpgmIntensity")]
	public BosaiNetworkIntensityRange? LpgmIntensity { get; set; }
}
