using KyoshinEewViewer.Series.KyoshinMonitor.Services.Eew;
using KyoshinEewViewer.Series.KyoshinMonitor.Services;
using KyoshinEewViewer.Series.KyoshinMonitor.Models;
using KyoshinEewViewer.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.CustomControl;
using SkiaSharp;
using KyoshinEewViewer.Map;
using BosaiNetworkSharp.WebSocket;
using KyoshinEewViewer.Services.ExternalPublishers.Axis;
using KyoshinEewViewer.Services.ExternalPublishers.Axis.ApiModels;
using KyoshinEewViewer.Services.ExternalPublishers.BosaiNetwork;
using System.Reactive.Linq;
using System.Text.Json;
using KyoshinEewViewer.Services.ExternalPublishers.Axis.ApiModels.Message;
using KyoshinMonitorLib;
using KyoshinEewViewer.Core;
using Microsoft.Extensions.Logging;

namespace KyoshinEewViewer.Series.KyoshinMonitor;

public class RealtimeEarthquakeInformationHost : EarthquakeInformationHost
{
	private ILogger Logger { get; }

	internal bool IsRunning { get; private set; }

	private EewController EewController { get; }
	public KyoshinMonitorWatchService KyoshinMonitorWatcher { get; }
	public SignalNowFileWatcher SignalNowEewReceiver { get; }
	public DmdataEewClientReceiver DmdataEewClientReceiver { get; }
	public EewTelegramSubscriber EewTelegramSubscriber { get; }
	private AxisEewReceiver AxisEewReceiver { get; }
	public AxisInformationProvider AxisInformationProvider { get; }
	private BosaiNetworkEewReceiver BosaiNetworkEewReceiver { get; }
	public BosaiNetworkInformationProvider BosaiNetworkInformationProvider { get; }
	private TimerService TimerService { get; }

	private KyoshinEventStateTracker EventStateTracker { get; } = new();

	public override DateTime CurrentTime =>
		Config.Eew.SyncKyoshinMonitorPsWave ? KyoshinMonitorWatcher.CurrentDisplayTime : TimerService.CurrentTime;

	public RealtimeEarthquakeInformationHost(
		ILogger<RealtimeEarthquakeInformationHost> logger,
		KyoshinEewViewerConfiguration config,
		EewController eewController,
		TimerService timerService,
		TelegramProvideService telegramProvider,
		AxisInformationProvider axisInformationProvider,
		BosaiNetworkInformationProvider bosaiNetworkInformationProvider,
		ObservationPointsUpdateService observationPointsUpdateService
	) : base(false, config)
	{
		ReplayDescription = "リアルタイム";

		Logger = logger;
		TimerService = timerService;
		EewController = eewController;
		EewController.EewUpdated += OnEewUpdated;
		TimerService.TimerElapsed += t => EewController.TimerElapsed(t);
		KyoshinMonitorWatcher = new KyoshinMonitorWatchService(AppLog.Create<KyoshinMonitorWatchService>(), Config, EewController, observationPointsUpdateService);
		KyoshinMonitorWatcher.RealtimeDataUpdated += OnRealtimeDataUpdated;
		TimerService.DelayedTimerElapsed += t =>
		{
			if (!IsRunning)
				return;
			KyoshinMonitorWatcher.TimerElapsed(t).Wait();
		};
		SignalNowEewReceiver = new SignalNowFileWatcher(AppLog.Create<SignalNowFileWatcher>(), config, EewController, TimerService);
		EewTelegramSubscriber = new EewTelegramSubscriber(AppLog.Create<EewTelegramSubscriber>(), EewController, telegramProvider, TimerService);
		AxisEewReceiver = new AxisEewReceiver(AppLog.Create<AxisEewReceiver>(), EewController);
		BosaiNetworkEewReceiver = new BosaiNetworkEewReceiver(AppLog.Create<BosaiNetworkEewReceiver>(), config, EewController, () => TimerService.CurrentTime);
		DmdataEewClientReceiver = new DmdataEewClientReceiver(AppLog.Create<DmdataEewClientReceiver>(), config, EewController, TimerService);

		DmdataEewClientReceiver.ObservePropertyChanged(x => x.IsEnabled).SubscribeLoggingErrors(x => DmdataEewClientEnabled = x);
		DmdataEewClientReceiver.ObservePropertyChanged(x => x.State).SubscribeLoggingErrors(x =>
		{
			DmdataEewClientDisconnected = x == DmdataEewClientConnectionState.Disconnected;
			DmdataEewClientNotReceiving = x == DmdataEewClientConnectionState.ConnectedNotReceiving;
		});
		DmdataEewClientReceiver.ObservePropertyChanged(x => x.StateDescription).SubscribeLoggingErrors(x => DmdataEewClientStateDescription = x);
		config.Eew.ObservePropertyChanged(x => x.PreferCalculatedIntensityForecast, pushCurrentValueOnSubscribe: false)
			.SubscribeLoggingErrors(_ => EewController.RefreshEewUpdated(TimerService.CurrentTime));

		EewTelegramSubscriber.ObservePropertyChanged(x => x.Enabled).SubscribeLoggingErrors(x => DmdataReceiving = x);
		EewTelegramSubscriber.ObservePropertyChanged(x => x.WarningOnlyEnabled).SubscribeLoggingErrors(x => DmdataWarningOnlyReceiving = x);
		EewTelegramSubscriber.ObservePropertyChanged(x => x.IsDisconnected).SubscribeLoggingErrors(x => DmdataDisconnected = x);
		KyoshinMonitorWatcher.WarningMessageUpdated += m => WarningMessage = m;
		KyoshinMonitorWatcher.RealtimeDataParseProcessStarted += t => IsWorking = true;
		KyoshinMonitorWatcher.DisconnectedStateChanged += disconnected =>
		{
			KyoshinMonitorDisconnected = disconnected;
			if (disconnected)
				EventStateTracker.Clear();
		};
		KyoshinMonitorWatcher.TimeSyncRequested += TimerService.SyncTimeNow;

		AxisInformationProvider = axisInformationProvider;
		BosaiNetworkInformationProvider = bosaiNetworkInformationProvider;

		// EEW受信
		EewController.EewUpdated += (time, eews) =>
		{
			Eews = eews.OrderByDescending(eew => eew.Hypocenter?.OccurrenceTime).ToArray();

			// 塗りつぶし地域組み立て
			var intensityAreas = eews.SelectMany(e => e.FillIntensityForecastMap ?? [])
				.GroupBy(p => p.Key, p => p.Value).ToDictionary(p => p.Key, p => p.Max());
			var warningAreaCodes = eews.SelectMany(e => e.WarningAreas?.Codes ?? []).Distinct().ToArray();
			if (Config.Eew.FillForecastIntensity && intensityAreas.Count != 0)
			{
				ShowIntensityColorSample = true;
				MapDisplayParameter = MapDisplayParameter with
				{
					CustomColorMap = new()
					{
						{
							LandLayerType.EarthquakeInformationSubdivisionArea,
							intensityAreas.ToDictionary(p => (long)p.Key, p => FixedObjectRenderer.IntensityPaintCache[p.Value].Background.Color)
						},
					}
				};
			}
			else if (Config.Eew.FillWarningArea && warningAreaCodes.Length != 0)
			{
				ShowIntensityColorSample = false;
				MapDisplayParameter = MapDisplayParameter with
				{
					CustomColorMap = new()
					{
						{
							LandLayerType.EarthquakeInformationSubdivisionArea,
							warningAreaCodes.ToDictionary(c => (long)c, c => SKColors.Tomato)
						},
					}
				};
			}
			else
			{
				ShowIntensityColorSample = false;
				MapDisplayParameter = MapDisplayParameter with { CustomColorMap = null };
			}

			UpateFocusPoint(time);
			OnEewUpdated(time, eews);
		};

		KyoshinMonitorWatcher.RealtimeDataUpdated += e =>
		{
			// 切断中は観測点のない更新でも切断の表示を残す
			if (!KyoshinMonitorDisconnected)
				WarningMessage = null;
			IsWorking = false;
			CurrentDisplayTime = e.time;
			KyoshinEvents = e.events;
			if (e.events.Length != 0)
			{
				foreach (var evt in e.events)
				{
					var result = EventStateTracker.CheckAndUpdate(evt);
					if (result.ShouldNotify)
						OnKyoshinEventUpdated((e.time, evt, result.IsLevelUp, result.IsRegionExpanded, result.IsSubRegionExpanded));
				}
				EventStateTracker.RemoveStaleEntries(e.events);

				// 揺れ検知地域を更新
				ShakeDetectedRegions = ShakeDetectedRegionBuilder.Build(e.events, RegionSubRegionMap);
				ShakeDetectedLevel = e.events.Max(ev => ev.Level);
			}
			else
			{
				ShakeDetectedRegions = [];
			}

			// 揺れ検知パネル表示判定: 通知レベル以上の場合のみ表示
			ShowShakeDetectedPanel = ShakeDetectedRegions.Length > 0 &&
				ShakeDetectedLevel >= Config.KyoshinMonitor.EventNotificationLevel;

			UpateFocusPoint(e.time);
			OnRealtimeDataUpdated(e);
		};
		IsSignalNowEewReceiving = SignalNowEewReceiver.CanReceive;

		Config.Axis.ObservePropertyChanged(x => x.Enable).SubscribeLoggingErrors(e => AxisReceiving = e);
		AxisInformationProvider.ObservePropertyChanged(x => x.IsConnected).SubscribeLoggingErrors(e => {
			AxisDisconnected = !e || (!AxisInformationProvider.CurrentPayload?.Channels.Contains("eew") ?? true);
		});
		AxisInformationProvider.MessageReceived += AxisMessageReceived;

		BosaiNetworkInformationProvider.ObservePropertyChanged(x => x.IsReceivingEew).SubscribeLoggingErrors(e => BosaiNetworkReceiving = e);
		BosaiNetworkInformationProvider.ObservePropertyChanged(x => x.IsConnected).SubscribeLoggingErrors(e => BosaiNetworkDisconnected = !e);
		BosaiNetworkInformationProvider.DataReceived += BosaiNetworkDataReceived;

		// 全EEWソース受信失敗の判定
		Observable.CombineLatest(
				this.ObservePropertyChanged(x => x.AxisReceiving).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.AxisDisconnected).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.BosaiNetworkReceiving).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.BosaiNetworkDisconnected).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.IsSignalNowEewReceiving).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.DmdataReceiving).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.DmdataDisconnected).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.DmdataEewClientEnabled).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.DmdataEewClientDisconnected).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.DmdataEewClientNotReceiving).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.Config, x => x.Eew, x => x.EnableKyoshinMonitor).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.Config, x => x.KyoshinMonitor, x => x.ReceiveMode).AsUnitObservable(),
				this.ObservePropertyChanged(x => x.KyoshinMonitorDisconnected).AsUnitObservable())
			.SubscribeLoggingErrors(e => {
				AllEewSourceFailed = (!AxisReceiving || AxisDisconnected) &&
									 (!BosaiNetworkReceiving || BosaiNetworkDisconnected) &&
									 !IsSignalNowEewReceiving &&
									 (!DmdataReceiving || DmdataDisconnected) &&
									 (!DmdataEewClientEnabled || DmdataEewClientDisconnected || DmdataEewClientNotReceiving) &&
									 (!Config.Eew.EnableKyoshinMonitor || Config.KyoshinMonitor.ReceiveMode == KyoshinEewViewerConfiguration.KyoshinMonitorConfig.Mode.None || KyoshinMonitorDisconnected);
			});
	}

	public void Start()
	{
		if (IsRunning)
			return;
		IsRunning = true;
		DmdataEewClientReceiver.Start();

		KyoshinEvents = [];
		ShakeDetectedRegions = [];
		KyoshinMonitorWatcher.ResetHistories();
		EventStateTracker.Clear();
		_ = KyoshinMonitorWatcher.Initalize();

		// 観測点から地域マッピングを構築
		KyoshinMonitorWatcher.RealtimeDataUpdated += BuildRegionMap;

		// 時刻ジャンプ(スリープ復帰など)時のリセット
		KyoshinMonitorWatcher.TimeJumpDetected += OnTimeJumpDetected;

		TimerService.StartMainTimer();
		AxisInformationProvider.Initialize();
		BosaiNetworkInformationProvider.Initialize();
	}

	private void OnTimeJumpDetected(TimeSpan jump)
	{
		Logger.LogWarning("時刻ジャンプによる強震モニタ履歴のリセットを実行します: {TotalSeconds:F1}秒", jump.TotalSeconds);
		EventStateTracker.Clear();
		KyoshinEvents = [];
		ShakeDetectedRegions = [];
	}

	private void BuildRegionMap((DateTime time, RealtimeObservationPoint[] data, KyoshinEvent[] events) e)
	{
		if (e.data == null || e.data.Length == 0)
			return;

		// 1回だけ実行
		KyoshinMonitorWatcher.RealtimeDataUpdated -= BuildRegionMap;

		// 全観測点から Region → SubRegion のマッピングを構築
		foreach (var point in e.data)
		{
			if (!RegionSubRegionMap.TryGetValue(point.Region, out var subRegions))
			{
				subRegions = [];
				RegionSubRegionMap[point.Region] = subRegions;
			}
			subRegions.Add(point.SubRegion);
		}

		Logger.LogDebug("地域マッピングを構築しました: {Count} 地域", RegionSubRegionMap.Count);
	}

	public void Stop()
		=> IsRunning = false;

	private void AxisMessageReceived(AxisWebSocketMessage message)
	{
		try
		{
			if (message.Channel != "eew")
				return;

			Logger.LogDebug("AXIS のEEWを受信しました: {Payload}", JsonSerializer.Serialize(message));

			AxisEewReceiver.Receive(message.Message.Deserialize<EewMessage>());
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "AXISのEEWメッセージ処理中にエラーが発生しました");
		}
	}

	private void BosaiNetworkDataReceived(BosaiNetworkDataFrame frame)
	{
		try
		{
			if (!frame.Channel.StartsWith("telegram.eew.", StringComparison.Ordinal))
				return;

			BosaiNetworkEewReceiver.Receive(frame);
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork のEEWメッセージ処理中にエラーが発生しました");
		}
	}
}
