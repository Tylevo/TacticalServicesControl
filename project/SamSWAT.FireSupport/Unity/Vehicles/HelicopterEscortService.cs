using EFT.Communications;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using System;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// A solo or player-hosted pickup runs locally. A dedicated pickup uses
/// the same approval, hoist and refund path as a regular Fika extraction.
/// </summary>
public sealed class HelicopterEscortService(
	FireSupportSpotter spotter,
	int maxRequests) : HelicopterDispatchService(spotter, maxRequests)
{
	public override ESupportType SupportType => ESupportType.Escort;

	protected override bool SendOverFikaNetwork => FireSupportServerConfigClient.IsFikaClientHostAuthorityActive;

	// Checked before the player marks the pickup point and pays.
	protected override bool CanStartPlanning()
	{
		if (FireSupportServerConfigClient.IsFikaClientHostAuthorityActive && !DedicatedServices.CoveredPickup)
		{
			NotifyNotStarted(EscortServiceMessages.HostOnly, null, authorizationReturned: false);
			return false;
		}

		if (!EscortBridge.TryCheckReady(out string readyReason, out string readyDetail))
		{
			NotifyNotStarted(readyReason, readyDetail, authorizationReturned: false);
			return false;
		}

		return true;
	}

	protected override void PlayRequestAcknowledgement()
	{
		FireSupportAudio.Instance.PlayVoiceover(
			EVoiceoverType.StationExtractionRequest);
	}

	protected override void OnDispatchAccepted()
	{
		NotificationManager.DisplayMessageNotification(
			"TSC: Covered extraction confirmed. The HH-60 door gunners cover the approach and the pickup.",
			ENotificationDurationType.Long,
			ENotificationIconType.Default,
			null);
	}

	protected override void OnDispatchFailed(FireSupportNetworkRequestResult result)
	{
		if (result.State == FireSupportNetworkRequestState.Cancelled)
		{
			return;
		}

		NotifyNotStarted(EscortServiceMessages.Failed, null, authorizationReturned: true);
	}

	private static void NotifyNotStarted(string reason, string detail, bool authorizationReturned)
	{
		try
		{
			string text = $"TSC: {EscortServiceMessages.DescribeFailure(reason, detail)}";
			if (authorizationReturned)
			{
				text += " Your authorization was returned.";
			}

			NotificationManager.DisplayWarningNotification(text, ENotificationDurationType.Long);
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"Covered extraction notice failed. {ex.Message}");
		}
	}
}
