using System;
using System.Collections.Generic;
using SamSWAT.FireSupport.ArysReloaded.Unity;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

// One host-owned queue per accepted flight. Cancelled clips and missed
// grants share the original wait budget. A completed lift earns a fresh one.
internal sealed class TeamHoistQueue
{
	private readonly HashSet<string> _remaining;
	private readonly HoistRideCue _drop;
	private readonly float _window;
	private float _readyAt, _waitingUntil, _rideUntil;
	private float? _missingSince;
	private HoistPhase _phase;
	internal int Turn { get; private set; }
	internal string? Rider { get; private set; }
	internal bool Finished { get; private set; }

	internal TeamHoistQueue(HoistRideCue drop, int waitSeconds, IEnumerable<string> teammates)
	{
		_drop = drop;
		_window = Math.Max(1, Math.Min(300, waitSeconds));
		_remaining = new HashSet<string>(teammates, StringComparer.Ordinal);
		_remaining.Remove(drop.ProfileId);
	}

	internal void Remove(string id) => _remaining.Remove(id);
	internal void Prune(Predicate<string> active) => _remaining.RemoveWhere(id => !active(id));

	internal TeamHoistMessage? Poll(float now)
	{
		if (Finished) return null;
		if (_remaining.Count == 0 || _remaining.Count > TeamHoistMessage.MaxTeam) return Depart();
		if (Turn == 0) return Offer(now, true);
		if (Rider == null) return now >= _waitingUntil ? Depart() : null;
		if (_remaining.Contains(Rider) && now < _rideUntil) return null;
		// Fika may replicate an extract before our reliable Aboard packet.
		// Give that final cue a chance to arrive. Never grant this seat twice.
		bool lostInLift = _phase == HoistPhase.Lifting && !_remaining.Contains(Rider);
		if (lostInLift)
		{
			_missingSince ??= now;
			if (now < _missingSince.Value + 1f && now < _rideUntil) return null;
		}
		_remaining.Remove(Rider);
		return Offer(now, lostInLift);
	}

	internal TeamHoistMessage? Accept(TeamHoistMessage input, string sender, float now)
	{
		if (Finished || Turn == 0 || !input.Valid || input.Turn != Turn || input.Caller != _drop.ProfileId ||
		    input.Cue.RequestId != _drop.RequestId || input.Cue.ProfileId != sender) return null;
		if (!_remaining.Contains(sender) && !(sender == Rider && input.Cue.Phase == HoistPhase.Aboard)) return null;

		if (input.Action == TeamHoistAction.Claim)
		{
			if (Rider != null || now < _readyAt || now >= _waitingUntil) return null;
			Rider = sender;
			_phase = HoistPhase.Ready;
			_rideUntil = now + 6f; // grant acknowledgement
			return new TeamHoistMessage(TeamHoistAction.Grant, _drop.ProfileId, Turn, input.Cue);
		}

		if (input.Action != TeamHoistAction.Ride || Rider != sender || now >= _rideUntil ||
		    !input.Cue.CanFollow(_phase)) return null;
		_phase = input.Cue.Phase;
		switch (_phase)
		{
			case HoistPhase.TakingUp:
				_rideUntil = now + HoistPolicy.MaxDepartureHoldSeconds;
				return input;
			case HoistPhase.Lifting:
				return input;
			case HoistPhase.Aboard:
				_remaining.Remove(sender);
				return Offer(now, true);
			case HoistPhase.Ready:
			case HoistPhase.Closed:
				return Offer(now, false);
			default:
				return null;
		}
	}

	private TeamHoistMessage? Offer(float now, bool fresh)
	{
		Rider = null;
		_missingSince = null;
		// Allow for slightly different local ground samples and frame times.
		float lower = HoistPolicy.LowerSeconds(_drop.Value - .30f);
		_readyAt = now + Math.Max(0f, lower - .5f);
		if (fresh) _waitingUntil = now + lower + _window;
		if (_remaining.Count == 0 || _readyAt >= _waitingUntil) return Depart();
		var eligible = new string[_remaining.Count];
		_remaining.CopyTo(eligible);
		return new TeamHoistMessage(TeamHoistAction.Offer, _drop.ProfileId, ++Turn, _drop, eligible);
	}

	private TeamHoistMessage? Depart()
	{
		Finished = true;
		if (Turn == 0) return null;
		return new TeamHoistMessage(TeamHoistAction.Depart, _drop.ProfileId, Turn,
			new HoistRideCue(_drop.RequestId, _drop.ProfileId, HoistPhase.Closed, 0, false));
	}
}
