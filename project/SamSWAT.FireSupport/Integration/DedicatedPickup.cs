#nullable enable
using System;
using System.Collections.Generic;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

/// <summary>One flight per raid at a time. Only the assigned peer supplies poses.
/// The dedicated server owns stream numbers, guest consent and exit confirmation.</summary>
public sealed class DedicatedPickup
{
	private readonly Dictionary<string, FultonSeat> _consent = new(StringComparer.Ordinal);
	private float _lastReceived;
	private bool _closed;
	public readonly string Owner;
	public readonly int Stream;
	public FultonSceneFrame? Last { get; private set; }

	public DedicatedPickup(string owner, int stream, float now)
	{
		Owner = owner;
		Stream = stream;
		_lastReceived = now;
	}

	public bool Expired(float now) => _closed || now - _lastReceived > 15f;

	public bool Request(FultonRequest request, bool near)
	{
		if (_closed || request == null || !request.Valid || request.Stream != Stream ||
		    request.Player == Owner || Last?.Team == null || Last.Team.Towing) return false;
		string id = request.Player;
		if (request.Action == FultonAsk.Leave)
		{
			_consent.Remove(id);
			return true;
		}
		if (request.Action == FultonAsk.CaseReady) return true;
		if (!near) return false;
		_consent.TryGetValue(id, out var seat);
		switch (request.Action)
		{
			case FultonAsk.Launch: return true;
			case FultonAsk.Fit: _consent[id] = FultonSeat.Fitting; return true;
			case FultonAsk.Fitted when seat == FultonSeat.Fitting: _consent[id] = FultonSeat.Worn; return true;
			case FultonAsk.Clip when seat == FultonSeat.Worn: _consent[id] = FultonSeat.Clipping; return true;
			case FultonAsk.Clipped when seat == FultonSeat.Clipping: _consent[id] = FultonSeat.Hooked; return true;
			case FultonAsk.RetryClip when seat == FultonSeat.Clipping: _consent[id] = FultonSeat.Worn; return true;
			default: return false;
		}
	}

	public bool Accept(string sender, FultonSceneFrame frame, float now)
	{
		if (Expired(now) || sender != Owner || frame == null || !frame.Valid ||
		    frame.Owner != Owner || frame.Stream != Stream || frame.Has(FultonView.End) ||
		    (Last != null && (frame.Number <= Last.Number || frame.Time < Last.Time))) return false;
		if (frame.Team != null)
		{
			// No client can declare other players extracted. Only Complete can
			// publish the success bit after Fika records the caller's own exit.
			frame.Team.Success = false;
			for (int i = 0; i < FultonTeam.Spares; i++)
			{
				var id = frame.Team.Members[i];
				if (id.Length == 0) continue;
				var required = frame.Team.State[i] == FultonSeat.Riding ? FultonSeat.Hooked : frame.Team.State[i];
				if (!_consent.TryGetValue(id, out var consent) || consent < required)
					return false;
			}
		}
		_lastReceived = now;
		Last = frame;
		return true;
	}

	public FultonSceneFrame? Complete(bool recordedByFika)
	{
		if (_closed || !recordedByFika || Last?.Team == null || !Last.Team.Towing ||
		    Last.Team.Duration <= 0 || Last.Team.Tau < Last.Team.Duration - 1f) return null;
		_closed = true;
		Last.Number++;
		Last.Team.Tau = Math.Max(Last.Team.Duration, Last.Team.Tau);
		Last.Team.Success = true;
		return Last;
	}

	public FultonSceneFrame? End()
	{
		if (_closed) return null;
		_closed = true;
		return new FultonSceneFrame { Owner = Owner, Stream = Stream, Flags = FultonView.End,
			Number = (Last?.Number ?? 0) + 1, Time = Last?.Time ?? 0 };
	}
}
