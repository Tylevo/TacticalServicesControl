using Comfort.Common;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Q = System.Numerics.Quaternion;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Sample after the first-person IK pass. No other player's animator, inventory,
// game skeleton, physics or input is ever written by the presentation code.
[DefaultExecutionOrder(10000)]
internal sealed class RemoteArmPresenter : MonoBehaviour
{
	private readonly Dictionary<string, Peer> _viewers = new();
	private readonly List<ArmPose> _received = new();
	private readonly List<string> _expired = new();
	private readonly StowView _localStow = new();
	private static RemoteArmPresenter _current;
	private Player _owner;
	private SlingCue _cue;
	private float _started;
	private int _take, _lastSent;
	private Transform[] _source;
	private static readonly Dictionary<Player, Transform[]> Visible = new();
	private static readonly Dictionary<Player, ArmPose> Last = new();
	internal static ArmPose LastPose(Player player) => player != null && Last.TryGetValue(player, out var pose) ? pose : null;
	internal static Transform[] VisualBones(Player player) =>
		player != null && Visible.TryGetValue(player, out var bones) ? bones : null;
	private int _session, _number;
	private float _next, _retry, _nextReliable;
	private ArmActivity _activity;
	private bool _worn, _warned;

	private void OnEnable()
	{
		_current = this;
		Application.onBeforeRender += Capture;
	}
	private void OnDisable()
	{
		if (_current == this) _current = null;
		Application.onBeforeRender -= Capture;
		ResetViews();
	}

	private void ResetViews()
	{
		_localStow.Dispose();
		_owner = null;
		_cue = default;
		_lastSent = 0;
		foreach (var peer in _viewers.Values) peer.Dispose();
		_viewers.Clear();
		_received.Clear();
		_source = null;
		_next = _retry = _nextReliable = 0;
		_activity = ArmActivity.Idle;
		_worn = _warned = false;
		_session = ArmPoseSync.Session;
	}

	private void Capture()
	{
		if (ArmPoseSync.Send == null || _session != ArmPoseSync.Session) return;
		try
		{
			var player = Singleton<GameWorld>.Instance?.MainPlayer;
			if (player == null || !player.IsYourPlayer || !player.gameObject.activeInHierarchy) return;
			bool worn = UplinkArmTabletController.Current != null;
			var action = ArmActivity.Idle;
			if (HoistBodyRig.Current?.IsRunning == true) action = ArmActivity.Hoist;
			else if (ArmPoseSync.InFulton?.Invoke() == true) action = ArmActivity.Fulton;
			else if (worn && UplinkWristRaise.Up && player.HandsController is UavDeviceController device &&
			         UavDeviceConstants.IsWristUplink(device.Item) && device.CanMoveScreenToWrist)
			{
				action = device.LaunchMode switch
				{
					UavPhoneLaunchMode.DeployMenu => ArmActivity.Deploy,
					UavPhoneLaunchMode.UavRadarMonitor => ArmActivity.Radar,
					_ => ArmActivity.Buy
				};
			}

			float now = Time.unscaledTime;
			var cue = CurrentCue(player);
			bool changed = action != _activity || worn != _worn || cue.Id != _lastSent;
			if (!changed && (now < _next || (!worn && action == ArmActivity.Idle && !cue.Active))) return;
			if (now < _retry) return;
			var pose = new ArmPose
			{
				Owner = player.ProfileId, Activity = action, Worn = worn, Sling = cue,
				Transition = changed || now >= _nextReliable, Number = ++_number
			};
			if (action != ArmActivity.Idle)
			{
				if (_source == null || _source[0] == null || _source[0] != player.PlayerBones?.Pelvis?.Original)
					_source = Skeleton(player);
				if (_source == null)
				{
					Warn(new InvalidOperationException("The player's arm skeleton is not ready."));
					_retry = now + .25f;
					return;
				}
				pose.Joints = new Q[pose.Length];
				if (pose.Full) pose.Places = new System.Numerics.Vector3[pose.Length];
				for (int i = 0; i < pose.Length; i++)
				{
					var bone = _source[pose.Full ? i : ArmPose.First + i];
					if (pose.Full)
					{
						var v = i == 0 ? bone.position - player.Position : bone.localPosition;
						pose.Places[i] = new System.Numerics.Vector3(v.x, v.y, v.z);
						var full = i == 0 ? bone.rotation : bone.localRotation;
						pose.Joints[i] = new Q(full.x, full.y, full.z, full.w);
						continue;
					}
					// EFT inserts a different ribcage twist in first and third person.
					var q = Collar(i) ? _source[(int)FultonBone.Ribcage].localRotation * bone.localRotation : bone.localRotation;
					pose.Joints[i] = new Q(q.x, q.y, q.z, q.w);
				}
			}
			if (action == ArmActivity.Fulton) ArmPoseSync.CaptureDress?.Invoke(pose);
			if (action == ArmActivity.Hoist && HoistBodyRig.Current?.Delivery is { Playing: true } delivery)
			{
				pose.HoistSeconds = delivery.SampleSeconds;
				pose.HoistYaw = delivery.FacingYaw;
			}
			if (!pose.Valid) { _retry = now + .25f; return; }
			ArmPoseSync.Send(pose);
			_lastSent = cue.Id;
			_activity = action;
			_worn = worn;
			_next = now + (action == ArmActivity.Idle && !cue.Active ? 2f : .05f);
			if (pose.Transition) _nextReliable = now + 1f;
			if (changed) FireSupportPlugin.LogSource?.LogInfo($"TSC sent arm pose {action}, wrist equipped={worn}.");
		}
		catch (Exception ex)
		{
			_retry = Time.unscaledTime + 1f;
			_source = null;
			Warn(ex);
		}
	}

	private void Warn(Exception ex)
	{
		if (!_warned) FireSupportPlugin.LogSource?.LogWarning($"TSC arm presentation skipped: {ex}");
		_warned = true;
	}

	// The carrier calls this before EFT retires the controller. A failed
	// visual capture must never prevent normal acquisition or hand-back.
	internal static void BeginStow(Player player, bool quick)
	{
		var view = _current;
		if (view == null || player == null || !player.IsYourPlayer) return;
		try
		{
			if (view._session != ArmPoseSync.Session) view.ResetViews();
			view._localStow.Dispose();
			view._cue = default;
			byte slot = ExtractionStow.HeldSlot(player);
			if (slot == 0) return;
			view._owner = player;
			view._started = Time.time;
			view._cue = new SlingCue(++view._take, slot, quick, 0f);
			view._localStow.Begin(player, view._cue);
			FireSupportPlugin.LogSource?.LogInfo($"TSC sling take {view._take}, slot {slot}, {view._cue.Duration:F3}s.");
		}
		catch (Exception ex) { view.Warn(ex); }
	}

	internal static void EndStow(Player player)
	{
		var view = _current;
		if (view == null || view._owner != player) return;
		view._cue = default;
		view._owner = null;
		try { view._localStow.Dispose(); }
		catch (Exception ex) { view.Warn(ex); }
	}

	private SlingCue CurrentCue(Player player) => player == _owner && _cue.Active
		? _cue.Advance(Time.time - _started) : default;

	// DuckCam can film the local PMC as well as a peer. The local rig
	// already poses Spine3, so no extra skeleton or network data is needed.
	private void DrawLocalStow(GameWorld world)
	{
		bool posing = HoistBodyRig.Current?.IsRunning == true || ArmPoseSync.InFulton?.Invoke() == true;
		if (posing || _cue.Active)
		{
			var player = world != null ? world.MainPlayer : null;
			if (player != null && player.IsYourPlayer &&
			    player.gameObject.activeInHierarchy && player.HealthController?.IsAlive != false)
			{
				var cue = CurrentCue(player);
				bool firstPerson = player.PointOfView == EPointOfView.FirstPerson;
				if (firstPerson ? cue.Active && (cue.Phase < 1f || _localStow.HasSnapshot) : posing || cue.Active)
				{
					_localStow.Draw(player, cue, firstPerson, null);
					return;
				}
			}
		}
		_localStow.Dispose();
	}

	private void LateUpdate()
	{
		if (_session != ArmPoseSync.Session) ResetViews();
		var world = Singleton<GameWorld>.Instance;
		try { DrawLocalStow(world); }
		catch (Exception ex) { _localStow.Dispose(); Warn(ex); }
		if (ArmPoseSync.Send == null) return;
		if (world == null)
		{
			if (_viewers.Count > 0 || _source != null) ResetViews();
			return;
		}
		float now = Time.unscaledTime;
		ArmPoseSync.Drain(_received);
		foreach (var pose in _received)
		{
			if (pose.Owner == world.MainPlayer?.ProfileId) continue;
			if (!_viewers.TryGetValue(pose.Owner, out var peer))
			{
				if (_viewers.Count >= 32) continue;
				_viewers[pose.Owner] = peer = new Peer();
			}
			peer.Accept(pose, now);
		}
		_expired.Clear();
		foreach (var pair in _viewers)
		{
			try { if (pair.Value.Tick(world, now)) continue; }
			catch (Exception ex) { Warn(ex); }
			_expired.Add(pair.Key);
		}
		foreach (var key in _expired)
		{
			_viewers[key].Dispose();
			_viewers.Remove(key);
		}
	}

	private static bool Collar(int i) => i + ArmPose.First is (int)FultonBone.LCollarbone or (int)FultonBone.RCollarbone;

	private static Transform[] Skeleton(Player player)
	{
		var bones = new Transform[FultonSkeleton.Count];
		bones[0] = player.PlayerBones?.Pelvis?.Original;
		if (bones[0] == null) return null;
		for (int i = 1; i < bones.Length; i++)
		{
			var bone = (FultonBone)i;
			bones[i] = bones[(int)FultonSkeleton.Parent(bone)].Find(FultonSkeleton.Name(bone));
			if (bones[i] == null) return null;
		}
		return bones;
	}

	// A short arms-only copy covers the lead-in before the full rig exists.
	// Unbind it first so the full rig never sees an already-remapped mesh.
	private sealed class StowView : IDisposable
	{
		private ExtractionStow _props;
		internal bool HasSnapshot => _props?.HasSnapshot == true;
		private ArmSkin _arms;
		private bool _tried;

		internal void Begin(Player player, SlingCue cue)
		{
			if (!cue.Active) return;
			_props ??= new ExtractionStow();
			_props.Begin(player, cue);
		}

		internal void ReleaseArms()
		{
			_arms?.Dispose();
			_arms = null;
			_tried = false;
		}

		internal void Draw(Player player, SlingCue cue, bool firstPerson, ArmSkin body)
		{
			if (cue.Active && cue.Phase < 1f && body == null)
			{
				if (!_tried)
				{
					_tried = true;
					var bones = Skeleton(player);
					if (bones != null) _arms = ArmSkin.Bind(player, bones, false);
				}
				_arms?.Draw(null, 0f);
			}
			else ReleaseArms();
			var skin = body ?? _arms;
			var chest = skin?.Full == true ? skin.Bones[(int)FultonBone.Spine3] : player.PlayerBones?.Spine3?.Original;
			_props ??= new ExtractionStow();
			_props.Draw(player, chest, cue, firstPerson, skin?.Bones, skin?.Full == true ? 0 : ArmPose.First);
		}

		public void Dispose()
		{
			ReleaseArms();
			_props?.Dispose();
			_props = null;
		}
	}

	private sealed class Peer : IDisposable
	{
		private readonly StowView _stow = new();
		private Player _player;
		private ArmPose _pose;
		private float _at, _nextLookup, _nextRig, _weight;
		private ArmSkin _skin;
		private UplinkArmTabletController _tablet;

		internal void Accept(ArmPose pose, float now)
		{
			if (_pose != null && pose.Number <= _pose.Number) return;
			if (pose.Sling.Active && _pose?.Sling.Id != pose.Sling.Id)
				FireSupportPlugin.LogSource?.LogInfo($"TSC received sling take {pose.Sling.Id}, slot {pose.Sling.Slot} at {pose.Sling.Seconds:F3}s.");
			if (_pose?.Activity != pose.Activity || _pose?.Worn != pose.Worn)
				FireSupportPlugin.LogSource?.LogInfo($"TSC received arm pose {pose.Activity}, wrist equipped={pose.Worn}.");
			_pose = pose;
			_at = now;
		}

		internal bool Tick(GameWorld world, float now)
		{
			float age = now - _at;
			if (age > 6f) return false;
			if (_player == null)
			{
				if (now < _nextLookup) return true;
				_nextLookup = now + .25f;
				foreach (var other in world.AllAlivePlayersList)
				{
					if (other == null || other.IsAI || other.IsYourPlayer || other.ProfileId != _pose.Owner) continue;
					_player = other;
					break;
				}
				if (_player == null) return true;
			}
			if (!_player.gameObject.activeInHierarchy || _player.HealthController?.IsAlive == false) return false;
			var cue = age < .8f ? _pose.Sling.Advance(age) : default;
			_stow.Begin(_player, cue);
			bool moving = _pose.Activity != ArmActivity.Idle && age < .8f;
			if (moving && _skin != null && _skin.Full != _pose.Full)
			{
				_tablet?.Observe(_player, _skin.OriginalForearm, ArmActivity.Idle);
				_skin.Dispose();
				_skin = null;
				_nextRig = _weight = 0f;
			}
			if (moving && _skin == null && now >= _nextRig)
			{
				_stow.ReleaseArms();
				_nextRig = now + .4f;
				var bones = Skeleton(_player);
				if (bones != null) _skin = ArmSkin.Bind(_player, bones, _pose.Full);
				if (_skin != null) FireSupportPlugin.LogSource?.LogInfo($"TSC remote meshes bound, full body={_pose.Full}.");
			}
			_weight = Mathf.MoveTowards(_weight, moving ? 1f : 0f, Time.unscaledDeltaTime / .14f);
			if (_skin != null && _weight > 0f)
			{
				_skin.Draw(moving ? _pose : null, _weight);
				if (moving) Last[_player] = _pose;
			}
			if (cue.Active || (_skin?.Full == true && _weight > 0f))
				_stow.Draw(_player, cue, false, _skin);
			else _stow.Dispose();
			if (_pose.Worn)
			{
				if (_tablet == null)
				{
					var root = new GameObject("TSC observed Wrist Uplink");
					root.transform.SetParent(_player.gameObject.transform, false);
					_tablet = root.AddComponent<UplinkArmTabletController>();
				}
				_tablet.Observe(_player, _weight > 0f ? _skin?.Forearm : _skin?.OriginalForearm, moving && _pose.Screen ? _pose.Activity : ArmActivity.Idle);
			}
			else RemoveTablet();
			if (_weight <= 0f && _skin != null)
			{
				_skin.Dispose();
				_skin = null;
			}
			return true;
		}

		private void RemoveTablet()
		{
			if (_tablet != null)
			{
				_tablet.enabled = false;
				Object.Destroy(_tablet.gameObject);
				_tablet = null;
			}
		}

		public void Dispose()
		{
			_stow.Dispose();
			RemoveTablet();
			_skin?.Dispose();
			_skin = null;
		}
	}

	// Fika continues to own the original transforms and hitboxes.
	private sealed class ArmSkin : IDisposable
	{
		private readonly List<(SkinnedMeshRenderer skin, Transform[] before, Transform[] during)> _links = new();
		private readonly Transform[] _source;
		private readonly Transform[] _copy;
		internal Transform[] Bones => _copy;
		internal readonly bool Full;
		private readonly Player _player;
		private readonly int _first;
		private readonly Vector3[] _place = new Vector3[FultonSkeleton.Count];
		private readonly Quaternion[] _turn = new Quaternion[FultonSkeleton.Count];
		private readonly GameObject _root = new("TSC visual arms");
		private RemotePoseEquipment _equipment;
		internal Transform OriginalForearm => _source[(int)FultonBone.LForearm1];
		internal Transform Forearm => _copy[(int)FultonBone.LForearm1 - _first];

		private ArmSkin(Player player, Transform[] bones, bool full)
		{
			_source = bones;
			_player = player;
			Full = full;
			_first = full ? 0 : ArmPose.First;
			_copy = new Transform[full ? FultonSkeleton.Count : ArmPose.Count];
		}

		internal static ArmSkin Bind(Player player, Transform[] bones, bool full)
		{
			var body = player.PlayerBody;
			if (body?.BodySkins == null) return null;
			var skin = new ArmSkin(player, bones, full);
			try
			{
				skin._root.transform.SetParent(full ? player.gameObject.transform : bones[(int)FultonBone.Ribcage], false);
				var map = new Dictionary<Transform, Transform>();
				for (int i = 0; i < skin._copy.Length; i++)
				{
					Transform src = bones[skin._first + i];
					var t = new GameObject(src.name).transform;
					t.SetParent((full ? i == 0 : Collar(i)) ? skin._root.transform : map[src.parent], false);
					t.localPosition = src.localPosition;
					t.localScale = src.localScale;
					skin._turn[i] = t.localRotation = src.localRotation;
					skin._place[i] = src.localPosition;
					if (full && i == 0)
					{
						t.SetPositionAndRotation(src.position, src.rotation);
						skin._turn[i] = src.rotation;
						skin._place[i] = src.position - player.Position;
					}
					if (full && i == (int)FultonBone.Ribcage) t.localScale = Vector3.one;
					skin._copy[i] = t;
					map.Add(src, t);
				}
				if (full)
				{
					skin._equipment = new RemotePoseEquipment();
					skin._equipment.Bind(player, bones, map);
				}
				// The face, trousers and worn gear are separate renderers. They must
				// use the same pelvis and spine as the sleeves during a full pose.
				foreach (var mesh in player.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
				{
					if (mesh == null) continue;
					var before = mesh.bones;
					var during = (Transform[])before.Clone();
					bool bound = false;
					for (int j = 0; j < before.Length; j++)
					{
						if (before[j] == null) continue;
						if (!map.TryGetValue(before[j], out var visual))
							visual = skin._equipment?.Socket(mesh, before[j], map);
						if (visual == null) continue;
						during[j] = visual;
						bound = true;
					}
					if (!bound) continue;
					skin._links.Add((mesh, before, during));
					mesh.bones = during;
					skin._equipment?.BindRoot(mesh, map);
				}
				if (full && skin._links.Count > 0) Visible[player] = skin._copy;
				if (skin._links.Count > 0) return skin;
				skin.Dispose();
				return null;
			}
			catch
			{
				skin.Dispose();
				throw;
			}
		}

		internal void Draw(ArmPose p, float weight)
		{
			var twist = Quaternion.Inverse(_source[(int)FultonBone.Ribcage].localRotation);
			float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 32f);
			for (int i = 0; i < _copy.Length; i++)
			{
				var source = _source[i + _first];
				if (p != null)
				{
					var q = p.Joints[i];
					var target = new Quaternion(q.X, q.Y, q.Z, q.W).normalized;
					if (!Full && Collar(i)) target = twist * target;
					if (Full)
					{
						var v = p.Places[i];
						_place[i] = Vector3.Lerp(_place[i], new Vector3(v.X, v.Y, v.Z), blend);
					}
					_turn[i] = Quaternion.Slerp(_turn[i], target, blend);
				}
				if (Full && i == 0)
				{
					_copy[i].SetPositionAndRotation(Vector3.Lerp(source.position, _player.Position + _place[i], weight),
						Quaternion.Slerp(source.rotation, _turn[i], weight));
					continue;
				}
				_copy[i].localPosition = Full ? Vector3.Lerp(source.localPosition, _place[i], weight) : source.localPosition;
				_copy[i].localRotation = Quaternion.Slerp(source.localRotation, _turn[i], weight);
			}
			// Joint-by-joint interpolation from the live pose can arc over
			// the head on the first bend. Only correct the visual copy, and
			// finish well before the harness is supposed to go overhead.
			if (Full && p?.Activity == ArmActivity.Fulton && p.Dress >= 0f && p.Dress < 40f)
			{
				var q = p.Facing;
				var facing = new Quaternion(q.X, q.Y, q.Z, q.W).normalized;
				float blendIn = 1f - SlingMotion.Ease(p.Dress, 24f, 40f);
				SlingHands.SettleReach(_copy, facing, true, blendIn);
				SlingHands.SettleReach(_copy, facing, false, blendIn);
			}
			_equipment?.Draw(_player);
		}

		public void Dispose()
		{
			_equipment?.Dispose();
			_equipment = null;
			Last.Remove(_player);
			if (Full) Visible.Remove(_player);
			foreach (var (mesh, before, during) in _links)
			{
				if (mesh == null) continue;
				var current = mesh.bones;
				if (current.Length != during.Length) continue;
				// Preserve any outfit or LOD replacement made during the animation.
				for (int i = 0; i < current.Length; i++)
					if (current[i] == during[i] && before[i] != during[i]) current[i] = before[i];
				mesh.bones = current;
			}
			_links.Clear();
			if (_root != null) Object.Destroy(_root);
		}
	}
}
