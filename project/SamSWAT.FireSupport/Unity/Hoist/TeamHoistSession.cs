using EFT;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Lives on a watching helicopter. A teammate only gets a local, hook-only
// interaction. Everyone else follows the rider already replicated by Fika.
internal sealed class TeamHoistSession : IDisposable
{
	private readonly string _request, _local;
	private readonly Transform _aircraft;
	private readonly GameWorld _world;
	private readonly float _extract, _wait;
	private readonly CancellationToken _token;
	private readonly Queue<TeamHoistMessage> _inbox = new();
	private HoistExtractionPoint _point;
	private HoistObserver _observer;
	private TeamHoistMessage _offer;
	private string _rider;
	private float _deadline, _readyAt, _pendingUntil;
	private bool _disposed;

	internal TeamHoistSession(string request, Transform aircraft, GameWorld world,
		float extract, float wait, CancellationToken token)
	{
		_request = request;
		_aircraft = aircraft;
		_world = world;
		_local = world?.MainPlayer?.ProfileId;
		_extract = extract;
		_wait = wait;
		_token = token;
		TeamHoistSync.Received += Receive;
	}

	private void Receive(TeamHoistMessage message)
	{
		if (message.Cue.RequestId != _request) return;
		lock (_inbox) _inbox.Enqueue(message);
	}

	internal bool Tick()
	{
		if (_disposed || _token.IsCancellationRequested || (_point != null && _point.HasPickedUp)) return false;
		while (true)
		{
			TeamHoistMessage message;
			lock (_inbox)
			{
				if (_inbox.Count == 0) break;
				message = _inbox.Dequeue();
			}
			if (message.Action == TeamHoistAction.Offer)
			{
				if (message.Turn > _offer.Turn) Drop(message);
				continue;
			}
			if (message.Turn != _offer.Turn || message.Caller != _offer.Caller) continue;
			if (message.Action == TeamHoistAction.Depart) return false;
			if (message.Action == TeamHoistAction.Grant && _rider == null) Grant(message.Cue);
			if (message.Action == TeamHoistAction.Ride && message.Cue.ProfileId == _rider)
				_observer?.Receive(message.Cue);
		}
		if (_offer.Turn == 0 || Time.time > _deadline) return false;
		if (_observer != null && _rider == null && Time.time >= _readyAt)
		{
			_observer.Receive(new HoistRideCue(_request, _offer.Caller, HoistPhase.Ready, 0f, false));
			_readyAt = float.PositiveInfinity;
		}
		_observer?.Tick(Time.deltaTime);
		return true;
	}

	private void Drop(TeamHoistMessage message)
	{
		Clear(false);
		_offer = message;
		_rider = null;
		_pendingUntil = 0;
		_readyAt = Time.time + HoistPolicy.LowerSeconds(message.Cue.Value - .30f);
		_deadline = _readyAt + _wait + 5f;
		if (Array.IndexOf(message.Eligible, _local) >= 0)
		{
			// Deliberately no collider or ground extraction timer.
			var go = new GameObject("TSC team hoist");
			go.transform.position = _aircraft.position;
			if (HoistExtractionPoint.TryAttach(go, _aircraft, _extract, _token, this))
			{
				_point = go.GetComponent<HoistExtractionPoint>();
				return;
			}
			UnityEngine.Object.Destroy(go);
		}
		_observer = new HoistObserver(_request, _aircraft, _world, listen: false);
		_observer.Receive(message.Cue);
	}

	internal void Claim()
	{
		if (_disposed || _rider != null || Time.time < _pendingUntil) return;
		_pendingUntil = Time.time + 2f;
		TeamHoistSync.Send(new TeamHoistMessage(TeamHoistAction.Claim, _offer.Caller, _offer.Turn,
			new HoistRideCue(_request, _local, HoistPhase.Ready, 0f, false)));
	}

	private void Grant(HoistRideCue cue)
	{
		_rider = cue.ProfileId;
		_deadline = Time.time + HoistPolicy.MaxDepartureHoldSeconds + 5f;
		if (_rider == _local)
		{
			if (_pendingUntil <= Time.time || _point == null || !_point.ConfirmClip())
				Publish(HoistPhase.Closed, 0f, false);
			return;
		}

		Clear(false);
		_observer = new HoistObserver(_request, _aircraft, _world, listen: false);
		_observer.Receive(new HoistRideCue(_request, _rider, HoistPhase.Lowering, _offer.Cue.Value, false));
		_observer.Receive(cue);
	}

	internal void Publish(HoistPhase phase, float value, bool cabin)
	{
		if (!_disposed && _rider == _local)
			TeamHoistSync.Send(new TeamHoistMessage(TeamHoistAction.Ride, _offer.Caller, _offer.Turn,
				new HoistRideCue(_request, _local, phase, value, cabin)));
	}

	private void Clear(bool retract)
	{
		if (_point != null)
		{
			_point.RetireTeamPoint(retract);
			UnityEngine.Object.Destroy(_point.gameObject);
			_point = null;
		}
		_observer?.Dispose();
		_observer = null;
	}

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		TeamHoistSync.Received -= Receive;
		Clear(true);
	}
}
