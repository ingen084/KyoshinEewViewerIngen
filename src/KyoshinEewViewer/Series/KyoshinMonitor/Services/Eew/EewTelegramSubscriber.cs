using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using KyoshinEewViewer.Core;
using KyoshinEewViewer.JmaXmlParser;
using KyoshinEewViewer.Series.KyoshinMonitor.Models;
using KyoshinEewViewer.Services;
using KyoshinMonitorLib;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace KyoshinEewViewer.Series.KyoshinMonitor.Services.Eew;
public partial class EewTelegramSubscriber : ObservableObject
{
	private ILogger Logger { get; }
	private EewController EewController { get; }
	private TimerService Timer { get; }

	[ObservableProperty]
	public partial bool Enabled { get; set; }

	[ObservableProperty]
	public partial bool WarningOnlyEnabled { get; set; }

	[ObservableProperty]
	public partial bool IsDisconnected { get; set; } = true;

	public EewTelegramSubscriber(ILogger<EewTelegramSubscriber> logger, EewController eewControlService, TelegramProvideService telegramProvider, TimerService timer)
	{
		Logger = logger;
		EewController = eewControlService;
		Timer = timer;

		telegramProvider.Subscribe(
			InformationCategory.EewForecast,
			(s, t) =>
			{
				// 有効になった
				Enabled = true;
				IsDisconnected = false;
				return Task.CompletedTask;
			},
			async t =>
			{
				var sw = Stopwatch.StartNew();
				// 受信した
				try
				{
					await using var stream = await t.GetBodyAsync();
					var report = JmaXml.Read<EewForecastView>(stream);

					// サポート外であれば見なかったことにする
					if (report.Control.Title == "緊急地震速報配信テスト")
					{
						Logger.LogInformation("dmdataから緊急地震速報のテスト電文を受信しました: {EventId} / {EditorialOffice}", report.Head.EventId, report.Control.EditorialOffice);
						return;
					}

					// 試験は扱わない
					if (report.Control.Status is not ("通常" or "訓練"))
						return;
					var isTraining = report.Control.Status == "訓練";

					// 今のところ予報電文のみ対応
					if (report.Control.Title != "緊急地震速報（地震動予報）")
					{
						if (report.Control.Title != "緊急地震速報（予報）")
							Logger.LogWarning("dmdataからEEW予報以外の電文を受信しました: {Title}", report.Control.Title);
						return;
					}

					// 取消報
					if (report.Head.InfoType == "取消")
					{
						Logger.LogInformation("dmdataからEEW取消報を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);
						EewController.Cancelled(Models.Eew.GetKey(report.Head.EventId, isTraining), Timer.CurrentTime);
						return;
					}
					Logger.LogInformation("dmdataからEEWを受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);

					var eew = EewJmaXmlConverter.CreateForecastEew(report, EewSource.Dmdata, "DM-D.S.S", isTraining, Timer.CurrentTime);
					EewController.Update(eew, t.ArrivalTime);
				}
				catch (Exception ex)
				{
					Logger.LogError(ex, "EEW電文処理中に例外が発生しました");
				}
				finally
				{
					Logger.LogDebug("dmdataEEW 処理時間: {TotalMilliseconds:0.000}ms", sw.Elapsed.TotalMilliseconds);
				}
			},
			s =>
			{
				// 死んだ
				Enabled = !s.isAllFailed;
				IsDisconnected = s.isRestorable;
			});
		telegramProvider.Subscribe(
			InformationCategory.EewWarning,
			(s, t) =>
			{
				WarningOnlyEnabled = !Enabled;
				// 予報を受信している場合、切断の表示は予報の受信状態に合わせる
				if (!Enabled)
					IsDisconnected = false;
				return Task.CompletedTask;
			},
			async t =>
			{
				var sw = Stopwatch.StartNew();
				// 受信した
				try
				{
					await using var stream = await t.GetBodyAsync();
					var report = JmaXml.Read<EewWarningView>(stream);

					// 試験は扱わない
					if (report.Control.Status is not ("通常" or "訓練"))
						return;
					var isTraining = report.Control.Status == "訓練";

					// 今のところ予報電文のみ対応
					if (report.Control.Title != "緊急地震速報（警報）")
					{
						Logger.LogWarning("dmdataからEEW警報以外の電文を受信しました: {Title}", report.Control.Title);
						return;
					}

					// 取消報
					if (report.Head.InfoType == "取消")
					{
						Logger.LogInformation("dmdataからEEW警報の取消報を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);
						EewController.WarningCancelled(Models.Eew.GetKey(report.Head.EventId, isTraining), Timer.CurrentTime);
						return;
					}
					Logger.LogInformation("dmdataからEEW警報を受信しました: {EventId} ({Status})", report.Head.EventId, report.Control.Status);

					var eew = EewJmaXmlConverter.CreateWarningEew(report, EewSource.Dmdata, "DM-D.S.S", isTraining, Timer.CurrentTime);
					EewController.UpdateWarning(eew, t.ArrivalTime);
				}
				catch (Exception ex)
				{
					Logger.LogError(ex, "EEW警報電文処理中に例外が発生しました");
				}
				finally
				{
					Logger.LogDebug("dmdataEEW 処理時間: {TotalMilliseconds:0.000}ms", sw.Elapsed.TotalMilliseconds);
				}
			},
			s =>
			{
				// 死んだ
				WarningOnlyEnabled = !s.isAllFailed && !Enabled;
				// 警報を契約していない場合なども、予報の切断の表示を上書きしない
				if (!Enabled)
					IsDisconnected = s.isRestorable;
			});

		if (Design.IsDesignMode)
			Enabled = true;
	}
}
