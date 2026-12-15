#nullable enable
using System;
using System.Collections.Generic;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

// The dispatch delay has elapsed when the host accepts the request.
// Leave time for approach and client loading even if no hoist cue arrives.
public sealed class DedicatedCoverWindow
{
	private float _until, _next;
	public void Open(float now, float waitSeconds) => _until = now + waitSeconds + 120f;

	public bool TryReply(float now, bool samePeer, bool sameCaller, bool accepted, bool finished)
	{
		if (!samePeer || !sameCaller || !accepted || finished || now >= _until || now < _next) return false;
		_next = now + .25f;
		return true;
	}
}

// Fika's observed bots don't own a BotsGroup. The caller keeps only the
// replicas confirmed by the host for the current flight.
public sealed class DedicatedCoverRoster<T> where T : class
{
	private readonly HashSet<T> _members = new();
	private int _serial;
	private bool _waiting;
	private float _sentAt, _validUntil, _nextPoll;
	public string RequestId { get; private set; } = "";
	public int Count => _members.Count;

	public void Start(string requestId)
	{
		Reset();
		if (!string.IsNullOrWhiteSpace(requestId)) RequestId = requestId;
	}

	public void Reset()
	{
		RequestId = "";
		_members.Clear();
		_waiting = false;
		_nextPoll = _validUntil = 0;
	}

	public bool TryPoll(float now, out int serial)
	{
		serial = 0;
		if (RequestId.Length == 0 || now < _nextPoll) return false;
		_sentAt = now;
		_nextPoll = now + .5f;
		_waiting = true;
		serial = ++_serial;
		return true;
	}

	public bool Apply(string requestId, int serial, float now, IEnumerable<T> members)
	{
		if (!_waiting || requestId != RequestId || serial != _serial || now < _sentAt || now >= _nextPoll)
			return false;

		_waiting = false;
		_members.Clear();
		foreach (T member in members) _members.Add(member);
		// Count from the query, so delayed packets cannot extend a stale roster.
		_validUntil = _sentAt + 1.5f;
		return true;
	}

	public bool Contains(T member, float now) => now < _validUntil && _members.Contains(member);
}
