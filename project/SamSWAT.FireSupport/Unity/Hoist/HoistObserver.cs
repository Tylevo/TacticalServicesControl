using EFT;
using System;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The remote UH-60 has no interaction point. Only follow the existing
// replicated rider, never acquire a carrier or apply a pose to another player.
internal sealed class HoistObserver : IDisposable
{
	private readonly HoistWatch _watch;
	private readonly GameWorld _world;
	private readonly Transform _aircraft;
	private Transform _body, _chest;
	private Transform _boundPelvis;
	private float _clothTime = -1f;
	private HoistCabinDoor _door;
	private HoistVisual _visual;
	private HoistDelivery _delivery;
	private HoistHarnessProp _harness;
	private Player _rider;
	private bool _failed, _triedHarness, _clicked;
	private float _nextLookup;
	private Vector3 _lastHook;
	private HoistPhase? _drawn;
	private HoistRideCue _cue;
	private float _elapsed, _depth;
	internal bool Holds { get; private set; }
	internal bool Complete { get; private set; }

	internal HoistObserver(string request, Transform aircraft, GameWorld world, bool listen = true)
	{
		_watch = new HoistWatch(request);
		_world = world;
		_aircraft = aircraft;
		if (listen) HoistRideSync.Received += Receive;
	}

	internal void Receive(HoistRideCue cue)
	{
		// Network callbacks only update timing. Touch Unity on the game thread.
		lock (_watch) _watch.Apply(cue);
	}

	internal void Tick(float dt)
	{
		bool timeout;
		lock (_watch)
		{
			if (!_watch.Phase.HasValue) return;
			_watch.Advance(dt);
			_cue = _watch.Cue;
			_elapsed = _watch.Elapsed;
			_depth = _watch.Depth;
			Holds = _watch.Holds;
			Complete = _watch.Complete;
			timeout = _watch.TimedOut;
		}
		if (_failed) return;
		try
		{
			if (Complete && _cue.Cabin && _visual != null && _body != null)
			{
				if (_drawn == HoistPhase.Aboard) return;
				_drawn = HoistPhase.Aboard;
				_door?.Slide(0f);
				RemoveHarness();
				_delivery?.Dispose();
				_delivery = null;
				_visual.Draw(_visual.Pulley, _body.TransformPoint(U(HoistBoarding.Parked)), _body.eulerAngles.y, null, false);
				_visual.ParkHook();
				HoistSounds.PlayOnce(_visual.SoundHost, HoistSounds.Stop, .65f, 2f, 35f);
				return;
			}
			if (timeout || Complete || _cue.Phase == HoistPhase.Closed)
			{
				ClearVisual();
				return;
			}
			if (_visual == null)
			{
				_body = HoistExtractionPoint.FindBody(_aircraft);
				if (_body == null) { _failed = true; return; }
				_door = HoistCabinDoor.Find(_body);
				_visual = HoistVisual.Create(_body, new Vector3(HoistPolicy.PulleyRight, HoistPolicy.PulleyUp, HoistPolicy.PulleyForward));
				// A team claim can arrive together with TakingUp. The cable
				// is already down when switching from a local vest to this view.
				float depth = _cue.Phase == HoistPhase.TakingUp && _depth > 0f ? _depth : .30f;
				_lastHook = _visual.Pulley + Vector3.down * depth;
			}
			Draw();
		}
		catch (Exception ex)
		{
			_failed = true;
			FireSupportPlugin.LogSource?.LogWarning($"TSC spectator hoist visual stopped: {ex.Message}");
			ClearVisual();
		}
	}

	private void Draw()
	{
		var phase = _cue.Phase;
		Vector3 pulley = _visual.Pulley;
		float yaw = _body.eulerAngles.y;
		float atTop = _elapsed - _cue.Value;
		var frame = new HoistBoarding(atTop);
		bool lifting = phase == HoistPhase.Lifting;
		bool boarding = lifting && _cue.Cabin;
		_door?.Slide(boarding ? frame.Slide : 0f);
		bool waiting = phase == HoistPhase.Lowering || phase == HoistPhase.Ready;
		if (waiting)
		{
			if (_drawn != phase)
			{
				RemoveHarness();
				_triedHarness = _clicked = false;
				_rider = null;
				_nextLookup = 0f;
				_clothTime = -1f;
				_delivery ??= HoistDelivery.Create(_visual);
			}
			float depth = _depth > 0f ? _depth : Mathf.Max(.30f, pulley.y - _aircraft.position.y - 1.65f);
			if (phase == HoistPhase.Lowering) depth = .30f + HoistPolicy.LoweredLength(_elapsed, depth - .30f);
			_lastHook = pulley + Vector3.down * depth;
			_delivery?.Hang(_lastHook, yaw);
		}
		else
		{
			if (!lifting && _drawn != phase)
			{
				// A team grant can skip straight from the local hook to this view.
				_delivery ??= HoistDelivery.Create(_visual);
				_delivery?.Hang(_lastHook, yaw);
			}
			if (lifting && _delivery != null)
			{
				if (_delivery.Finished && _harness != null) _delivery.Finish(_harness);
				_harness?.SetWorn(true);
				_delivery.Dispose();
				_delivery = null;
			}
			if (boarding && atTop >= HoistBoarding.OffHook)
			{
				RemoveHarness();
				_lastHook = _body.TransformPoint(U(frame.Hook(HoistBoarding.Latch)));
			}
			else
			{
				FollowRider(pulley, lifting);
				if (boarding && atTop > 0f)
				{
					Vector3 latch = _body.TransformPoint(U(HoistBoarding.Latch));
					_lastHook = Vector3.Lerp(_lastHook, latch, frame.Release);
				}
			}
		}
		bool reeling = boarding && frame.Reel > 0f && frame.Reel < 1f;
		_visual.SetMotor(phase == HoistPhase.Lowering || (lifting && atTop < 0f) || reeling,
			reeling ? 1.05f : lifting ? .92f : 1f);
		_visual.Draw(pulley, _lastHook, yaw, null, false);
		_drawn = phase;
	}

	private void FollowRider(Vector3 pulley, bool lifting)
	{
		if (_rider != null && _rider.ProfileId != _cue.ProfileId)
		{
			RemoveHarness();
			_rider = null;
			_nextLookup = 0f;
		}
		if (_rider == null && Time.time >= _nextLookup && _world != null)
		{
			_nextLookup = Time.time + .25f;
			foreach (Player player in _world.AllAlivePlayersList)
			{
				if (player == null || player.IsYourPlayer || player.IsAI || player.ProfileId != _cue.ProfileId) continue;
				_rider = player;
				break;
			}
		}
		if (_rider == null || !_rider.gameObject.activeInHierarchy) return;
		Vector3 root = _rider.Position;
		Vector3 delta = pulley - root;
		if (delta.y < 0f || delta.y > HoistPolicy.MaxCable + 3f || delta.x * delta.x + delta.z * delta.z > 16f) return;
		// The first strap cue can arrive before the body stream. Follow the
		// same skeleton as the gear when it appears or the peer changes LOD.
		var visible = RemoteArmPresenter.VisualBones(_rider);
		var pelvis = visible?[0] ?? _rider.PlayerBones?.Pelvis?.Original;
		if (_triedHarness && _boundPelvis != pelvis) RemoveHarness();
		if (!_triedHarness && pelvis != null && (lifting || _delivery != null || _elapsed > .75f))
		{
			_triedHarness = true;
			_boundPelvis = pelvis;
			var bones = visible ?? new Transform[FultonSkeleton.Count];
			if (visible == null) bones[0] = pelvis;
			for (int i = 1; visible == null && i < bones.Length; i++)
			{
				var bone = (FultonBone)i;
				Transform parent = bones[(int)FultonSkeleton.Parent(bone)];
				if (parent != null) bones[i] = parent.Find(FultonSkeleton.Name(bone));
			}
			_chest = bones[(int)FultonBone.Spine3];
			_harness = HoistHarnessProp.Wear(bones, v2: true);
			_harness?.Fit(_rider);
			if (_delivery?.Playing == true)
			{
				_harness?.SetWorn(false);
				_delivery.Bind(_harness);
			}
		}
		bool begin = _delivery != null && !_delivery.Playing;
		if (begin)
		{
			var forward = Vector3.ProjectOnPlane(_rider.Transform.forward, Vector3.up);
			_delivery.Begin(root, forward.sqrMagnitude > .0001f ? forward.normalized : Vector3.forward);
			_harness?.SetWorn(false);
			_delivery.Bind(_harness);
		}
		if (_delivery == null) _harness?.Update();
		Vector3 ring = _chest != null ? _chest.TransformPoint(U(HoistBodyPose.RingInSpine3))
			: root + Vector3.up * HoistPolicy.ChestRingHeight;
		Vector3 hook = ring + (pulley - ring).normalized * HoistBodyPose.RingBelowHookTop;
		if (_delivery != null)
		{
			// Only draw the cloth and hook. Fika owns the observed player's body.
			var hanging = _depth > 0f ? pulley + Vector3.down * _depth : _lastHook;
			float sample = _elapsed;
			var pose = RemoteArmPresenter.LastPose(_rider);
			if (pose != null && pose.HoistSeconds >= 0f)
			{
				_delivery.MatchRider(pose.HoistYaw);
				// Match the exponential easing of the observed joints between samples.
				_clothTime = _clothTime < 0f ? pose.HoistSeconds :
					Mathf.Lerp(_clothTime, pose.HoistSeconds, 1f - Mathf.Exp(-32f * Time.unscaledDeltaTime));
				sample = _clothTime;
			}
			_lastHook = _delivery.Advance(sample, hanging, hook, !begin || sample < .4f);
			if (_harness != null) _delivery.Fit(_harness, _lastHook, (pulley - _lastHook).normalized, _rider.Transform.eulerAngles.y);
		}
		else _lastHook = lifting ? hook : Vector3.MoveTowards(_lastHook, hook, Time.deltaTime * 2.5f);
		if (!_clicked && (lifting || _delivery?.Committed == true))
		{
			_clicked = true;
			HoistSounds.PlayOnce(_visual.SoundHost, HarnessFoley.Lock, .9f, 1.5f, 25f);
		}
	}

	private static Vector3 U(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

	private void RemoveHarness()
	{
		_harness?.Dispose();
		_harness = null;
		_boundPelvis = _chest = null;
		_triedHarness = false;
	}

	private void ClearVisual()
	{
		_door?.Slide(0f);
		_delivery?.Dispose();
		_delivery = null;
		RemoveHarness();
		if (_visual != null) _visual.Dispose();
		_visual = null;
		_drawn = null;
	}

	public void Dispose()
	{
		HoistRideSync.Received -= Receive;
		ClearVisual();
	}
}
