using System;
using EFT;
using UnityEngine;
using V = System.Numerics.Vector3;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>The case is stowed before departure. The stationary transfer
/// trigger only exists during the stop on the ground.</summary>
internal sealed class CargoHoist : MonoBehaviour
{
	private HoistVisual _winch;
	private AudioSource _caseAudio;
	private AudioClip _knock, _click;
	private Transform _body, _lid, _rails;
	private HoistCabinDoor _door;
	private CargoCase _case;
	private CargoSuspension _suspension;
	private Vector3 _normal, _origin;
	private static V N(Vector3 v) => new(v.x, v.y, v.z);
	private static Vector3 U(V v) => new(v.X, v.Y, v.Z);
	private readonly LineRenderer[] _bridle = new LineRenderer[4];
	private CargoWebbing _webbing;
	private CargoMotion _motion;
	private float _time, _yaw, _loadYaw, _yawVelocity;
	private bool _returning, _disposed;
	private float EndTime => _motion.EndTime(_returning, _door != null);
	internal bool Moving => !_disposed && _time < EndTime;
	internal bool Landed => !_disposed && !_returning && !Moving;
	internal Vector3 Floor { get; private set; }

	internal static CargoHoist Lower(Transform aircraft, CargoCase model)
	{
		if (Application.isBatchMode) return null;
		GameObject root = null;
		CargoHoist load = null;
		try
		{
			var body = HoistExtractionPoint.FindBody(aircraft);
			if (body == null) throw new InvalidOperationException("missing cabin bone");
			var exit = new Vector3(HoistPolicy.PulleyRight, HoistPolicy.PulleyUp, HoistPolicy.PulleyForward);
			var pulley = body.TransformPoint(exit);
			if (!HoistExtractionPoint.TryFindGround(pulley, aircraft, out float y, out string reason) ||
				!HoistPolicy.TryAcceptGround(pulley.y, y, aircraft.position.y, out _, out reason))
				throw new InvalidOperationException(reason);

			model ??= CargoCase.Prepare();
			root = model.Create();
			if (root == null) throw new InvalidOperationException("no compatible loot case is loaded");
			load = root.AddComponent<CargoHoist>();
			load._body = body;
			load._yaw = body.eulerAngles.y;
			load._case = model;
			load._lid = model.Mount(root.transform);
			load._origin = new Vector3(pulley.x, y, pulley.z);
			load.FitLandingSurface();
			load.Floor = load._origin;
			load._motion = new CargoMotion(pulley.y - load.Floor.y);
			load._suspension = new CargoSuspension(N(pulley - load._origin), N(body.right * .31f));
			load._winch = HoistVisual.Create(body, exit);
			load.PrepareCaseAudio();
			if (model.Webbing != null)
			{
				load._webbing = new CargoWebbing(model.Webbing);
			}
			else
			{
				for (int i = 0; i < load._bridle.Length; ++i)
				{
					var strap = HoistVisual.CreateStrap(root.transform, "Cargo webbing", new Color(.37f,.34f,.19f), .032f);
					strap.positionCount = 7;
					strap.numCornerVertices = 3;
					load._bridle[i] = strap;
				}
			}
			load.PrepareCabin();
			load._time = CargoMotion.ArrivalStart(load._door != null);
			load.Pose(0f);
			ServiceFilmSubject.Show(ServiceFilmSubject.Kind.Crate, root.transform, 3.3f, load.Floor, .36f);
			return load;
		}
		catch (Exception ex)
		{
			if (load != null) load.Dispose();
			else if (root != null) Destroy(root);
			FireSupportPlugin.LogSource?.LogWarning($"TSC cargo using the original deposit zone: {ex.Message}");
			return null;
		}
	}

	internal void Raise(bool loaded)
	{
		if (!Landed) return;
		_motion = new CargoMotion(_motion.Length + CargoMotion.LockHeight, loaded);
		_returning = true;
		_loadYaw = _yaw;
		_time = 0;
	}

	private void PrepareCabin()
	{
		if (_case.Spreader == null || _webbing == null) return;
		try
		{
			var door = HoistCabinDoor.Find(_body);
			if (door == null) return;
			_rails = HoistVisual.CreateCargoRails(transform);
			_door = door;
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC cargo will use the winch without the cabin rails: {ex.Message}");
		}
	}

	private void ResetDoor()
	{
		_door?.Slide(0f);
		_door = null;
	}

	private void FitLandingSurface()
	{
		var facing = Quaternion.Euler(0f, _yaw, 0f);
		var right = facing * Vector3.right * (_case.Width * .43f);
		var forward = facing * Vector3.forward * (_case.Depth * .43f);
		var samples = new Vector3[4];
		for (int i = 0; i < samples.Length; ++i)
		{
			var p = _origin + ((i & 1) == 0 ? -right : right) + (i < 2 ? -forward : forward);
			if (!Physics.Raycast(p + Vector3.up * .55f, Vector3.down, out var hit, 1.1f,
				LayersMaskController.TerrainLowPoly, QueryTriggerInteraction.Ignore))
				throw new InvalidOperationException("uneven support beneath the cargo case");
			samples[i] = hit.point;
		}
		Vector3 across = samples[1] + samples[3] - samples[0] - samples[2];
		Vector3 along = samples[2] + samples[3] - samples[0] - samples[1];
		_normal = Vector3.Cross(along, across).normalized;
		if (_normal.y < .94f) throw new InvalidOperationException("the cargo surface is too steep");
		float lift = 0f;
		foreach (var p in samples) lift = Mathf.Max(lift, Vector3.Dot(p - _origin, _normal) / _normal.y);
		_origin.y += lift + .004f;
	}

	private void PrepareCaseAudio()
	{
		try
		{
			_knock = HoistSounds.Stop();
			_click = HoistSounds.Click();
			_caseAudio = HoistSounds.CreateSource(gameObject, 1f, 1.2f, 18f);
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC cargo sounds unavailable: {ex.Message}");
		}
	}

	private void SoundCrossings(float previous)
	{
		if (_caseAudio == null) return;
		try
		{
			float knock = _motion.KnockAt(_returning);
			float click = _motion.ClickAt(_returning);
			if (previous < knock && _time >= knock && _time - knock < .18f && _knock != null)
				_caseAudio.PlayOneShot(_knock, _returning ? .34f : .58f);
			if (previous < click && _time >= click && _time - click < .18f && _click != null)
				_caseAudio.PlayOneShot(_click, .42f);

			if (_door == null) return;
			float sling = _motion.SlingCue(_returning);
			if (previous < sling && _time >= sling && _time - sling < .18f && _click != null)
				_caseAudio.PlayOneShot(_click, .32f);
			float close = _returning ? EndTime : CargoHandoff.ArrivalDoorClosed;
			if (previous < close && _time >= close && _time - close < .18f)
				HoistSounds.PlayOnce(_winch.SoundHost, HoistSounds.Stop, .65f, 2f, 26f);
		}
		catch (Exception ex)
		{
			_caseAudio = null;
			FireSupportPlugin.LogSource?.LogWarning($"TSC cargo sounds stopped: {ex.Message}");
		}
	}

	private void LateUpdate()
	{
		if (_disposed) return;
		if (_body == null || !_body.gameObject.activeInHierarchy || _winch == null) { Dispose(); return; }
		try
		{
			float previous = _time;
			_time = Mathf.Min(EndTime, _time + Time.deltaTime);
			Pose(Time.deltaTime);
			if (previous < _time) SoundCrossings(previous);
			if (_returning && !Moving)
			{
				_winch.ParkCargoRig(_door != null ? _case.Spreader : null);
				ResetDoor();
				gameObject.SetActive(false);
			}
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC cargo visual ended: {ex.Message}");
			Dispose();
		}
	}

	private void Pose(float dt)
	{
		float air = _motion.Airborne(_time, _returning);
		float open = _motion.Opening(_time, _returning);
		Vector3 pulley = _winch.Pulley;
		float slack = _motion.Slack(_time, _returning);
		_suspension.Advance(_motion, _time, _returning, N(pulley - _origin), N(_normal), dt);
		bool carried = _returning && air >= .999f;
		Vector3 foot = _origin + U(_suspension.Foot);
		if (!_returning && !Moving) Floor = foot;
		float yaw = Mathf.LerpAngle(_yaw, _body.eulerAngles.y, air);
		if (_returning && air > 0f)
		{
			// The shackle can swivel. The case trails a turn instead of
			// inheriting the helicopter's heading in a single frame.
			if (dt > .25f) { _loadYaw = yaw; _yawVelocity = 0f; }
			else if (dt > 0f) _loadYaw = Mathf.SmoothDampAngle(_loadYaw, yaw, ref _yawVelocity, .52f, 90f, dt);
			yaw = _loadYaw;
		}
		float clearance = Vector3.Dot(foot - _origin, _normal);
		Vector3 tension = (pulley - foot).normalized;
		Vector3 freeUp = Vector3.Slerp(Vector3.up, tension, .62f);
		float floating = carried ? 1f : CargoMotion.TiltShare(clearance, Vector3.Dot(freeUp, _normal), _case.Width, _case.Depth);
		Vector3 up = Vector3.Slerp(_normal, freeUp, floating);
		transform.SetPositionAndRotation(foot, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f));
		_lid.localRotation = Quaternion.Euler(CargoMotion.Lid(open, _returning), 0, 0);
		_case.ReleaseCatches(open);

		if (_door != null)
		{
			var handoff = _motion.HandoffAt(_time, _returning);
			_door.Slide(handoff.Slide);
			bool atSill = handoff.Align > 0f;
			if (atSill) PoseHandoff(handoff, foot);

			// The case owns the rails for cleanup. Keep them in cabin space
			// until the closed door conceals them after the sling takes over.
			bool showRails = atSill || handoff.Slide > 0f;
			if (_rails.gameObject.activeSelf != showRails) _rails.gameObject.SetActive(showRails);
			if (showRails) _rails.SetPositionAndRotation(_body.TransformPoint(U(handoff.RailTip)), _body.rotation);
			if (atSill) return;
		}

		// Keep both ends of the beam over their lifting eyes on slopes.
		// The swivel, rather than the whole spreader, turns to face the pulley.
		var beam = _case.Spreader;
		float seat = HoistVisual.HookLength - .016f;
		float ringHeight = CargoMotion.SuspendedHeight - seat - CargoCradle.BeamDrop * slack;
		Vector3 ring = foot + (beam != null ? up : tension) * ringHeight;
		Vector3 hook = ring + (pulley - ring).normalized * seat;
		float wireSlack = _motion.WireSlack(_time, _returning);
		Vector3 bow = transform.right * CargoMotion.WireBow((pulley - hook).magnitude, wireSlack);
		_winch.Draw(pulley, hook, yaw, null, false, bow);
		float pitch = _motion.MotorPitch(_time, _returning);
		_winch.SetMotor(pitch > 0f, pitch > 0f ? pitch : 1f);
		if (beam != null)
		{
			beam.localRotation = Quaternion.identity;
			beam.localPosition = Vector3.up * (ringHeight - .261f);
		}
		if (_webbing != null)
		{
			_webbing.Pose(slack, _case);
			return;
		}
		for (int i = 0; i < _bridle.Length; ++i)
		{
			int side = (i & 1) == 0 ? -1 : 1;
			float front = i < 2 ? -1f : 1f;
			Vector3 anchor = _case.Eye(transform, i);
			Vector3 end = beam != null ? beam.TransformPoint(new Vector3(side * .62f, 0f, -.046f)) : ring;
			_bridle[i].SetPosition(0, anchor);
			for (int j = 1; j <= 6; j++)
			{
				float t = j / 6f;
				Vector3 start = anchor;
				if (beam == null)
				{
					// A stock case has no beam or lifting eyes. Lead over the rim.
					start = transform.TransformPoint(new Vector3(side * (_case.Width * .5f + .02f),
						_case.Height + .014f, _case.Depth * front * .35f));
					t = (j - 1) / 5f;
				}
				var sag = (transform.right * (side * .17f) + transform.forward * (.07f * front)
					- Vector3.up * .08f) * (4f * t * (1f - t) * slack);
				_bridle[i].SetPosition(j, Vector3.Lerp(start, end, t) + sag);
			}
		}
	}

	private void PoseHandoff(CargoHandoff handoff, Vector3 foot)
	{
		var local = handoff.CasePosition(N(_body.InverseTransformPoint(foot)));
		transform.SetPositionAndRotation(_body.TransformPoint(U(local)),
			Quaternion.Slerp(transform.rotation, _body.rotation, handoff.Align));

		Transform beam = _case.Spreader;
		if (handoff.Gather < 1f)
		{
			beam.localRotation = Quaternion.identity;
			beam.localPosition = Vector3.up * handoff.BeamHeight;
		}
		else
			beam.SetPositionAndRotation(_body.TransformPoint(U(handoff.ParkedBeam)),
				_body.rotation * Quaternion.Euler(0f, 90f * handoff.Recover, 0f));
		_webbing.Pose(0f, _case, handoff.Gather);

		Vector3 pulley = _winch.Pulley;
		Vector3 ring = beam.TransformPoint(Vector3.up * .261f);
		Vector3 hook = ring + (pulley - ring).normalized * (HoistVisual.HookLength - .016f);
		_winch.Draw(pulley, hook, beam.eulerAngles.y, null, false);
		_winch.SetMotor(handoff.Gather < 1f || handoff.Recover < 1f, .82f + .18f * handoff.Gather);
	}

	internal void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		ResetDoor();
		_webbing?.Dispose();
		if (_winch != null) _winch.Dispose();
		gameObject.SetActive(false);
		Destroy(gameObject);
	}

	private void OnDestroy()
	{
		ResetDoor();
		if (!_disposed) _webbing?.Dispose();
		if (!_disposed && _winch != null) _winch.Dispose();
	}
}
