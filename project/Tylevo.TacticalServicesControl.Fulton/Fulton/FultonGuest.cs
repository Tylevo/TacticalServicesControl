using Comfort.Common;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using System;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The local player must use each prompt. Network replies only acknowledge
// requests from this client. They never force an uninvolved player into a ride.
internal sealed class FultonGuest : IDisposable
{
	internal static FultonGuest Current { get; private set; }
	private readonly Player _player;
	private readonly string _id;
	private readonly int _stream;
	private readonly FultonKitProp _kit;
	private readonly FultonPlayerCarrier _carrier = new();
	private FultonKitProp _props;
	private FultonDangleRig _rig;
	private FultonDanglePlan _posePlan;
	private FultonRideEffects _ride;
	private bool _snatched, _cosmeticWarning;
	private FultonSuitUp _motion;
	private FultonHarnessProp _vest;
	private FultonTether _lead;
	private FultonSceneFrame _frame;
	private FultonKitAction _offer, _waiting, _doing;
	private int _slot = -1;
	private float _deadline;
	private bool _dressed, _clipped, _aboard, _lifting, _finished, _usedLauncher;
	private Vector3 _return, _start;
	private FultonTeam Team => _frame.Team;
	private bool _caseConfirmed;
	private bool _fitNotice, _fitClosing, _tooLate, _clipClosing;
	private bool _returnNotice, _boardNotice;
	private float _tryBoardAt;
	private string _boardReason;
	private float _nextRefresh;

	internal FultonGuest(Player player, FultonKitProp kit, FultonSceneFrame frame)
	{
		_player = player;
		_id = player.ProfileId;
		_kit = kit;
		_stream = frame.Stream;
		_frame = frame;
		Current = this;
	}

	private bool Alive => _player != null && _player.IsYourPlayer && _player.HealthController?.IsAlive == true;
	private bool Near(Vector3 p)
	{
		Vector3 d = _player.Position - p;
		return FultonInteractionPolicy.InReach(d.x * d.x + d.z * d.z, d.y);
	}

	internal FultonKitAction OfferedAction(Player player)
	{
		if (_finished || !ReferenceEquals(player, _player) || !Alive || _motion != null ||
		    _aboard || _waiting != FultonKitAction.None || _carrier.IsAcquired || FultonPlayerControl.IsActive ||
		    HoistBodyRig.Current?.IsRunning == true || _kit?.HarnessCase == null || _kit.Root == null ||
		    !FultonAvailability.IsFikaClient || FultonRequests.Send == null || Team == null || Team.Success || Team.Towing)
			return FultonKitAction.None;
		if (Team.Launch && !_usedLauncher && Near(_kit.Position) &&
		    CanApproach(FultonKitAction.Launch, -1)) return FultonKitAction.Launch;
		if (Team.Fit && _slot < 0 && Team.Find(_id) < 0 && Near(_kit.HarnessCase.Position) &&
		    CanApproach(FultonKitAction.Fit, Array.IndexOf(Team.State, FultonSeat.Empty))) return FultonKitAction.Fit;
		if (Team.Clip && _slot >= 0 && Team.Members[_slot] == _id && Team.State[_slot] == FultonSeat.Worn &&
		    _dressed && !_clipped && Near(_kit.Position) && CanApproach(FultonKitAction.Clip, _slot)) return FultonKitAction.Clip;
		return FultonKitAction.None;
	}

	private bool CanApproach(FultonKitAction action, int seat)
	{
		if (action == FultonKitAction.Launch) return FultonApproach.CanOffer(_player, _kit, action);
		if (seat < 0 || seat >= FultonTeam.Spares) return false;
		if (action == FultonKitAction.Fit) return FultonApproach.CanOffer(_player, _kit, action, seat);
		for (int bay = 0; bay < FultonTeam.Spares; bay++)
			if ((bay == seat || Team.State[bay] == FultonSeat.Empty) &&
				FultonApproach.CanOffer(_player, _kit, action, side: bay)) return true;
		return false;
	}

	internal void Interact(Player player, FultonKitAction action)
	{
		if (action == FultonKitAction.None || action != OfferedAction(player)) return;
		string busy = FultonSuitUp.Busy(player);
		if (busy != null) { FultonSequence.Warn("Fulton unavailable. " + busy); return; }
		if (action == FultonKitAction.Launch &&
		    (!FultonSuitUp.TryPlace(_kit, player, out var spot, out _, out _) ||
		     !FultonApproach.Close(player, spot) ||
		     !FultonSiteValidator.IsAttachSlideClear(player.Position, spot, out _)))
		{
			FultonSequence.Warn("Move closer to the Fulton launch handle.");
			return;
		}
		_waiting = action;
		_deadline = Time.unscaledTime + 2.5f;
		Request(action == FultonKitAction.Launch ? FultonAsk.Launch : action == FultonKitAction.Fit ? FultonAsk.Fit : FultonAsk.Clip);
		Refresh();
	}

	private void Request(FultonAsk action)
	{
		FultonRequests.Send?.Invoke(new FultonRequest { Stream = _stream, Player = _id, Action = action });
	}

	private void Refresh()
	{
		var next = OfferedAction(_player);
		// A menu or free camera can consume the first interaction refresh.
		if (_offer == next && (next == FultonKitAction.None || Time.unscaledTime < _nextRefresh)) return;
		if (_offer != next)
			FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton prompt {next} at {_frame.Clock:0.0}s.");
		_nextRefresh = Time.unscaledTime + .5f;
		_offer = next;
		try { _player?.SearchForInteractions(); }
		catch (Exception e) { FireSupportPlugin.LogSource?.LogWarning($"TSC shared kit prompt: {e.Message}"); }
	}

	internal void Tick(FultonSceneFrame frame)
	{
		if (_finished) return;
		_frame = frame;
		if (!Alive || Team == null || frame.Stream != _stream || !FultonAvailability.IsFikaClient)
		{
			Dispose();
			return;
		}
		// Confirm only after the case and the local interaction handler both exist.
		// No selection, pose change or seat reservation is implied by this message.
		if (!_caseConfirmed && FultonRequests.Send != null && _kit.HarnessCase != null)
		{
			_caseConfirmed = true;
			try { Request(FultonAsk.CaseReady); }
			catch (Exception ex) { FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton case confirmation failed: {ex.Message}"); }
		}
		int seat = Team.Find(_id);
		if (_slot >= 0 && seat != _slot)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC shared Fulton seat {_slot + 1} no longer assigned at {frame.Clock:F2}s (tau={Team.Tau:F2}s).");
			FultonSequence.Warn("Fulton harness released. Stay close to the pickup.");
			Stop(false);
			return;
		}
		var state = seat >= 0 ? Team.State[seat] : FultonSeat.Empty;
		if (_waiting != FultonKitAction.None)
		{
			bool accepted = _waiting switch
			{
				FultonKitAction.Launch => Team.Launcher == _id && !_usedLauncher,
				FultonKitAction.Fit => state == FultonSeat.Fitting,
				FultonKitAction.Clip => state == FultonSeat.Clipping,
				_ => false
			};
			if (accepted)
			{
				var action = _waiting;
				_waiting = FultonKitAction.None;
				if (action == FultonKitAction.Launch) _usedLauncher = true;
				else _slot = seat;
				if (!Start(action))
				{
					if (_carrier.IsAcquired) _carrier.Release(restoreHands: Alive);
					if (action == FultonKitAction.Clip && _dressed)
					{
						Request(FultonAsk.RetryClip);
						if (!_clipWarning) FultonSequence.Warn("Harness still on. Move beside the canister and try clipping in again.");
					}
					else
					{
						if (seat >= 0) Request(FultonAsk.Leave);
						ClearKit();
						_slot = -1;
						_clipped = _dressed = false;
					}
				}
			}
			else if (Time.unscaledTime > _deadline)
			{
				if (_waiting == FultonKitAction.Clip) Request(FultonAsk.RetryClip);
				else if (_waiting == FultonKitAction.Fit) Request(FultonAsk.Leave);
				_waiting = FultonKitAction.None;
				FultonSequence.Warn("Fulton kit unavailable. Check the time and move closer.");
			}
		}
		if (_motion != null)
		{
			_motion.Tick(frame.Clock, Team.Brace);
			if (_motion.HandedBack) FinishMotion();
			if (_finished) return;
		}
		if (_dressed) _vest?.Rescue?.Update();
		if (_slot >= 0 && state == FultonSeat.Riding && _clipped) Ride();
		else if (Team.Towing || Team.Success)
		{
			if (_clipped) Missed($"seat was {state} at pickup");
			else Stop(false);
			return;
		}
		else if (_clipped && state == FultonSeat.Hooked && !InRange() && !_returnNotice)
		{
			_returnNotice = true;
			FultonSequence.Warn("Still clipped in. Return to the canister before pickup.");
		}
		if (!_finished && _motion == null && _waiting == FultonKitAction.None && !_aboard)
			UpdateDeadline(state);
		Refresh();
	}

	private void UpdateDeadline(FultonSeat state)
	{
		float left = Team.Brace - _frame.Clock;
		if (left <= 0f || _kit?.HarnessCase == null || _kit.Root == null) return;
		if (state == FultonSeat.Worn && _dressed && !_clipped && !_clipClosing && Near(_kit.Position) &&
		    left <= FultonInteractionPolicy.GuestClipLead + 7f)
		{
			_clipClosing = true;
			FultonSequence.Warn(Team.Clip ? "Clip in at the canister now. The aircraft is approaching." : "Too late to clip in on this pass.");
			return;
		}
		if (_slot >= 0 || _dressed || state != FultonSeat.Empty || !_frame.Has(FultonView.Fired) ||
		    Array.IndexOf(Team.State, FultonSeat.Empty) < 0 || !Near(_kit.HarnessCase.Position)) return;
		float untilClose = left - FultonInteractionPolicy.GuestFitLead;
		if (Team.Fit && untilClose > 8f)
		{
			if (!_fitNotice) FultonSequence.Notify("Face a spare harness at arm's length. Step along the case until the prompt appears.");
			_fitNotice = true;
			_fitClosing = _tooLate = false;
		}
		else if (Team.Fit && !_fitClosing)
		{
			_fitClosing = true;
			FultonSequence.Warn("Put on a harness now. The fitting window is closing.");
		}
		else if (!Team.Fit && untilClose <= 1.6f && !_tooLate)
		{
			_tooLate = true;
			FultonSequence.Warn("Too late to fit a new harness on this pass.");
			FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton: near case after cutoff, {left:0.0}s to brace.");
		}
	}

	// The first-person rig has written its chest and clip for this sample in the late pose pass.
	internal void Draw(FultonSceneFrame frame, FultonTether rope, float dt)
	{
		if (_finished) return;
		try { _ride?.Tick(dt); }
		catch (Exception ex)
		{
			if (!_cosmeticWarning) FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton passenger effect skipped: {ex.Message}");
			_cosmeticWarning = true;
		}
		if (!_clipped || _vest == null) return;
		_lead ??= new FultonTether();
		var top = FultonTeammates.Junction(frame, _kit, rope, _slot);
		_vest.AimClip(top);
		_lead.Draw(_vest.LineAttach, top, _snatched ? .008f : .09f, Vector3.zero, dt);
	}

	private bool _clipWarning;

	private bool ChooseClipSide(Vector3 origin, out Vector3 spot, out Quaternion facing)
	{
		spot = default;
		facing = Quaternion.identity;
		int best = -1;
		float cost = float.PositiveInfinity;
		for (int bay = 0; bay < FultonTeam.Spares; bay++)
		{
			bool used = Team.State[bay] != FultonSeat.Empty;
			if (used && bay != _slot) continue;
			if (!FultonApproach.CanOffer(_player, _kit, FultonKitAction.Clip, side: bay)) continue;
			var turn = FultonApproach.Orientation(_kit, bay);
			_props.Place(origin, turn);
			if (!FultonSuitUp.TryPlace(_props, _player, out var at, out var look, out _)) continue;
			var delta = _player.Position - at;
			float score = FultonInteractionPolicy.ClipApproachCost(bay, _slot, used,
				Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z), delta.y);
			if (score >= cost || !FultonSiteValidator.IsAttachSlideClear(_player.Position, at, out _)) continue;
			best = bay;
			spot = at;
			facing = look;
			cost = score;
		}
		if (best < 0) return false;
		_props.Place(origin, FultonApproach.Orientation(_kit, best));
		FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton clip: seat {_slot + 1}, side {best + 1}, reach {Vector3.Distance(_player.Position, spot):F2}m.");
		return true;
	}

	private bool Start(FultonKitAction action)
	{
		_clipWarning = false;
		bool fit = action == FultonKitAction.Fit;
		bool pull = action == FultonKitAction.Launch;
		// A different bay may have been assigned, or the player may have
		// moved while waiting for the host. Never chase an old prompt.
		if (!CanApproach(action, _slot))
		{
			_clipWarning = true;
			FultonSequence.Warn(fit ? "Face the available harness and press F again." :
				(pull ? "You moved away from the launch handle." : "Face a free side of the canister and press F again."));
			return false;
		}
		if (FultonSuitUp.Busy(_player) != null || FultonPlayerControl.IsActive ||
		    HoistBodyRig.Current?.IsRunning == true || !Near(fit ? _kit.HarnessCase.Position : _kit.Position)) return false;

		// Reuse the first-person take without consuming the caller's clip,
		// duplicating the visible kit, or running another flight planner.
		if (_rig == null)
		{
			var site = new FultonSite(U(Team.Site), Team.Heading, (FultonAirframeKind)_frame.Kind);
			var plan = FultonDangle.Plan(FultonSettings.CapturePlan(), site.Airframe, System.Numerics.Vector3.Zero,
				-System.Numerics.Vector3.UnitZ);
			_posePlan = plan;
			_rig = FultonDangleRig.Create(_player, plan, site, null);
		}
		if (_rig == null) return false;
		var turn = _kit.Root.transform.rotation;
		var origin = FultonApproach.Origin(_kit, fit ? _slot : -1);
		if (_props == null)
		{
			_props = new FultonKitProp(origin, turn) { HarnessCase = _kit.HarnessCase };
			_props.SetVisible(false);
		}
		_props.Place(origin, turn);
		Vector3 spot;
		Quaternion facing;
		string why;
		if (!fit && !pull)
		{
			if (!ChooseClipSide(origin, out spot, out facing))
			{
				_clipWarning = true;
				FultonSequence.Warn("Harness still on. Move closer to a free side of the canister and press F.");
				return false;
			}
		}
		else if (!FultonSuitUp.TryPlace(_props, _player, out spot, out facing, out why) ||
		    !FultonApproach.Close(_player, spot) ||
		    !FultonSiteValidator.IsAttachSlideClear(_player.Position, spot, out why))
		{
			FultonSequence.Warn("Move beside the Fulton kit. " + (why ?? "Stand nearer to the open side."));
			return false;
		}
		if (fit)
		{
			_vest = FultonHarnessProp.Create();
			if (_vest == null) return false;
			_vest.Case = _kit.HarnessCase;
			_vest.Wear(_player.PlayerBones.Spine3.Original, false);
			_vest.Fit(_player);
			FultonDonning.PackedPlacement(_vest.Fitted, out var p, out var q);
			_vest.Pack(_kit.HarnessCase.Tray, U(p), new Quaternion(q.X,q.Y,q.Z,q.W), FultonDonning.PackedPose);
			_vest.SetVisible(true);
		}
		int clip = !pull && !fit ? _props.SpotClip(spot) : -1;
		if (!pull && !fit && (clip < 0 || _vest == null || !_dressed)) return false;
		_motion = pull
			? FultonSuitUp.StartPull(_player, _carrier, _rig, null, _kit, spot, facing, U(Team.Site), _frame.Clock, out why)
			: FultonSuitUp.Start(_player, _carrier, _rig, _vest, _props, spot, facing, U(Team.Site), _frame.Clock, out why, clip);
		if (_motion == null) { _clipWarning = true; FultonSequence.Warn("Fulton unavailable. " + why); return false; }
		_doing = action;
		FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton {action} started in slot {_slot + 1}.");
		return true;
	}

	private void FinishMotion()
	{
		bool clipped = _motion.ClippedIn;
		_motion.EndForBrace();
		_motion = null;
		if (_doing == FultonKitAction.Fit)
		{
			if (_vest == null || !_vest.IsOn(_player.PlayerBones.Spine3.Original))
			{
				Request(FultonAsk.Leave);
				FultonSequence.Warn("The harness could not be fitted.");
				Stop(false);
				return;
			}
			_dressed = true;
			Request(FultonAsk.Fitted);
			FultonSequence.Notify("Harness fitted. Face a free side of the canister at arm's length to clip in.");
		}
		if (_doing == FultonKitAction.Clip)
		{
			if (!clipped) { Request(FultonAsk.Leave); Stop(false); return; }
			_clipped = true;
			Request(FultonAsk.Clipped);
			FultonSequence.Notify("Clipped in. Stay near the kit for pickup.");
		}
		_doing = FultonKitAction.None;
	}

	private bool InRange()
	{
		var d = _player.Position - U(_frame.Kit);
		return FultonInteractionPolicy.InBoardingRange(d.x * d.x + d.z * d.z, d.y);
	}

	private void Missed(string reason)
	{
		var d = _player.Position - U(_frame.Kit);
		FireSupportPlugin.LogSource?.LogWarning($"TSC shared Fulton seat {_slot + 1} missed: {reason}. " +
			$"tau={Team.Tau:F2}, distance={new Vector2(d.x, d.z).magnitude:F2}m, height={d.y:F2}m, towing={Team.Towing}.");
		FultonSequence.Warn("Fulton pickup missed. " + reason);
		Stop(false);
	}

	private void Ride()
	{
		if (!_aboard)
		{
			if (!FultonInteractionPolicy.CanStartBoarding(Team.Towing, Team.Success, Team.Tau, Team.Lift))
			{
				Missed(_boardReason ?? "The boarding update arrived too late.");
				return;
			}
			if (!Team.Towing && _frame.Clock < _tryBoardAt) return;
			_tryBoardAt = _frame.Clock + .10f;
			// The host has confirmed this seat. A transient hand animation
			// or one stale position sample must not throw away that decision.
			string reason = !InRange() ? "Return to the canister." : FultonSuitUp.Busy(_player);
			if (reason == null && !_carrier.IsAcquired && !_carrier.TryAcquire(_player, out var error))
				reason = error ?? "The player is not ready.";
			if (reason != null)
			{
				if (_boardReason != reason)
					FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton waiting for seat {_slot + 1}: {reason} at {Team.Tau:F2}s.");
				_boardReason = reason;
				if (!_boardNotice && Team.Tau < -.45f)
				{
					_boardNotice = true;
					FultonSequence.Warn("Fulton boarding. " + reason);
				}
				return;
			}
			FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton seat {_slot + 1} boarded at tau={Team.Tau:F2}s.");
			_aboard = true;
			_return = _player.Position;
			_start = _return;
			_ride = FultonRideEffects.Create(_kit.Root.transform);
			_rig.BeginArms(_vest);
		}
		if (!Team.Towing)
		{
			if (Team.Tau > 1f) Missed("No tow confirmation.");
			return;
		}
		if (!_lifting)
		{
			if (Team.Tau > .85f || Vector3.Distance(U(Team.Root), _return) > 5f)
			{
				Missed($"Tow arrived outside the pickup window ({Vector3.Distance(U(Team.Root), _return):F1} m).");
				return;
			}
			_lifting = true;
			if (FultonSettings.BodyOnTheLine?.Value ?? true) _rig.Begin(_vest);
			FultonExtractionCountdown.Show(Team.Duration - Mathf.Max(0, Team.Tau));
		}
		if (!Team.Success)
		{
			if (Team.Tau > Team.Duration + 2f) { Missed("No confirmation at the end of the ride."); return; }
			var next = U(Team.Root + FultonAirborne.Offset(Team, _slot));
			float lifted = FultonAirborne.LiftBlend(Team, _slot);
			var root = Vector3.Lerp(_start, next, lifted);
			if (Vector3.Distance(root, _carrier.LastRoot) > 65f) { Missed("Lost the aircraft position."); return; }
			if (lifted > 0f) _carrier.Carry(root);
			_rig.SetTime(FultonAirborne.PoseTime(Team, _slot, _posePlan));
			if (!_snatched && _frame.Has(FultonView.Caught) && FultonAirborne.RiderTime(Team, _slot) >= Team.Taut)
			{
				_snatched = true;
				FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton passenger {_slot + 1} took load at {Team.Tau:0.00}s, " +
					$"order {FultonAirborne.Order(Team, _slot)}, line delay {Team.Tau - FultonAirborne.RiderTime(Team, _slot):0.00}s.");
				_carrier.Shake(.9f);
				_ride.Snatch(_player);
				FultonSounds.Play(_vest.Root, FultonSounds.Snatch, 1f, 2f, 60f, .5f);
			}
			_ride.SetLoad(Team.Passengers[_slot].Load);
			_ride.SetAirSpeed(Team.Passengers[_slot].Speed);
			_ride.Fade = FultonWinch.Fade(Team.Tau - Team.Duration + FultonWinch.Seconds);
			FultonExtractionCountdown.KeepShowing();
			return;
		}
		// Only a confirmed host extraction after our own clip and ride can
		// invoke the local Fika exit. Never fall through to a solo session stop.
		bool ok = Team.Tau >= Team.Duration - .25f && Alive && _carrier.IsAcquired &&
			FireSupportExtraction.TryOverrideExtract(_player, FultonExtraction.ExitName) == ExtractionRoute.Fika;
		FireSupportPlugin.LogSource?.LogInfo($"TSC shared Fulton Fika exit={ok}.");
		if (ok) _ride?.CoverHandoff();
		Stop(ok);
	}

	private static Vector3 U(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

	private void ClearKit()
	{
		_ride?.Dispose();
		_ride = null;
		_motion?.Abandon();
		_motion = null;
		_rig?.Stop("shared pickup ended");
		_rig = null;
		_lead?.Dispose();
		_lead = null;
		_vest?.Dispose();
		_vest = null;
		_props?.Dispose();
		_props = null;
	}

	private void Stop(bool extracted)
	{
		if (_finished) return;
		if (_clipped && !extracted)
			FireSupportPlugin.LogSource?.LogWarning($"TSC shared Fulton ended before exit: seat {_slot + 1}, " +
				$"aboard={_aboard}, lifting={_lifting}, clock={_frame.Clock:F2}, tau={Team?.Tau:F2}, towing={Team?.Towing}.");
		_finished = true;
		if (ReferenceEquals(Current, this)) Current = null;
		try
		{
			if (_aboard && !extracted && Alive && Singleton<GameWorld>.Instance?.MainPlayer == _player)
				_carrier.Carry(_return);
		}
		finally
		{
			try { _carrier.Release(restoreHands: !extracted && Alive); }
			finally
			{
				try { if (_lifting) FultonExtractionCountdown.Close(); }
				finally { ClearKit(); }
			}
		}
		Refresh();
	}

	public void Dispose() => Stop(false);
}
