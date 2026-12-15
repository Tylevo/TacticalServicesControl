using EFT;
using EFT.Vehicle;
using System;
using UnityEngine;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// One player-selected kit action. Return control after the pull and after fitting.
/// The final clip may flow into the brace if the pilot is already on final approach.
/// </summary>
internal sealed class FultonSuitUp
{
	private enum Stage
	{
		/// <summary>Hands clearing before the interaction, with movement held at the current stance.</summary>
		Settling,
		/// <summary>Round 23: the launch pull is posing the body.</summary>
		Pulling,
		/// <summary>The timeline is posing the body.</summary>
		Running,
		/// <summary>Round 23: the clip-in at the kit is posing the body, after the suit-up.</summary>
		Clipping,
		/// <summary>Done, the harness on: held at the kit until the brace.</summary>
		Holding,
		/// <summary>Done, the harness on: handed back (the brace is far off).</summary>
		HandedBack,
		/// <summary>Over: the brace took over, or the pickup ended.</summary>
		Ended,
	}

	private static readonly Collider[] s_overlaps = new Collider[16];

	private readonly Player _player;
	private readonly FultonPlayerCarrier _carrier;
	private readonly FultonDangleRig _rig;
	private readonly FultonHarnessProp _harness;
	private readonly Vector3 _spot;
	private readonly Quaternion _facing;
	private readonly Vector3 _kitGround;
	private readonly float _leadSeconds;
	private readonly float _takenAt;
	private float _timelineStart = -1f;
	private float _pickupExtra;
	private int _nextSound;
	private readonly AudioSource _cloth;
	private Stage _stage;
	/// <summary>Round 23: the kit and the brace point (the clip-in's clip is the one on the side nearest it), and whether this begins with the launch pull.</summary>
	private readonly FultonKitProp _kit;
	private readonly bool _pull;
	private readonly FultonLaunchPull _pullMotion = new();
	private readonly FultonClipMotion _clipMotion = new();
	private bool _yanked;
	private int _clip = -1;
	private bool _clipTaken;
	private bool _clicked;
	private bool _clickToSay;

	private FultonSuitUp(Player player, FultonPlayerCarrier carrier, FultonDangleRig rig, FultonHarnessProp harness, FultonKitProp kit, Vector3 spot,
		Quaternion facing, Vector3 bracePoint, float clock, bool pull)
	{
		_player = player;
		_carrier = carrier;
		_rig = rig;
		_harness = harness;
		_kit = kit;
		_spot = spot;
		_facing = facing;
		_kitGround = kit.Position;
		// One spatial source per harness. All short clips are shared for the raid.
		if (!pull && harness?.Root != null)
		{
			HarnessFoley.Prepare();
			_cloth = HoistSounds.CreateSource(harness.Root, .69f, .6f, 14f);
		}
		_pull = pull;
		_leadSeconds = FultonSuitUpPolicy.MinLeadSeconds;
		_takenAt = clock;
		_stage = Stage.Settling;
		PullLaunchAt = pull ? FultonLaunchPullPolicy.LaunchAfter(clock + _leadSeconds) : float.NaN;
	}

	/// <summary>
	/// Round 23: when the kit launches after the player's pull (the pickup's clock), while this has the pull to do or is doing
	/// it, and on after it once it was armed; NaN when this has no pull (or it could not be posed: the kit launches by itself).
	/// </summary>
	public float PullLaunchAt { get; private set; }

	/// <summary>Round 23: the carabiner is in the D-ring (the clip-in at the kit clicked): the brace finds the player clipped in.</summary>
	public bool ClippedIn => _clicked;
	internal bool HandedBack => _stage is Stage.HandedBack or Stage.Holding or Stage.Ended;

	/// <summary>Round 23: true once, the first time it is asked after the clip-in at the kit clicked (the pickup says so).</summary>
	public bool TakeClickedIn()
	{
		bool say = _clickToSay;
		_clickToSay = false;
		return say;
	}

	/// <summary>
	/// The spot beside <paramref name="kit"/> the suit-up is done from (on the ground, on the canister's arming-panel side)
	/// and the way it faces, or false and why it cannot be used: the authored kit only, the ground there near the
	/// kit's and not too steep, nothing solid between the canister and the spot, and room to stand, bend over it and
	/// lift the harness over the head.
	/// </summary>
	public static bool TryPlace(FultonKitProp kit, Player player, out Vector3 spot, out Quaternion facing, out string why)
	{
		spot = Vector3.zero;
		facing = Quaternion.identity;
		why = null;
		if (kit?.Root == null || !kit.IsAuthored)
		{
			why = "the kit is not the authored one";
			return false;
		}

		Transform t = kit.Root.transform;
		Vector3 kitGround = t.position;
		NVector3 local = FultonDonning.SpotInKit;
		Vector3 above = t.TransformPoint(new Vector3(local.X, local.Y, local.Z));
		Quaternion turned = t.rotation * ToU(FultonDonning.FacingInKit);
		facing = Quaternion.Euler(0f, turned.eulerAngles.y, 0f);
		if (!FultonSiteValidator.TryFindGround(above + Vector3.up * 0.3f, out Vector3 ground, out Vector3 normal))
		{
			why = "no ground beside the kit";
			return false;
		}

		if (Mathf.Abs(ground.y - kitGround.y) > FultonSuitUpPolicy.MaxSpotStep)
		{
			why = $"the ground beside the kit is {ground.y - kitGround.y:+0.00;-0.00} m from the kit's";
			return false;
		}

		if (Vector3.Angle(normal, Vector3.up) > FultonSuitUpPolicy.MaxSpotSlope)
		{
			why = $"the ground beside the kit slopes {Vector3.Angle(normal, Vector3.up):0} degrees";
			return false;
		}

		spot = ground;
		int mask = FultonSiteValidator.ObstacleMask;
		Vector3 mouth = kitGround + Vector3.up * 0.6f;
		if (Physics.Linecast(mouth, spot + Vector3.up * 0.6f, out RaycastHit wall, mask, QueryTriggerInteraction.Ignore) && !IsPlayers(wall.collider, player))
		{
			why = $"'{wall.collider.name}' between the kit and the spot beside it";
			return false;
		}

		Vector3 middle = spot + facing * Vector3.forward * FultonSuitUpPolicy.RoomForward;
		int count = Physics.OverlapCapsuleNonAlloc(middle + Vector3.up * FultonSuitUpPolicy.RoomBottom, middle + Vector3.up * FultonSuitUpPolicy.RoomTop,
			FultonSuitUpPolicy.RoomRadius, s_overlaps, mask, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < count; i++)
		{
			Collider hit = s_overlaps[i];
			s_overlaps[i] = null;
			if (hit != null && !IsPlayers(hit, player))
			{
				why = $"no room beside the kit ('{hit.name}')";
				for (int j = i + 1; j < count; j++)
				{
					s_overlaps[j] = null;
				}

				return false;
			}
		}

		return true;
	}

	/// <summary>What the player is busy with that the suit-up must not take them from (null: nothing).</summary>
	public static string Busy(Player player)
	{
		try
		{
			if (UavPhoneHotkeyController.IsAnyPhonePresentationActive || UavDeviceActivationController.IsActive)
			{
				return "the uplink is in your hand";
			}

			if (player.IsInventoryOpened)
			{
				return "your inventory is open";
			}

			if (player.BtrState != EPlayerBtrState.Outside)
			{
				return "you are in a vehicle";
			}

			if (player.MovementContext != null && player.MovementContext.IsInPronePose)
			{
				return "you are prone";
			}

			// Nothing the hands are doing is taken from them: the suit-up waits (the weapon is put away when it starts).
			Player.AbstractHandsController hands = player.HandsController;
			switch (hands)
			{
				case Player.MedsController:
					return "you are using a medical item";
				case Player.BaseGrenadeHandsController:
					return "you have a grenade in hand";
				case Player.QuickUseItemController or Player.QuickKnifeKickController:
					return "your hands are busy";
				case Player.FirearmController firearm when firearm.IsTriggerPressed:
					return "you are firing";
			}

			if (hands != null && hands.IsAiming)
			{
				return "you are aiming";
			}

			if (hands != null && hands.IsInInteractionStrictCheck())
			{
				return "your hands are busy";
			}

			return null;
		}
		catch (Exception ex)
		{
			return $"your state cannot be read ({ex.Message})";
		}
	}

	/// <summary>
	/// Validate the stance again at acquisition. The motion origin is a reach target only.
	/// </summary>
	public static FultonSuitUp Start(Player player, FultonPlayerCarrier carrier, FultonDangleRig rig, FultonHarnessProp harness, FultonKitProp kit,
		Vector3 spot, Quaternion facing, Vector3 bracePoint, float clock, out string why, int clip = -1)
	{
		why = null;
		if (!FultonApproach.Close(player, spot))
		{
			why = "step closer to the kit";
			return null;
		}
		if (!carrier.TryAcquire(player, out string error))
		{
			why = $"the player could not be taken ({error})";
			return null;
		}

		var suitUp = new FultonSuitUp(player, carrier, rig, harness, kit, spot, facing, bracePoint, clock, pull: false) { _clip = clip };
		FireSupportPlugin.LogSource?.LogInfo(
			$"TSC Fulton {(clip >= 0 ? "clip" : "suit-up")} at {clock:0.00}s: feet planted, reach {Vector3.Distance(Flat(player.Position), Flat(spot)):0.00} m, motion at {clock + suitUp._leadSeconds:0.00}s.");
		return suitUp;
	}

	/// <summary>Keep the player at the handle and start the launch after the hands are clear.</summary>
	public static FultonSuitUp StartPull(Player player, FultonPlayerCarrier carrier, FultonDangleRig rig, FultonHarnessProp harness, FultonKitProp kit,
		Vector3 spot, Quaternion facing, Vector3 bracePoint, float clock, out string why)
	{
		why = null;
		if (!FultonApproach.Close(player, spot))
		{
			why = "step closer to the kit";
			return null;
		}
		if (!carrier.TryAcquire(player, out string error))
		{
			why = $"the player could not be taken ({error})";
			return null;
		}

		var pull = new FultonSuitUp(player, carrier, rig, harness, kit, spot, facing, bracePoint, clock, pull: true);
		FireSupportPlugin.LogSource?.LogInfo(
			$"TSC Fulton launch at {clock:0.00}s: feet planted, reach {Vector3.Distance(Flat(player.Position), Flat(spot)):0.00} m, launch at {pull.PullLaunchAt:0.00}s.");
		return pull;
	}

	/// <summary>Every frame of the pickup before the brace (<paramref name="braceTime"/> on the pickup's clock).</summary>
	public void Tick(float clock, float braceTime)
	{
		switch (_stage)
		{
			case Stage.Settling:
			{
				float t = clock - _takenAt;
				if (t >= _leadSeconds)
				{
					if (_clip >= 0)
					{
						if (!_kit.ClipTaken && _rig.BeginMotion(_clipMotion, _kit.MotionKit(_spot, _facing, _clip), _harness, _spot, _facing))
						{
							BeginClipIn(_clip, clock, braceTime);
						}
						else
						{
							HandBack();
							_stage = Stage.Ended;
						}

						return;
					}

					bool posed = _pull
						? _rig.BeginMotion(_pullMotion, _kit.MotionKit(_spot, _facing, -1), _harness, _spot, _facing)
						: _rig.BeginDonning(_harness, _spot, _facing, _kitGround);
					if (!posed)
					{
						FireSupportPlugin.LogSource?.LogWarning(_pull
							? "TSC Fulton launch pull: the body cannot be posed; the kit launches by itself."
							: "TSC Fulton suit-up: the body cannot be posed; the harness goes on at the brace.");
						PullLaunchAt = float.NaN;
						HandBack();
						_stage = Stage.Ended;
						return;
					}

					_timelineStart = clock;
					_pickupExtra = _pull ? 0f : PickupTime(clock, braceTime);
					_nextSound = 0;
					_stage = _pull ? Stage.Pulling : Stage.Running;
				}

				break;
			}
			case Stage.Pulling:
				TickPull(clock);
				break;
			case Stage.Running:
			{
				bool dressing = HasDressing;
				float time = dressing ? FultonDressing.Clock(clock - _timelineStart, _pickupExtra)
					: FultonCaseMotion.Clock(clock - _timelineStart, _pickupExtra);
				_kit.HarnessCase?.Open(time);
				_rig.SetDonTime(time);
				FultonDonSound sound;
				while (dressing ? FultonDressing.NextSound(time, ref _nextSound, out sound)
					: FultonDonning.NextSound(time, ref _nextSound, out sound))
				{
					Play(sound);
				}

				if (!_rig.IsDonning)
				{
					// The rig stopped it (it failed): the harness is on; the player waits as after a finished one.
					Finish(clock, braceTime, "the pose stopped early");
					return;
				}

				if (time >= FultonDonning.Duration)
				{
					_rig.EndDonning("the suit-up is done");
					Finish(clock, braceTime, null);
				}

				break;
			}
			case Stage.Clipping:
				TickClipIn(clock, braceTime);
				break;
			case Stage.Holding:
				if (!FultonSuitUpPolicy.HoldsForBrace(clock, braceTime))
				{
					// The brace moved off (a go-around): the player is theirs again until then, wearing the harness.
					FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton suit-up: the brace is {braceTime - clock:0.0} s off now; the player is handed back until then.");
					HandBack();
					_stage = Stage.HandedBack;
				}

				break;
		}
	}

	private bool HasDressing => _kit?.HarnessCase != null && FultonRescueHarness.Dressing != null;

	private float PickupTime(float clock, float braceTime) => _kit?.HarnessCase == null ? 0f :
		Mathf.Clamp(FultonClipInPolicy.LatestStart(braceTime) - clock - FultonClipInPolicy.FromSuitUpAt - .08f,
			0f, HasDressing ? FultonDressing.Extra : FultonCaseMotion.Extra);

	private void TickPull(float clock)
	{
		float time = clock - _timelineStart;
		_rig.SetDonTime(time);
		_kit.SetHandlePulled(FultonLaunchPull.HandleOutAt(time));
		if (!_yanked && time >= FultonLaunchPull.YankFrom)
		{
			_yanked = true;
			AudioSource clack = FultonSounds.Play(_kit.Root, FultonSounds.BuckleClick, 0.9f, 0.8f, 20f);
			if (clack != null)
			{
				clack.pitch = 0.72f;
			}
		}

		if (!_rig.IsDonning)
		{
			// The rig stopped it (it failed): the charge is armed all the same, at its time.
			_kit.SetHandlePulled(FultonLaunchPull.PullOut);
			FireSupportPlugin.LogSource?.LogInfo("TSC Fulton launch pull stopped early; the player is handed back, the kit launches at its time.");
			HandBack();
			_stage = Stage.HandedBack;
			return;
		}

		if (time >= FultonLaunchPull.Seconds)
		{
			_rig.EndDonning("the launch pull is done");
			HandBack();
			_stage = Stage.HandedBack;
		}
	}

	private void BeginClipIn(int clip, float clock, float braceTime)
	{
		_clip = clip;
		_timelineStart = clock;
		_stage = Stage.Clipping;
		FireSupportPlugin.LogSource?.LogInfo(
			$"TSC Fulton clip-in at the kit from {clock:0.00}s: the clip on side {clip + 1} of the kit (on the spot's side, nearest the brace point), " +
			$"clicked in at {clock + FultonClipMotion.ClickAt:0.00}s, over at {clock + FultonClipMotion.Seconds:0.00}s, the brace at {braceTime:0.00}s.");
	}

	/// <summary>
	/// Round 23: the clip-in at the kit: the clip off the can as the hand takes it (the kit's own hidden, the harness's shown in
	/// the hand: the rig places it), the click as it goes into the D-ring, then the player waits at the kit as after the suit-up.
	/// </summary>
	private void TickClipIn(float clock, float braceTime)
	{
		float time = clock - _timelineStart;
		_rig.SetDonTime(time);
		if (!_clipTaken && FultonClipMotion.Taken(time))
		{
			_clipTaken = true;
			_kit.TryTakeClip(_clip, out _, out _);
			HarnessFoley.Play(_cloth, HarnessTake.Gate);
		}

		if (!_clicked && FultonClipMotion.Seated(time))
		{
			_clicked = true;
			_clickToSay = true;
			FultonSounds.Play(_harness.Root, FultonSounds.CarabinerClick, 0.9f, 0.6f, 25f, 0.7f);
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton clip-in at the kit: clicked into the D-ring at {clock:0.00}s.");
		}

		if (!_rig.IsDonning)
		{
			Finish(clock, braceTime, "the pose stopped early");
			return;
		}

		if (time >= FultonClipMotion.Seconds)
		{
			_rig.EndDonning("the clip-in is done");
			Finish(clock, braceTime, null);
		}
	}

	/// <summary>The brace takes over (the player stays taken when held; a suit-up still running is finished at once, the harness on).</summary>
	public void EndForBrace()
	{
		if ((_stage is Stage.Pulling or Stage.Running or Stage.Clipping) && _rig.IsDonning)
		{
			_rig.EndDonning("the brace came first");
		}

		if (_clicked)
		{
			// In the ring: let go there (the clip-in may have been cut short by the brace).
			_harness?.SeatClip();
		}

		_stage = Stage.Ended;
	}

	/// <summary>The pickup ended some other way: nothing more is driven (the pickup releases the player and the harness itself).</summary>
	public void Abandon()
	{
		_stage = Stage.Ended;
	}

	private void Finish(float clock, float braceTime, string why)
	{
		bool hold = _clicked && FultonSuitUpPolicy.HoldsForBrace(clock, braceTime);
		FireSupportPlugin.LogSource?.LogInfo(
			$"TSC Fulton suit-up over at {clock:0.00}s{(why != null ? $" ({why})" : string.Empty)}, the harness on{(_clicked ? " and clipped in" : string.Empty)}; " +
			$"the brace in {braceTime - clock:0.0} s: {(hold ? "the player waits at the kit" : "the player is handed back until then")}.");
		if (hold)
		{
			_stage = Stage.Holding;
			return;
		}

		HandBack();
		_stage = Stage.HandedBack;
	}

	private void HandBack()
	{
		try
		{
			_carrier.Release(restoreHands: _player != null && _player.HealthController != null && _player.HealthController.IsAlive);
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton suit-up hand-back was incomplete: {ex.Message}");
		}
	}

	private void Play(FultonDonSound sound)
	{
		int index = _nextSound - 1;
		HarnessFoley.Play(_cloth, HasDressing ? FultonDressing.TakeAt(index) : LegacyTake(sound, index));
	}

	// The older six-event animation has two contacts in each category.
	private static HarnessTake LegacyTake(FultonDonSound sound, int index) => sound switch
	{
		FultonDonSound.Buckle => index == 2 ? HarnessTake.LeftSnap : HarnessTake.RightSnap,
		FultonDonSound.Cinch => index == 4 ? HarnessTake.PullLeft : HarnessTake.PullRight,
		_ => index == 0 ? HarnessTake.Grip : HarnessTake.Shoulder
	};

	private static bool IsPlayers(Collider collider, Player player) =>
		collider != null && player != null && ReferenceEquals(collider.GetComponentInParent<Player>(), player);

	private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

	private static Quaternion ToU(NQuaternion q) => new(q.X, q.Y, q.Z, q.W);

	private static Vector3 ToU(NVector3 v) => new(v.X, v.Y, v.Z);

	private static NVector3 ToN(Vector3 v) => new(v.x, v.y, v.z);
}
