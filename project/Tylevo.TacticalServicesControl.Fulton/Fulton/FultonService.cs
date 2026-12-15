using Comfort.Common;
using Cysharp.Threading.Tasks;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using EFT.Communications;
using SamSWAT.FireSupport.ArysReloaded.Utils;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// Only the host can order a flight. Other players join that pickup at the kit.
/// </summary>
public static class FultonAvailability
{
	public static bool IsFikaClient => FireSupportExtraction.IsRaidHostedElsewhere;

	public static string RestrictionReason => !FultonBridge.IsReady
		? FultonAddonMessages.GetStatusRestriction(FultonBridge.Status)
		: IsFikaClient && !DedicatedServices.CanOrder
		? "Only the raid host can call Fulton. Join a shared pickup at the harness case."
		: string.Empty;

	public const string RestrictionStatus = "RAID HOST ONLY";
}

/// <summary>Ends the raid as survived: through Fika's extract in a Fika raid, else by a session stop.</summary>
internal static class FultonExtraction
{
	public const string ExitName = "Fulton Skyhook";

	/// <summary>True when the last extraction went through Fika's extract.</summary>
	public static bool LastViaFika { get; private set; }

	public static bool TryExtract(Player player)
	{
		LastViaFika = false;
		GameWorld world = Singleton<GameWorld>.Instance;
		if (player == null || !player.IsYourPlayer || world == null || !world.IsMainPlayerAlive() ||
		    !player.HealthController.IsAlive)
		{
			FireSupportPlugin.LogSource.LogWarning("TSC Fulton extraction refused: player missing or not alive.");
			return false;
		}

		if (FultonAvailability.IsFikaClient && !DedicatedServices.IsCaller)
		{
			FireSupportPlugin.LogSource.LogWarning("TSC Fulton extraction refused: this PC is a Fika client.");
			return false;
		}

		// In a Fika raid that this PC hosts, Fika's extract keeps the session alive for the other players.
		var route = FireSupportExtraction.TryOverrideExtract(player, ExitName);
		if (route == ExtractionRoute.Fika)
		{
			LastViaFika = true;
			FireSupportPlugin.LogSource.LogInfo("TSC Fulton extraction: routed through Fika extract.");
			return true;
		}

		if (DedicatedServices.IsCaller) return false;
		if (route == ExtractionRoute.Solo && Singleton<AbstractGame>.Instance is ISessionStopper sessionStopper)
		{
			FireSupportPlugin.LogSource.LogInfo("TSC Fulton extraction: stopping session as Survived.");
			sessionStopper.StopSession(player.ProfileId, ExitStatus.Survived, ExitName);
			return true;
		}

		FireSupportPlugin.LogSource.LogWarning("TSC Fulton extraction refused: no confirmed extraction route for this game mode.");
		return false;
	}
}

/// <summary>
/// Fulton Skyhook support service. Validates the pickup site before any
/// money moves, reserves the authorization through the existing server
/// payment flow, commits it at the catch and refunds it for every pre-catch
/// failure. One pickup at a time.
/// </summary>
public sealed class FultonService : FireSupportService
{
	public FultonService(int maxRequests)
		: base(maxRequests)
	{
		if (!FultonAvailability.IsFikaClient)
		{
			// Decode the props and texture sets while the raid loads, not at the first deployment.
			FultonPropLibrary.Preload();
		}
	}

	public override ESupportType SupportType => ESupportType.Fulton;

	/// <summary>
	/// The airdropped kit for a confirmed site, or null to set the kit down beside the player
	/// (setting off, or no landing spot, drop run, turn or fall that is clear).
	/// </summary>
	internal static FultonDropPlan PlanAirdrop(FultonSite site, FultonFlightPlan plan)
	{
		if (!(FultonSettings.AirdropKit?.Value ?? true))
		{
			return null;
		}

		try
		{
			if (FultonSiteValidator.TryPlanDrop(site, plan, out FultonDropPlan drop, out string detail))
			{
				return drop;
			}

			FireSupportPlugin.LogSource.LogInfo($"TSC Fulton airdrop not possible here ({detail}); the kit is set down beside the player.");
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource.LogWarning($"TSC Fulton airdrop planning failed; the kit is set down beside the player. {ex.Message}");
		}

		return null;
	}

	/// <summary>
	/// Settles and cleans up everything Fulton holds as the raid ends (the GameWorld.Dispose prefix calls this
	/// first of TSC's teardown): each step on its own, so one that fails cannot keep the next, or the rest of
	/// TSC's teardown, from handing back what it holds.
	/// </summary>
	public static void ResetForRaidBoundary(string reason)
	{
		TeardownStep("the pickup", () =>
		{
			FultonSequence active = FultonSequence.Active;
			if (active != null)
			{
				active.AbortForTeardown(reason);
			}
		});

		TeardownStep("shared pickup", () => FultonGuest.Current?.Dispose());
#if TSC_PRIVATE_FILMING
		TeardownStep("the pose lab", () => FultonPoseLab.StopForTeardown(reason));
		TeardownStep("the follow camera", () => FultonFollowCamera.StopForTeardown(reason));
		TeardownStep("the aircraft camera", () => FultonAircraftCamera.StopForTeardown(reason));
#endif
		// Nothing may keep posing (or drawing) a body the raid is taking away.
		TeardownStep("the body on the line", () => FultonDangleRig.Current?.Stop(reason));
		TeardownStep("player control", FultonPlayerControl.Reset);
		// The A-10 bundle these came from is unloaded with the raid.
		TeardownStep("the A-10's effects", FultonA10Assets.Reset);
		TeardownStep("sounds", FultonSounds.Release);
	}

	private static void TeardownStep(string what, Action step)
	{
		try
		{
			step();
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton teardown: {what} failed: {ex.Message}");
		}
	}

	public override async UniTaskVoid PlanRequest(CancellationToken cancellationToken, bool requirePrepaidAuthorization)
	{
		string restriction = FultonAvailability.RestrictionReason;
		if (!string.IsNullOrEmpty(restriction))
		{
			Warn(restriction);
			return;
		}

		if (FultonSequence.AnyInProgress)
		{
			Warn("A Fulton pickup is already in progress.");
			return;
		}

#if TSC_PRIVATE_FILMING
		if (FultonPoseLab.IsActive)
		{
			Warn(FultonPoseLab.BusyMessage);
			return;
		}
#endif

		Player player = Singleton<GameWorld>.Instance?.MainPlayer;
		if (player == null || !player.HealthController.IsAlive)
		{
			return;
		}

		FultonFlightPlan plan = FultonSettings.CapturePlan();
		FultonSiteResult site = FultonSiteValidator.Evaluate(player, plan);
		if (!site.Ok)
		{
			FireSupportPlugin.LogSource.LogInfo($"TSC Fulton site rejected before payment: {site.Rejection} ({site.Detail}).");
			PlayVoiceover(EVoiceoverType.StationDoesNotHear);
			Warn(site.PlayerMessage);
			return;
		}

		if (!FultonSiteValidator.HasKitSpace(site.Site, site.Plan ?? plan))
		{
			FireSupportPlugin.LogSource.LogInfo("TSC Fulton rejected before payment: no room for the harness case.");
			Warn(FultonSiteValidator.CaseSpaceMessage);
			return;
		}

		// Block re-entry while the payment round-trip is in flight.
		requestAvailable = false;
		FireSupportAuthorizationUse authorizationUse;
		try
		{
			authorizationUse = await FireSupportPayment.TryPayForDeploymentAsync(SupportType, requirePrepaidAuthorization);
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource.LogError($"TSC Fulton payment failed: {ex}");
			requestAvailable = true;
			return;
		}

		if (!authorizationUse.Ok)
		{
			requestAvailable = true;
			return;
		}

		bool consumedBaseRequest = authorizationUse.ConsumesBaseRequest;
		if (consumedBaseRequest)
		{
			availableRequests--;
		}

		FultonSequence sequence = null;
		int reserved = 0;
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			FireSupportController controller = FireSupportController.Instance;
			if (controller == null)
			{
				throw new InvalidOperationException("Fire support controller was unavailable after payment.");
			}

#if TSC_PRIVATE_FILMING
			if (FultonPoseLab.IsActive)
			{
				// The pose lab was started while the payment was in flight: no pickup, nothing charged.
				Warn(FultonPoseLab.BusyMessage);
				await RestoreFailedRequest(authorizationUse, consumedBaseRequest, "PoseLabRunning");
				return;
			}
#endif

			if (FultonAvailability.IsFikaClient)
			{
				var reserve = DedicatedServices.Reserve;
				if (reserve == null || (reserved = await reserve(string.Empty, cancellationToken)) <= 0)
				{
					Warn("Fulton unavailable. The host could not reserve a pickup.");
					await RestoreFailedRequest(authorizationUse, consumedBaseRequest, "DedicatedPickupUnavailable");
					return;
				}
				cancellationToken.ThrowIfCancellationRequested();
			}

			// The payment await may have taken a moment; the player may have moved.
			player = Singleton<GameWorld>.Instance?.MainPlayer;
			FultonSiteResult confirmed = FultonSiteValidator.Evaluate(player, plan);
			if (!confirmed.Ok || !FultonSiteValidator.HasKitSpace(confirmed.Site, confirmed.Plan ?? plan))
			{
				FireSupportPlugin.LogSource.LogInfo(confirmed.Ok
					? "TSC Fulton site changed during payment: no room for the harness case."
					: $"TSC Fulton site changed during payment: {confirmed.Rejection} ({confirmed.Detail}).");
				Warn(confirmed.Ok ? FultonSiteValidator.CaseSpaceMessage : confirmed.PlayerMessage);
				await RestoreFailedRequest(authorizationUse, consumedBaseRequest, "SiteChangedDuringPayment");
				return;
			}

			controller.CanCallSupport(false);
			PlayVoiceover(EVoiceoverType.StationExtractionRequest);
			// In wind the site was cleared for a leaning line: fly that plan.
			plan = confirmed.Plan ?? plan;
			sequence = FultonSequence.Begin(player, confirmed.Site, plan, new FultonSequenceOptions(
				developerRun: false,
				lowerInsteadOfExtract: false,
				extractionEndpoint: FultonExtraction.TryExtract,
				drop: PlanAirdrop(confirmed.Site, plan),
				// The reserved authorization must still be pending at the catch, a go-around's included.
				preCatchBudgetSeconds: FultonTimingPolicy.MaxPreCatchSeconds - FultonDropPlanner.PreCatchMarginSeconds));
			if (reserved > 0)
			{
				int stream = reserved;
				sequence.Settled += (_, _, _) => DedicatedServices.Release?.Invoke(stream);
				reserved = 0;
			}
			sequence.Caught += _ => FireSupportPayment.CommitConsumedAuthorization(authorizationUse);
			sequence.Settled += (_, outcome, settlement) =>
				OnSettled(outcome, settlement, authorizationUse, consumedBaseRequest, cancellationToken).Forget();
			// Extraction was called but the raid kept running: the player was lowered,
			// so the station gets the same cooldown as any other completed request.
			sequence.LandedAfterExtraction += _ => StartCompletedCooldown(cancellationToken);
			cancellationToken.Register(() =>
			{
				FultonSequence active = FultonSequence.Active;
				if (active != null)
				{
					active.AbortForTeardown("support controller destroyed");
				}
			});
			sequence.Launch();
		}
		catch (Exception ex)
		{
			if (ex is not OperationCanceledException)
			{
				FireSupportPlugin.LogSource.LogError($"TSC Fulton could not start: {ex}");
			}

			if (sequence != null)
			{
				// Settled(InitializationFailed) refunds through OnSettled.
				sequence.AbortInitialization(ex.Message);
			}
			else
			{
				await RestoreFailedRequest(authorizationUse, consumedBaseRequest, "InitializationFailed");
			}
		}
		finally
		{
			if (reserved > 0) DedicatedServices.Release?.Invoke(reserved);
		}
	}

	private async UniTaskVoid OnSettled(
		FultonOutcome outcome,
		FultonSettlement settlement,
		FireSupportAuthorizationUse authorizationUse,
		bool consumedBaseRequest,
		CancellationToken cancellationToken)
	{
		try
		{
			if (settlement == FultonSettlement.Refund)
			{
				await RestoreFailedRequest(authorizationUse, consumedBaseRequest, outcome.ToString());
				return;
			}

			// Committed at the catch. A recovered (not extracted) player gets the
			// normal station cooldown before another request.
			if (outcome == FultonOutcome.Recovered)
			{
				StartCompletedCooldown(cancellationToken);
			}
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource.LogError($"TSC Fulton settlement failed: {ex}");
		}
	}

	private void StartCompletedCooldown(CancellationToken cancellationToken)
	{
		FireSupportController controller = FireSupportController.Instance;
		if (controller != null && !cancellationToken.IsCancellationRequested)
		{
			controller.StartCooldown(FireSupportTuningSettings.GetRequestCooldown(), cancellationToken,
				() => requestAvailable = true).Forget();
		}
	}

	private async UniTask RestoreFailedRequest(
		FireSupportAuthorizationUse authorizationUse,
		bool consumedBaseRequest,
		string reason)
	{
		try
		{
			await FireSupportPayment.RefundConsumedAuthorizationAsync(authorizationUse);
		}
		finally
		{
			if (consumedBaseRequest)
			{
				availableRequests++;
			}

			requestAvailable = true;
			FireSupportController.Instance?.CanCallSupport(true);
			FireSupportPlugin.LogSource.LogInfo(
				$"TSC Fulton request restored: reason={reason}, requestId={authorizationUse?.RequestId}.");
		}
	}

	private static void PlayVoiceover(EVoiceoverType voiceover)
	{
		try
		{
			FireSupportAudio.Instance?.PlayVoiceover(voiceover);
		}
		catch (Exception)
		{
		}
	}

	private static void Warn(string message)
	{
		try
		{
			NotificationManager.DisplayWarningNotification(message, ENotificationDurationType.Default);
		}
		catch (Exception)
		{
		}
	}
}
