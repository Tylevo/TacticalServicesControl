using Comfort.Common;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using System.Collections.Generic;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal sealed partial class FultonSequence
{
	private readonly FultonTeam _team = new();
	private FultonTeammates _teammates;
	private readonly FultonSceneFrame _localView = new();
	private int _placedFrame = -1;
	private readonly HashSet<string> _confirmedCases = new();
	private float _checkCaseAt = -1f;
	private bool _fitWindowLogged;

	private void PlaceRiders()
	{
		if (!_team.Towing || _placedFrame == Time.frameCount) return;
		_placedFrame = Time.frameCount;
		FultonAirborne.Place(_team, _plan, _site.Airframe);
	}

	// The host renders at the display rate. Only outgoing scene snapshots are throttled.
	internal void DrawTeammates(float dt)
	{
		if (_teammates == null || _published?.Team == null || _kit == null || _sceneClosed) return;
		_localView.Team = _team;
		_localView.Flags = _published.Flags;
		if (_team.Towing)
		{
			_team.Tau = _clock - _catchTime;
			if (_carrier.IsAcquired) _team.Root = Vec(_carrier.LastRoot);
			PlaceRiders();
			_localView.Lower = Vec(_lineBottom);
			if (_snatchPlayed) _localView.Flags |= FultonView.Caught;
		}
		_teammates.Draw(_localView, _kit, dt, _published.Owner, _tether);
	}

	private void UpdateSeats(FultonSceneFrame frame)
	{
		if ((_lifecycle.IsTerminal && _lifecycle.Outcome != FultonOutcome.Extracted) || _recovering || _suitUpFailed)
		{
			_teammates?.Dispose();
			_teammates = null;
			return;
		}
		bool open = !_lifecycle.IsTerminal && !_braced &&
			(_lifecycle.Phase is FultonPhase.Deploying or FultonPhase.Inflating or FultonPhase.Approaching);
		_team.Site = Vec(_site.KitPosition);
		_team.Heading = _site.HeadingDegrees;
		_team.Brace = _catchTime - _tuning.BraceLeadSeconds;
		_team.Tau = _clock - _catchTime;
		_team.Duration = _tuning.TowSeconds + FultonWinch.Seconds;
		_team.Taut = _plan.TautTime;
		_team.Lift = _plan.LiftOffTime;
		_team.Success = _lifecycle.Outcome == FultonOutcome.Extracted && FultonExtraction.LastViaFika;
		_team.Towing = _lifecycle.Phase is FultonPhase.Towing or FultonPhase.Extracting || _team.Success;
		if (_carrier.IsAcquired) _team.Root = Vec(_carrier.LastRoot);
		_team.Launch = open && _nextAction == FultonKitAction.Launch && ReadyForAction && FitsThisPass;
		float remaining = Mathf.Min(DecisionTime, _team.Brace) - _clock;
		_team.Clip = open && _launched && remaining > FultonInteractionPolicy.GuestClipLead;
		_team.Fit = _team.Clip && _clock >= FultonSuitUpPolicy.EarliestStart(_launchAt, _tuning.BalloonRiseSeconds) &&
			remaining > FultonInteractionPolicy.GuestFitLead;
		if (_fitWindowLogged != _team.Fit)
		{
			_fitWindowLogged = _team.Fit;
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton scene {frame.Stream}: guest fitting {(_team.Fit ? "opened" : "closed")} at {_clock:0.0}s, {remaining:0.0}s to decision.");
		}

		FultonRequest request;
		while ((request = FultonRequests.Take()) != null)
		{
			if (request.Stream != frame.Stream || request.Player == frame.Owner) continue;
			if (request.Action == FultonAsk.CaseReady)
			{
				if (_confirmedCases.Add(request.Player))
					FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton scene {frame.Stream}: guest confirmed interactive case ({_confirmedCases.Count}).");
				continue;
			}
			var peer = FultonTeammates.Find(request.Player);
			bool caseAction = request.Action is FultonAsk.Fit or FultonAsk.Fitted;
			var target = caseAction ? _kit.HarnessCase.Position : _kit.Position;
			bool near = Near(peer, target, 2.85f);
			if (!open || !_team.Apply(request, frame.Stream, _clock, near))
			{
				FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton declined {request.Action}: near={near}, open={open}, fit={_team.Fit}, clip={_team.Clip}, remaining={remaining:0.0}s.");
				continue;
			}
			_confirmedCases.Add(request.Player);
			if (request.Action == FultonAsk.Launch)
			{
				// Only the host advances the one real balloon. The caller and
				// a guest cannot both pull the same handle on a delayed prompt.
				_launchAt = _clock + FultonLaunchPull.LaunchAfter + 1.2f;
				_nextAction = FultonKitAction.Fit;
				_offered = FultonKitAction.None;
				RefreshPrompt();
			}
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton team accepted {request.Action} for slot {_team.Find(request.Player) + 1}.");
		}
		if (_checkCaseAt < 0f) _checkCaseAt = frame.Time + 8f;
		if (open && frame.Time >= _checkCaseAt && Singleton<GameWorld>.Instance != null)
		{
			_checkCaseAt = float.PositiveInfinity;
			foreach (var p in Singleton<GameWorld>.Instance.AllAlivePlayersList)
			{
				if (p == null || p.IsYourPlayer || p.IsAI || p.HealthController?.IsAlive != true || _confirmedCases.Contains(p.ProfileId)) continue;
				FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton scene {frame.Stream}: missing guest case confirmation. Check TSC client builds.");
				Warn("Fulton case unconfirmed by a teammate. Check that both PCs have the same TSC patch.");
				break;
			}
		}
		if (_team.Launcher.Length > 0 && !_launched)
			_kit.SetHandlePulled(FultonLaunchPull.HandleOutAt(_clock - _launchAt + FultonLaunchPull.LaunchAfter));

		for (int i = 0; i < FultonTeam.Spares; i++)
		{
			if (_team.State[i] == FultonSeat.Empty || _team.State[i] == FultonSeat.Riding) continue;
			var peer = FultonTeammates.Find(_team.Members[i]);
			var before = _team.State[i];
			bool nearby = Near(peer, _kit.Position, 5f);
			var d = nearby ? peer.Position - _kit.Position : Vector3.zero;
			bool inRange = nearby && FultonInteractionPolicy.InBoardingRange(d.x * d.x + d.z * d.z, d.y);
			// Preserve a real clip during the brace if the rider is a step out
			// of reach. They must return before the aircraft catches the line.
			if (FultonInteractionPolicy.HoldSeatForReturn(before == FultonSeat.Hooked, _braced,
				_team.Towing, nearby, inRange)) continue;
			_team.Check(i, _clock, _braced ? inRange : nearby, _braced);
			if (before != _team.State[i])
				FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton seat {i + 1}: {before} -> {_team.State[i]}, " +
					$"nearby={nearby}, inRange={inRange}, braced={_braced}, tau={_team.Tau:F2}s.");
		}
		PlaceRiders();
		frame.Team = _team.Copy();
		_teammates ??= new FultonTeammates();
	}

	private static bool Near(Player peer, Vector3 point, float radius)
	{
		if (peer == null || peer.HealthController?.IsAlive != true || !peer.gameObject.activeInHierarchy) return false;
		var delta = peer.Position - point;
		return Mathf.Abs(delta.y) < 1.7f && delta.x * delta.x + delta.z * delta.z <= radius * radius;
	}
}
