using System;
using System.Numerics;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// Where the kit is in a standing motion's frame (round 23): its ground point and turn there, and, in the kit's own frame
/// (Unity axes, the payload's anchors), the launch handle's grip and the way it pulls out, and the clip the player takes
/// where it hangs. At the suit-up's spot (FultonDonning.SpotInKit) the kit's +X is the motion frame's +Z.
/// </summary>
public sealed class FultonMotionKit
{
	/// <summary>Side of the separate harness case. Zero retains the original motion for older previews.</summary>
	public int CaseSide;

	/// <summary>The kit's ground point under its centre, motion frame.</summary>
	public Vector3 Ground = new(0f, 0f, FultonDonning.KitDistance);

	/// <summary>The kit's frame turned into the motion frame.</summary>
	public Quaternion Turn = Quaternion.Conjugate(FultonDonning.FacingInKit);

	/// <summary>The launch handle's T-bar where the hand takes it (its middle; the bar along the kit's Z), kit frame (ANCHOR_LaunchGrip).</summary>
	public Vector3 HandleGrip = new(-0.271f, 0.535f, -0.036f);

	/// <summary>The way the handle pulls out of its housing, kit frame (straight out of the arming panel, -X).</summary>
	public Vector3 HandleOut = -Vector3.UnitX;

	/// <summary>The clip the player takes: its carabiner's lower bow and turn as it hangs on the can (ANCHOR_ClipRestN), kit frame.</summary>
	public Vector3 ClipRest = new(-0.1598f, 0.4495f, -0.1598f);
	public Quaternion ClipRestTurn = new(0f, 0.3827f, 0f, 0.9239f);

	public Vector3 Point(Vector3 kit) => Ground + Vector3.Transform(kit, Turn);

	public Vector3 Direction(Vector3 kit) => Vector3.Transform(kit, Turn);

	public Quaternion Rotation(Quaternion kit) => Quaternion.Normalize(Turn * kit);

	/// <summary>Which side of the body the clip hangs on, seen from the spot: +1 right, -1 left.</summary>
	public float ClipSide => Point(ClipRest).X >= 0f ? 1f : -1f;

	/// <summary>The kit on level ground ahead of the spot as the suit-up has it, the clip on <paramref name="side"/> (+1: front right, clip 3; -1: front left, clip 2).</summary>
	public static FultonMotionKit Level(float side = 1f) => new()
	{
		ClipRest = new Vector3(-0.1598f, 0.4495f, side >= 0f ? -0.1598f : 0.1598f),
		ClipRestTurn = side >= 0f ? new Quaternion(0f, 0.3827f, 0f, 0.9239f) : new Quaternion(0f, 0.9239f, 0f, 0.3827f),
	};
}

/// <summary>What the first, arms-free solve of a frame found of the body (motion frame), for the hands' and eyes' targets.</summary>
public readonly struct FultonMotionBody
{
	public FultonMotionBody(Vector3 shoulderLeft, Vector3 shoulderRight, Vector3 hipLeft, Vector3 hipRight, Vector3 kneeLeft, Vector3 kneeRight)
	{
		ShoulderLeft = shoulderLeft;
		ShoulderRight = shoulderRight;
		HipLeft = hipLeft;
		HipRight = hipRight;
		KneeLeft = kneeLeft;
		KneeRight = kneeRight;
	}

	/// <summary>The upper arms', thighs' and calves' origins: the shoulders, the hips and the knees.</summary>
	public Vector3 ShoulderLeft { get; }
	public Vector3 ShoulderRight { get; }
	public Vector3 HipLeft { get; }
	public Vector3 HipRight { get; }
	public Vector3 KneeLeft { get; }
	public Vector3 KneeRight { get; }

	public Vector3 Shoulder(bool left) => left ? ShoulderLeft : ShoulderRight;

	/// <summary>From the solved skeleton: the bones' world positions (FultonBodyOutput.WorldPosition).</summary>
	public static FultonMotionBody From(Vector3[] world) => new(world[(int)FultonBone.LUpperarm], world[(int)FultonBone.RUpperarm],
		world[(int)FultonBone.LThigh1], world[(int)FultonBone.RThigh1], world[(int)FultonBone.LCalf], world[(int)FultonBone.RCalf]);
}

/// <summary>How a standing motion has the harness.</summary>
public enum FultonMotionHarness
{
	/// <summary>In the hands and then onto the body (the suit-up: FultonDonning.HeldPlacement and Worn).</summary>
	Handled,
	/// <summary>On the body all along, buckled up (the clip-in).</summary>
	Worn,
	/// <summary>Still packed in the kit (the launch pull, before the balloon is out).</summary>
	Packed,
}

/// <summary>
/// A motion at the kit the rig poses the whole standing body through (round 23: the suit-up, the launch pull and the
/// clip-in), as a timeline of authored keys sampled into a <see cref="FultonDonFrame"/> in the motion's own frame (the
/// spot on the ground, +Z toward the kit), with each hand's target and the head's look worked out once the body is
/// solved without the arms. Pure: the plugin (FultonDangleRig), the tests and plan-export --motion sample the same.
/// </summary>
public abstract class FultonStandingMotion
{
	public abstract string Name { get; }
	public abstract float Duration { get; }

	/// <summary>From when the hands' distance from what they hold counts toward the log's worst (they are on their way before).</summary>
	public abstract float GripsCountFrom { get; }

	public abstract FultonMotionHarness Harness { get; }

	public abstract void Sample(float time, FultonMotionKit kit, FultonDonFrame frame);

	public abstract FultonGrip HandAt(FultonDonFrame frame, bool left, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn,
		in FultonMotionBody body, FultonMotionKit kit);

	public abstract Vector3 LookDirection(FultonDonFrame frame, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, Vector3 eye,
		Vector3 ahead, in FultonMotionBody body, FultonMotionKit kit);

	/// <summary>The stage at <paramref name="time"/> (for the log).</summary>
	public abstract string Stage(float time);

	/// <summary>
	/// What the motion does with the harness's carabiner at <paramref name="time"/> (the clip-in): nothing, still on the can,
	/// in the hand at <paramref name="position"/>, <paramref name="rotation"/> (its lower bow, motion frame), or seated in the ring.
	/// </summary>
	public virtual FultonClipPlace ClipAt(float time, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, FultonMotionKit kit,
		out Vector3 position, out Quaternion rotation)
	{
		position = default;
		rotation = Quaternion.Identity;
		return FultonClipPlace.None;
	}

	/// <summary>The motions, each once (no allocation per frame).</summary>
	public static readonly FultonStandingMotion SuitUp = new FultonSuitUpMotion();
}

/// <summary>Where a standing motion has the harness's carabiner (<see cref="FultonStandingMotion.ClipAt"/>).</summary>
public enum FultonClipPlace
{
	/// <summary>The motion leaves it alone.</summary>
	None,
	/// <summary>Still hanging on the can (the harness's own is hidden).</summary>
	OnKit,
	/// <summary>In the hand, on its way to the ring (or being tugged in it).</summary>
	Carried,
	/// <summary>In the ring, let go.</summary>
	Seated,
}

/// <summary>The suit-up (round 11, <see cref="FultonDonning"/>) as a standing motion: its own keys, unchanged.</summary>
public sealed class FultonSuitUpMotion : FultonStandingMotion
{
	public override string Name => "suit-up";
	public override float Duration => FultonDonning.Duration;
	public override float GripsCountFrom => FultonDonning.GrabAt;
	public override FultonMotionHarness Harness => FultonMotionHarness.Handled;

	public override void Sample(float time, FultonMotionKit kit, FultonDonFrame frame)
	{
		FultonDonning.Sample(time, new FultonDonContext(kit.Ground), frame);
		if (kit.CaseSide != 0) FultonCaseMotion.Reach(frame, kit);
	}

	public override FultonGrip HandAt(FultonDonFrame frame, bool left, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn,
		in FultonMotionBody body, FultonMotionKit kit)
	{
		if (kit.CaseSide != 0 && frame.Time < FultonDonning.OutAt)
			return FultonCaseMotion.Hand(frame, left, kit, body);
		return FultonDonning.HandAt(frame, left, parts, harnessAt, harnessTurn, body.Shoulder(left));
	}

	public override Vector3 LookDirection(FultonDonFrame frame, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, Vector3 eye,
		Vector3 ahead, in FultonMotionBody body, FultonMotionKit kit)
	{
		Vector3 mouth = kit.Ground + new Vector3(0f, FultonDonning.MouthHeight, 0f);
		var gaze = FultonDonning.LookDirection(frame, parts, harnessAt, harnessTurn, eye, ahead, mouth);
		return kit.CaseSide != 0 && frame.Time < FultonDonning.OutAt
			? FultonCaseMotion.Look(frame, kit, eye, gaze) : gaze;
	}

	public override string Stage(float time) =>
		time < FultonDonning.GrabAt ? "reaching into the kit" :
		time < FultonDonning.OutAt ? "lifting the harness out" :
		time < FultonDonning.OnShouldersAt ? "putting it over the head" :
		time < FultonDonning.ClickRightAt ? "buckling the sides" :
		time < FultonDonning.RingAt - 0.1f ? "cinching it" :
		time < FultonDonning.Duration - FultonDonning.OutSeconds ? "checking the D-ring" : "done, hands back to EFT";
}

/// <summary>
/// The right hand pulls the red T-handle while the left hand braces against the thigh.
/// The launch sequence waits for the handle to reach full travel at <see cref="ArmedAt"/>,
/// then fires the balloon <see cref="HissSeconds"/> later as the player stands up.
/// </summary>
public sealed class FultonLaunchPull : FultonStandingMotion
{
	/// <summary>The pull, its in-blend and its hand-back (from the moment the suit-up can follow it straight on: the balloon out).</summary>
	public const float Seconds = 2.3f;
	public const float InSeconds = 0.35f;
	public const float OutSeconds = 0.55f;
	/// <summary>The right hand closes on the bar here; the yank from here to <see cref="ArmedAt"/>; the hand lets go here.</summary>
	public const float GrabAt = 0.8f;
	public const float YankFrom = 0.97f;
	public const float ArmedAt = 1.09f;
	public const float LetGoAt = 1.32f;
	/// <summary>How far the handle comes out of its housing on its cable, m.</summary>
	public const float PullOut = 0.07f;
	/// <summary>From the charge armed to the launch: its hiss as it builds, s (the end of the kit's 2 s hiss clip).</summary>
	public const float HissSeconds = 0.5f;
	/// <summary>The kit launches this long after the pull's timeline starts.</summary>
	public const float LaunchAfter = ArmedAt + HissSeconds;

	private static readonly FultonKeyTrack Weight = new((0f, 0f), (InSeconds, 1f), (Seconds - OutSeconds, 1f), (Seconds, 0f));
	/// <summary>The squat to the panel: the pelvis down and back, the hips hinged, the back curled, the shoulders forward.</summary>
	// Sit back on the heels so the eye stays on the player's side of the lid. The
	// right shoulder takes the slack first, then the hips follow the pull.
	private static readonly FultonKeyTrack Drop = new((.08f, 0f), (.72f, .29f), (YankFrom, .30f), (ArmedAt, .31f),
		(LetGoAt, .308f), (1.435f, .30f), (1.8f, .066f), (2.08f, 0f));
	private static readonly FultonKeyTrack Back = new((.08f, 0f), (.72f, .18f), (YankFrom, .18f),
		(ArmedAt + .05f, .211f), (LetGoAt, .194f), (1.95f, 0f));
	private static readonly FultonKeyTrack Tilt = new((.08f, 0f), (.72f, 16f), (YankFrom, 17f), (ArmedAt, 14f), (LetGoAt, 14f), (1.95f, 0f));
	private static readonly FultonKeyTrack Flex = new((.08f, 0f), (.72f, 13f), (YankFrom, 14f), (ArmedAt, 12f), (LetGoAt, 12f), (2f, 0f));
	private static readonly FultonKeyTrack Forward = new((0.08f, 0f), (0.72f, 9f), (YankFrom, 10f), (ArmedAt, 6f), (LetGoAt, 5f), (2.1f, 0f));
	/// <summary>The shoulders hunch at the bang (it comes <see cref="HissSeconds"/> after the arming, as the body straightens).</summary>
	private static readonly FultonKeyTrack Raise = new((ArmedAt + HissSeconds - 0.02f, 0f), (ArmedAt + HissSeconds + 0.08f, 9f), (Seconds, 3f));
	private static readonly FultonKeyTrack Handle = new((YankFrom, 0f), (YankFrom + .037f, .006f), (ArmedAt, PullOut));
	private static readonly FultonKeyTrack CurlRight = new((0f, 0.2f), (GrabAt - 0.1f, 0.25f), (GrabAt + 0.02f, 0.45f), (GrabAt + FultonDonning.CurlAfterLanding, 1f),
		(LetGoAt, 1f), (LetGoAt + 0.12f, 0.3f), (Seconds, 0.25f));
	private static readonly FultonKeyTrack CurlLeft = new((0f, 0.2f), (0.62f, 0.2f), (0.7f, 0.35f), (Seconds, 0.3f));
	private static readonly FultonKeyTrack LookWeight = new((0f, 0f), (0.3f, 1f), (Seconds - 0.45f, 1f), (Seconds, 0f));

	public override string Name => "launch pull";
	public override float Duration => Seconds;
	public override float GripsCountFrom => GrabAt;
	public override FultonMotionHarness Harness => FultonMotionHarness.Packed;

	public override void Sample(float time, FultonMotionKit kit, FultonDonFrame frame)
	{
		float t = Math.Clamp(time, 0f, Seconds);
		frame.Time = t;
		frame.Weight = Weight.At(t);
		FultonMotionKeys.Stance(frame, t, Drop.At(t), Back.At(t), Tilt.At(t), Flex.At(t), Raise.At(t), Forward.At(t), 0.55f);
		frame.HandlePull = Handle.At(t);
		FultonMotionKeys.Packed(frame);
		// The right hand to the handle from the start (it reaches as the body squats), off it at the let-go to hang at the side
		// as the body straightens; the left on its thigh while squatting, then hanging too.
		frame.HoldRight = t < LetGoAt ? FultonDonHold.LaunchHandle : FultonDonHold.Hang;
		frame.NextRight = frame.HoldRight;
		frame.MoveRight = 0f;
		if (t >= LetGoAt && t < LetGoAt + 0.42f)
		{
			frame.HoldRight = FultonDonHold.LaunchHandle;
			frame.NextRight = FultonDonHold.Hang;
			frame.MoveRight = FultonMotionKeys.Smooth((t - LetGoAt) / 0.42f);
		}

		const float LeftOff = LetGoAt + 0.05f;
		frame.HoldLeft = t < LeftOff + 0.45f ? FultonDonHold.Thigh : FultonDonHold.Hang;
		frame.NextLeft = frame.HoldLeft;
		frame.MoveLeft = 0f;
		if (t >= LeftOff && t < LeftOff + 0.45f)
		{
			frame.NextLeft = FultonDonHold.Hang;
			frame.MoveLeft = FultonMotionKeys.Smooth((t - LeftOff) / 0.45f);
		}
		frame.CurlRight = CurlRight.At(t);
		frame.CurlLeft = CurlLeft.At(t);
		frame.ThumbRight = Math.Min(1f, frame.CurlRight + 0.1f);
		frame.ThumbLeft = 0.25f;
		frame.ElbowRight = Vector3.Normalize(new Vector3(0.85f, -0.75f, -0.6f));
		frame.ElbowLeft = Vector3.Normalize(new Vector3(-1f, -0.35f, -0.2f));
		// At the handle, then the mouth as the charge hisses, then up after the balloon at the bang.
		const float UpFrom = LaunchAfter + .09f;
		const float Follow = .31f;
		frame.Look = t < 1.39f ? FultonDonLook.LaunchHandle : t < UpFrom + Follow ? FultonDonLook.Kit : FultonDonLook.Balloon;
		frame.NextLook = frame.Look;
		frame.LookMove = 0f;
		if (t >= 1.12f && t < 1.39f)
		{
			frame.NextLook = FultonDonLook.Kit;
			frame.LookMove = FultonMotionKeys.Smooth((t - 1.12f) / .27f);
		}
		else if (t >= UpFrom && t < UpFrom + Follow)
		{
			frame.NextLook = FultonDonLook.Balloon;
			frame.LookMove = FultonMotionKeys.Smooth((t - UpFrom) / Follow);
		}

		frame.LookWeight = LookWeight.At(t);
	}

	/// <summary>The T-bar's middle where it is this frame (pulled out <paramref name="pull"/> m), motion frame.</summary>
	public static Vector3 HandleAt(FultonMotionKit kit, float pull) => kit.Point(kit.HandleGrip + kit.HandleOut * pull);

	/// <summary>How far the handle is out of its housing at <paramref name="time"/>, m (it stays out on its cable after the pull).</summary>
	public static float HandleOutAt(float time) => Handle.At(Math.Clamp(time, 0f, Seconds));

	public override FultonGrip HandAt(FultonDonFrame frame, bool left, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn,
		in FultonMotionBody body, FultonMotionKit kit)
	{
		FultonDonHold now = left ? frame.HoldLeft : frame.HoldRight;
		FultonDonHold next = left ? frame.NextLeft : frame.NextRight;
		float move = left ? frame.MoveLeft : frame.MoveRight;
		FultonGrip from = Target(now, left, frame, body, kit);
		if (move <= 0f || next == now)
		{
			return from;
		}

		FultonGrip released = FultonDonning.Blend(from, Target(next, left, frame, body, kit), move);
		if (!left)
		{
			float clear = 4f * move * (1f - move);
			return new FultonGrip(released.Position + new Vector3(.025f, .067f, -.015f) * clear, released.Rotation);
		}
		return released;
	}

	private static FultonGrip Target(FultonDonHold hold, bool left, FultonDonFrame frame, in FultonMotionBody body, FultonMotionKit kit)
	{
		if (hold == FultonDonHold.Thigh)
		{
			return FultonMotionKeys.OnThigh(left, body);
		}

		if (hold != FultonDonHold.LaunchHandle)
		{
			return FultonMotionKeys.Hanging(left, body);
		}

		// Overhand round the bar, the palm toward the player and a little down, the fingers on along the arm.
		Vector3 bar = HandleAt(kit, frame.HandlePull);
		Vector3 arm = bar - body.Shoulder(left);
		Vector3 fingers = arm.LengthSquared() > 1e-6f ? Vector3.Normalize(arm) : -Vector3.UnitY;
		Vector3 palm = Vector3.Normalize(kit.Direction(kit.HandleOut) - Vector3.UnitY * 0.35f);
		return FultonBodySolver.HandGrip(bar, fingers, palm, left);
	}

	public override Vector3 LookDirection(FultonDonFrame frame, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, Vector3 eye,
		Vector3 ahead, in FultonMotionBody body, FultonMotionKit kit)
	{
		Vector3 Toward(FultonDonLook look)
		{
			Vector3 target = look switch
			{
				FultonDonLook.LaunchHandle => HandleAt(kit, frame.HandlePull) + new Vector3(-.026f, .056f, .064f),
				FultonDonLook.Kit => kit.Ground + new Vector3(0f, FultonDonning.MouthHeight + 0.15f, 0f),
				// Up after the balloon as it shoots out of the mouth: up and out over the kit about 50 degrees (straight up at it
				// arches the whole body back; the eyes do the rest).
				FultonDonLook.Balloon => kit.Ground + new Vector3(0f, FultonDonning.MouthHeight + 2.6f, 0.9f),
				_ => eye + ahead * 4f,
			};
			Vector3 d = target - eye;
			return d.LengthSquared() > 1e-8f ? Vector3.Normalize(d) : ahead;
		}

		Vector3 a = Toward(frame.Look);
		return frame.LookMove <= 0f || frame.NextLook == frame.Look ? a : FultonMotionKeys.Gaze(a, Toward(frame.NextLook), frame.LookMove);
	}

	public override string Stage(float time) =>
		time < GrabAt ? "squatting to the handle" :
		time < YankFrom ? "taking the handle" :
		time < ArmedAt + 0.05f ? "pulling it" :
		time < Seconds - OutSeconds ? "letting go, the charge hissing" : "done, hands back to EFT";
}

/// <summary>
/// The right hand follows <see cref="CarabinerAt"/> from the kit to the chest D-ring.
/// The gate shuts at <see cref="ClickAt"/>. The player checks the latch with two tugs
/// before returning the right hand to the harness. The left hand keeps its grip throughout.
/// </summary>
public sealed class FultonClipMotion : FultonStandingMotion
{
	public const float Seconds = 3.1f;
	public const float InSeconds = 0.35f;
	public const float OutSeconds = 0.42f;
	/// <summary>The right hand leaves its handle for the clip here, closes on the carabiner here, lifts it off the wall, has it in front of the chest, pushes it into the ring.</summary>
	public const float ReachFrom = 0.1f;
	public const float GrabAt = 0.9f;
	public const float TakeAt = 1.0f;
	public const float LiftedAt = 1.2f;
	public const float BeforeRingAt = 1.72f;
	public const float ClickAt = 1.95f;
	/// <summary>Off the wall: the carabiner's way up starts toward this far up and out from where it hangs, m.</summary>
	public const float LiftUp = 0.2f;
	public const float LiftOut = 0.08f;
	/// <summary>The two tugs down its length, m and when.</summary>
	public const float TugDepth = 0.022f;
	public const float TugAt = 2.1f;
	public const float TugAgainAt = 2.3f;
	/// <summary>The hand back on its handle here (it lets the seated carabiner go at <see cref="LetGoAt"/>).</summary>
	public const float LetGoAt = 2.38f;
	public const float HandleAt = 2.75f;
	// Keep the ring in view after the two tugs. The hand uncovers the
	// gate first, the eyes leave it only as the hand returns to the strap.
	internal const float LookUpAt = Seconds - OutSeconds;

	private static readonly FultonKeyTrack Weight = new((0f, 0f), (InSeconds, 1f), (Seconds - OutSeconds, 1f), (Seconds, 0f));
	private static readonly FultonKeyTrack Drop = new((.06f, 0f), (.87f, .26f), (TakeAt, .264f), (1.65f, .02f), (2f, 0f));
	private static readonly FultonKeyTrack Back = new((.06f, 0f), (.87f, .122f), (TakeAt, .124f), (1.65f, 0f));
	private static readonly FultonKeyTrack Across = new((.13f, 0f), (.86f, 1f), (TakeAt, 1f), (1.6f, 0f));
	private static readonly FultonKeyTrack Tilt = new((.1f, 0f), (.82f, 22f), (TakeAt, 22f), (1.7f, 5f), (2.1f, 3f), (2.6f, 0f));
	private static readonly FultonKeyTrack Flex = new((.1f, 0f), (.82f, 16f), (TakeAt, 16f), (1.7f, 8f), (ClickAt, 10f), (2.4f, 6f), (2.9f, 0f));
	private static readonly FultonKeyTrack Forward = new((0.1f, 0f), (0.82f, 9f), (1.7f, 6f), (ClickAt, 9f), (2.5f, 4f), (3.0f, 0f));
	private static readonly FultonKeyTrack Tug = new((2.02f, 0f), (TugAt, TugDepth), (2.18f, 0f), (TugAgainAt, TugDepth * 1.2f), (2.38f, 0f));
	private static readonly FultonKeyTrack CurlHand = new((0f, 0.25f), (GrabAt - 0.1f, 0.3f), (GrabAt + 0.02f, 0.45f), (GrabAt + FultonDonning.CurlAfterLanding, 1f),
		(LetGoAt, 1f), (LetGoAt + 0.1f, 0.45f), (HandleAt - 0.05f, 0.45f), (HandleAt + FultonDonning.CurlAfterLanding, 1f), (Seconds, 0.9f));
	private static readonly FultonKeyTrack LookWeight = new((0f, 0f), (InSeconds, 1f), (2.88f, 1f), (Seconds, 0f));

	public override string Name => "clip-in";
	public override float Duration => Seconds;
	public override float GripsCountFrom => GrabAt;
	public override FultonMotionHarness Harness => FultonMotionHarness.Worn;

	public override void Sample(float time, FultonMotionKit kit, FultonDonFrame frame)
	{
		float t = Math.Clamp(time, 0f, Seconds);
		frame.Time = t;
		frame.Weight = Weight.At(t);
		// The right hand reaches across the chest for a left-side clip. Shift
		// weight over the planted left foot and follow it with that shoulder.
		float across = kit.ClipSide < 0f ? Across.At(t) : 0f;
		FultonMotionKeys.Stance(frame, t, Drop.At(t), Back.At(t), Tilt.At(t) + 4f * across, Flex.At(t) + 1f * across, 0f, Forward.At(t), .45f);
		frame.Pelvis.X -= .112f * across;
		frame.HandlePull = 0f;
		FultonMotionKeys.Worn(frame);
		// The right hand takes the carabiner (the D-ring is on the right chest), the left keeps its handle: off its handle
		// for the clip as the body bends to it, then back onto the handle once the carabiner is in the ring.
		const bool leftTakes = false;
		FultonDonHold taking = t < LetGoAt ? FultonDonHold.Carabiner : FultonDonHold.Grip;
		float move = 0f;
		FultonDonHold now = taking;
		FultonDonHold next = taking;
		if (t < GrabAt)
		{
			now = FultonDonHold.Grip;
			next = FultonDonHold.Carabiner;
			move = FultonDonning.Reach((t - ReachFrom) / (GrabAt - ReachFrom));
		}
		else if (t >= LetGoAt && t < HandleAt)
		{
			now = FultonDonHold.Carabiner;
			next = FultonDonHold.Grip;
			// The last tug has already loaded the hand. Open straight away
			// and take the last few frames to settle onto the strap.
			float u = (t - LetGoAt) / (HandleAt - LetGoAt);
			move = FultonMotionKeys.Smooth(u * (2f - u));
		}

		frame.HoldLeft = leftTakes ? now : FultonDonHold.Grip;
		frame.NextLeft = leftTakes ? next : FultonDonHold.Grip;
		frame.MoveLeft = leftTakes ? move : 0f;
		frame.HoldRight = leftTakes ? FultonDonHold.Grip : now;
		frame.NextRight = leftTakes ? FultonDonHold.Grip : next;
		frame.MoveRight = leftTakes ? 0f : move;
		float curl = CurlHand.At(t);
		frame.CurlLeft = leftTakes ? curl : 1f;
		frame.CurlRight = leftTakes ? 1f : curl;
		frame.ThumbLeft = Math.Min(1f, frame.CurlLeft + 0.1f);
		frame.ThumbRight = Math.Min(1f, frame.CurlRight + 0.1f);
		frame.RingTug = Tug.At(t);
		Vector3 elbowTaking = Vector3.Normalize(new Vector3(0.9f, -0.8f, -0.35f));
		Vector3 elbowHolding = Vector3.Normalize(new Vector3(0.75f, -1f, -0.35f));
		Vector3 taker = new(elbowTaking.X * (leftTakes ? -1f : 1f), elbowTaking.Y, elbowTaking.Z);
		frame.ElbowLeft = leftTakes ? taker : new Vector3(-elbowHolding.X, elbowHolding.Y, elbowHolding.Z);
		frame.ElbowRight = leftTakes ? elbowHolding : taker;
		frame.Look = t < 1.59f ? FultonDonLook.Carabiner : t < Seconds ? FultonDonLook.Ring : FultonDonLook.Ahead;
		frame.NextLook = frame.Look;
		frame.LookMove = 0f;
		if (t >= 1.24f && t < 1.59f)
		{
			frame.NextLook = FultonDonLook.Ring;
			frame.LookMove = FultonMotionKeys.Smooth((t - 1.24f) / .35f);
		}
		else if (t >= LookUpAt && t < Seconds)
		{
			frame.NextLook = FultonDonLook.Ahead;
			frame.LookMove = FultonMotionKeys.Smooth((t - LookUpAt) / OutSeconds);
		}

		frame.LookWeight = LookWeight.At(t);
	}

	/// <summary>
	/// The carabiner this frame (its lower bow and turn, motion frame): on the can until it is taken, lifted off the wall,
	/// swung up in front of the chest and turned upright with its gate to the ring, pushed into its seat in the ring (the
	/// harness at <paramref name="harnessAt"/>, worn), tugged down its length twice and left there.
	/// </summary>
	public static void CarabinerAt(float time, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, FultonMotionKit kit,
		out Vector3 position, out Quaternion rotation)
	{
		Vector3 rest = kit.Point(kit.ClipRest);
		Quaternion restTurn = kit.Rotation(kit.ClipRestTurn);
		Vector3 seat = harnessAt + Vector3.Transform(parts.ClipSeat.Position, harnessTurn);
		Quaternion seatTurn = Quaternion.Normalize(harnessTurn * parts.ClipSeat.Rotation);
		if (time <= TakeAt)
		{
			position = rest;
			rotation = restTurn;
			return;
		}

		Vector3 up = Vector3.UnitY;
		// Off the wall: straight out from the can first.
		Vector3 outward = Vector3.Normalize(new Vector3(rest.X - kit.Ground.X, 0f, rest.Z - kit.Ground.Z));
		// In front of the chest: out from the seat along the harness's forward and a little low, its gate to the ring.
		Vector3 forward = Vector3.Transform(Vector3.UnitZ, harnessTurn);
		Vector3 before = seat + forward * 0.16f - up * 0.03f;
		if (time <= BeforeRingAt)
		{
			// Lifted up off the wall and out from it first, over the rim before it goes across the can's front (for a clip on the
			// left), then on up and in to the front of the chest, from above.
			float u = FultonMotionKeys.Smooth((time - TakeAt) / (BeforeRingAt - TakeAt));
			position = Bezier(rest, rest + up * LiftUp + outward * LiftOut, before + up * 0.12f, before, u);
			rotation = Quaternion.Normalize(Quaternion.Slerp(restTurn, seatTurn, FultonMotionKeys.Smooth((time - TakeAt - 0.05f) / (BeforeRingAt - TakeAt - 0.05f))));
			return;
		}

		if (time < ClickAt)
		{
			float push = FultonMotionKeys.Smooth((time - BeforeRingAt) / (ClickAt - BeforeRingAt));
			position = Vector3.Lerp(before, seat, push);
			rotation = seatTurn;
			return;
		}

		// Seated; tugged down its length twice to check it has locked.
		position = seat - Vector3.Transform(Vector3.UnitY, seatTurn) * Tug.At(time);
		rotation = seatTurn;
	}

	/// <summary>Whether the carabiner is off the can (from <see cref="TakeAt"/>) and whether it is in the ring (from <see cref="ClickAt"/>).</summary>
	public static bool Taken(float time) => time > TakeAt;

	public static bool Seated(float time) => time >= ClickAt;

	/// <summary>On the can until the take, in the hand to the let-go (pushed in and tugged in the ring), then let go in the ring.</summary>
	public override FultonClipPlace ClipAt(float time, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, FultonMotionKit kit,
		out Vector3 position, out Quaternion rotation)
	{
		CarabinerAt(time, parts, harnessAt, harnessTurn, kit, out position, out rotation);
		return !Taken(time) ? FultonClipPlace.OnKit : time < LetGoAt ? FultonClipPlace.Carried : FultonClipPlace.Seated;
	}

	public override FultonGrip HandAt(FultonDonFrame frame, bool left, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn,
		in FultonMotionBody body, FultonMotionKit kit)
	{
		FultonDonHold now = left ? frame.HoldLeft : frame.HoldRight;
		FultonDonHold next = left ? frame.NextLeft : frame.NextRight;
		float move = left ? frame.MoveLeft : frame.MoveRight;
		FultonGrip from = Target(now, left, frame, parts, harnessAt, harnessTurn, kit);
		if (move <= 0f || next == now)
		{
			return from;
		}

		var hand = FultonDonning.Blend(from, Target(next, left, frame, parts, harnessAt, harnessTurn, kit), move);
		if (now != FultonDonHold.Carabiner) return hand;
		// Peel the fingers around the outside of the gate on release.
		var clearance = Vector3.Transform(new Vector3(.044f, 0f, .016f), harnessTurn);
		return new FultonGrip(hand.Position + clearance * (4f * move * (1f - move)), hand.Rotation);
	}

	private static FultonGrip Target(FultonDonHold hold, bool left, FultonDonFrame frame, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn,
		FultonMotionKit kit)
	{
		if (hold != FultonDonHold.Carabiner)
		{
			return FultonDonning.Target(FultonDonHold.Grip, left, parts, FultonHarnessPose.Worn, harnessAt, harnessTurn, 0f, 0f, 0f, Vector3.Zero);
		}

		CarabinerAt(frame.Time, parts, harnessAt, harnessTurn, kit, out Vector3 at, out Quaternion turn);
		return CarabinerGrip(at, turn, left, frame.Time, kit);
	}

	/// <summary>
	/// The hand on the carabiner: taken off the wall from above, by its top (the fingers down it, the palm to the can), then
	/// held upright in front as the plugin's harness has it held (its fist round the spine half way up, the back of the hand
	/// to the body's side and front: FultonBodySolver.CarabinerBackOfHand, FultonHarnessProp.TryGetClipGrip), turning from
	/// the one to the other as it is carried up.
	/// </summary>
	public static FultonGrip CarabinerGrip(Vector3 at, Quaternion turn, bool left, float time, FultonMotionKit kit)
	{
		Vector3 along = Vector3.Transform(Vector3.UnitY, turn);
		Vector3 rest = kit.Point(kit.ClipRest);
		Vector3 radial = Vector3.Normalize(new Vector3(rest.X - kit.Ground.X, 0f, rest.Z - kit.Ground.Z));
		FultonGrip wall = FultonBodySolver.HandGrip(at + along * 0.095f, -along, -radial, left);
		float turnRad = FultonBodySolver.CarabinerBackOfHandTurn * (MathF.PI / 180f);
		var side = new Vector3(left ? -MathF.Cos(turnRad) : MathF.Cos(turnRad), 0f, MathF.Sin(turnRad));
		Vector3 outward = side - along * Vector3.Dot(side, along);
		outward = outward.LengthSquared() > 1e-6f ? Vector3.Normalize(outward) : Vector3.UnitZ;
		var pole = new FultonGrip(at + along * 0.05f, FultonDangle.Basis(Vector3.Cross(along, outward), along, outward));
		// Turning as it comes off the wall.
		float carried = FultonMotionKeys.Smooth((time - TakeAt) / (BeforeRingAt - TakeAt - 0.12f));
		return FultonDonning.Blend(wall, pole, carried);
	}

	public override Vector3 LookDirection(FultonDonFrame frame, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, Vector3 eye,
		Vector3 ahead, in FultonMotionBody body, FultonMotionKit kit)
	{
		Vector3 Toward(FultonDonLook look)
		{
			Vector3 target;
			switch (look)
			{
				case FultonDonLook.Carabiner:
					CarabinerAt(frame.Time, parts, harnessAt, harnessTurn, kit, out Vector3 at, out Quaternion turn);
					target = at + Vector3.Transform(new Vector3(0f, 0.06f, 0f), turn);
					target.Z = MathF.Max(target.Z, eye.Z + .14f);
					break;
				case FultonDonLook.Ring:
					float gate = FultonMotionKeys.Smooth((frame.Time - TugAt) / (LetGoAt - TugAt));
					target = harnessAt + Vector3.Transform(parts.Ring + Vector3.UnitY * (.066f * gate), harnessTurn);
					break;
				default:
					target = eye + ahead * 4f;
					break;
			}

			Vector3 d = target - eye;
			return d.LengthSquared() > 1e-8f ? Vector3.Normalize(d) : ahead;
		}

		Vector3 a = Toward(frame.Look);
		return frame.LookMove <= 0f || frame.NextLook == frame.Look ? a : FultonMotionKeys.Gaze(a, Toward(frame.NextLook), frame.LookMove);
	}

	public override string Stage(float time) =>
		time < GrabAt ? "bending to the clip" :
		time < LiftedAt ? "taking it off the can" :
		time < ClickAt ? "bringing it to the D-ring" :
		time < LetGoAt ? "clipped in, checking it" :
		time < Seconds - OutSeconds ? "the hand back on its handle" : "done, hands back to EFT";

	private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
	{
		float v = 1f - u;
		return v * v * v * a + 3f * v * v * u * b + 3f * v * u * u * c + u * u * u * d;
	}
}

/// <summary>
/// Round 23: one motion straight after another at the kit (the launch pull into the suit-up, the suit-up into the
/// clip-in): the next comes in from where the one before left the body, held as it was at the switch
/// (<see cref="FromTime"/>), instead of from EFT's pose: over the next one's own in-blend the body, the hands and the eyes
/// go from the one to the other, so nothing drops between them. Pure: the rig poses it as any motion, from the switch on.
/// </summary>
public sealed class FultonMotionChain : FultonStandingMotion
{
	private readonly FultonDonFrame _from = new();
	private float _share = 1f;

	public FultonMotionChain(FultonStandingMotion from, float fromTime, FultonStandingMotion next)
	{
		From = from;
		FromTime = fromTime;
		Next = next;
	}

	public FultonStandingMotion From { get; }

	/// <summary>The moment of <see cref="From"/> the body is held at as the next comes in (at full weight).</summary>
	public float FromTime { get; }

	public FultonStandingMotion Next { get; }

	public override string Name => Next.Name;
	public override float Duration => Next.Duration;
	public override float GripsCountFrom => Next.GripsCountFrom;
	public override FultonMotionHarness Harness => Next.Harness;

	/// <summary>How far the body is from the motion before to the next (the next's in-blend), as last sampled.</summary>
	public float Share => _share;

	public override void Sample(float time, FultonMotionKit kit, FultonDonFrame frame)
	{
		Next.Sample(time, kit, frame);
		// The next's weight comes up from 0 at its start: from the motion before, not from EFT.
		_share = time < Next.Duration * 0.5f ? Math.Clamp(frame.Weight, 0f, 1f) : 1f;
		if (_share >= 1f)
		{
			return;
		}

		From.Sample(FromTime, kit, _from);
		FultonMotionKeys.Mix(_from, frame, _share, frame);
		frame.Weight = 1f;
	}

	public override FultonGrip HandAt(FultonDonFrame frame, bool left, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn,
		in FultonMotionBody body, FultonMotionKit kit)
	{
		FultonGrip next = Next.HandAt(frame, left, parts, harnessAt, harnessTurn, body, kit);
		if (_share >= 1f)
		{
			return next;
		}

		FultonGrip from = From.HandAt(_from, left, parts, harnessAt, harnessTurn, body, kit);
		return FultonDonning.Blend(from, next, _share);
	}

	public override Vector3 LookDirection(FultonDonFrame frame, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, Vector3 eye,
		Vector3 ahead, in FultonMotionBody body, FultonMotionKit kit)
	{
		Vector3 next = Next.LookDirection(frame, parts, harnessAt, harnessTurn, eye, ahead, body, kit);
		if (_share >= 1f)
		{
			return next;
		}

		Vector3 previous = From.LookDirection(_from, parts, harnessAt, harnessTurn, eye, ahead, body, kit);
		return FultonMotionKeys.Gaze(previous, next, _share);
	}

	public override string Stage(float time) => Next.Stage(time);

	public override FultonClipPlace ClipAt(float time, FultonDonHarness parts, Vector3 harnessAt, Quaternion harnessTurn, FultonMotionKit kit,
		out Vector3 position, out Quaternion rotation) =>
		Next.ClipAt(time, parts, harnessAt, harnessTurn, kit, out position, out rotation);
}

/// <summary>Keys the motions share (round 23).</summary>
public static class FultonMotionKeys
{
	// Follow the arc at the authored speed. Normalizing a straight interpolation
	// between the lid and the balloon used to rush through the horizon.
	public static Vector3 Gaze(Vector3 a, Vector3 b, float t)
	{
		float dot = Math.Clamp(Vector3.Dot(a, b), -1f, 1f);
		if (dot > .9999f) return Vector3.Normalize(Vector3.Lerp(a, b, t));
		Vector3 tangent = b - a * dot;
		if (tangent.LengthSquared() < 1e-8f)
			tangent = Vector3.Cross(a, MathF.Abs(a.X) < .9f ? Vector3.UnitX : Vector3.UnitY);
		float angle = MathF.Acos(dot) * t;
		return a * MathF.Cos(angle) + Vector3.Normalize(tangent) * MathF.Sin(angle);
	}

	/// <summary>
	/// The body of <paramref name="a"/> and <paramref name="b"/> mixed, <paramref name="s"/> of the way to b, into
	/// <paramref name="into"/> (which may be b): the pelvis, the spine and shoulders, the feet and knees, the hands' curl and
	/// the elbows, how much the view follows; what the hands hold, the harness and the look are b's.
	/// </summary>
	public static void Mix(FultonDonFrame a, FultonDonFrame b, float s, FultonDonFrame into)
	{
		s = Math.Clamp(s, 0f, 1f);
		into.Pelvis = Vector3.Lerp(a.Pelvis, b.Pelvis, s);
		into.PelvisTilt = a.PelvisTilt + (b.PelvisTilt - a.PelvisTilt) * s;
		into.Key = FultonBodyKey.Lerp(a.Key, b.Key, s);
		into.FootLeft = Vector3.Lerp(a.FootLeft, b.FootLeft, s);
		into.FootRight = Vector3.Lerp(a.FootRight, b.FootRight, s);
		into.KneeLeft = Toward(a.KneeLeft, b.KneeLeft, s);
		into.KneeRight = Toward(a.KneeRight, b.KneeRight, s);
		into.CurlLeft = a.CurlLeft + (b.CurlLeft - a.CurlLeft) * s;
		into.CurlRight = a.CurlRight + (b.CurlRight - a.CurlRight) * s;
		into.ThumbLeft = a.ThumbLeft + (b.ThumbLeft - a.ThumbLeft) * s;
		into.ThumbRight = a.ThumbRight + (b.ThumbRight - a.ThumbRight) * s;
		into.ElbowLeft = Toward(a.ElbowLeft, b.ElbowLeft, s);
		into.ElbowRight = Toward(a.ElbowRight, b.ElbowRight, s);
		into.LookWeight = a.LookWeight + (b.LookWeight - a.LookWeight) * s;

		static Vector3 Toward(Vector3 from, Vector3 to, float k)
		{
			Vector3 d = Vector3.Lerp(from, to, k);
			return d.LengthSquared() > 1e-8f ? Vector3.Normalize(d) : to;
		}
	}

	/// <summary>EFT's bind pose stands the pelvis here over the spot (as FultonDonning has it).</summary>
	public static readonly Vector3 StandingPelvis = new(0f, 0.928f, -0.015f);
	private static readonly Vector3 Foot = new(0.14f, 0.063f, -0.03f);

	/// <summary>
	/// The standing body for a frame: the pelvis dropped and pushed back, tipped, the spine curled, the shoulders raised and
	/// forward, breathing and swaying as the suit-up does; the feet a touch wider than the suit-up's when squatting
	/// (<paramref name="wide"/> of the drop), the knees out.
	/// </summary>
	public static void Stance(FultonDonFrame frame, float t, float drop, float back, float tilt, float flex, float raise, float forward, float wide)
	{
		float breath = MathF.Sin(t * (2f * MathF.PI / FultonDonning.BreathSeconds));
		frame.Pelvis = StandingPelvis + new Vector3(FultonDonning.SwayX * MathF.Sin(t * 1.23f + 0.7f), -drop,
			-back + FultonDonning.SwayZ * MathF.Sin(t * 1.46f));
		frame.PelvisTilt = tilt;
		frame.Key = new FultonBodyKey(spineFlex: flex + FultonDonning.BreathFlex * breath, clavicleRaise: raise + FultonDonning.BreathRaise * breath,
			clavicleForward: forward, fingerCurl: 1f, thumbWrap: 1f, elbowOut: 0.3f, footPoint: 0f, toeCurl: 0f);
		float spread = Foot.X + wide * drop * 0.5f;
		frame.FootLeft = new Vector3(-spread, Foot.Y, Foot.Z);
		frame.FootRight = new Vector3(spread, Foot.Y, Foot.Z);
		float knees = 0.25f + wide * drop * 2f;
		frame.KneeLeft = Vector3.Normalize(new Vector3(-knees, 0f, 1f));
		frame.KneeRight = Vector3.Normalize(new Vector3(knees, 0f, 1f));
		frame.Cinch = 0f;
		frame.RingTug = 0f;
		frame.GripUp = 0f;
	}

	/// <summary>The harness still packed in the kit (the pull).</summary>
	public static void Packed(FultonDonFrame frame)
	{
		frame.Packed = true;
		frame.Worn = 0f;
		frame.Squash = FultonDonning.PackedSquash;
		frame.Pose = FultonDonning.PackedPose;
		frame.ShoulderLine = Vector3.Zero;
		frame.Facing = Quaternion.Identity;
	}

	/// <summary>The harness on the body, buckled up (the clip-in).</summary>
	public static void Worn(FultonDonFrame frame)
	{
		frame.Packed = false;
		frame.Worn = 1f;
		frame.Squash = 1f;
		frame.Pose = FultonHarnessPose.Worn;
		frame.ShoulderLine = Vector3.Zero;
		frame.Facing = Quaternion.Identity;
	}

	/// <summary>
	/// A hand resting on its thigh a third of the way down from the hip (the solved hip and knee): the palm down on it,
	/// the fingers on toward the knee and a little in, a hand's thickness over the thigh's top.
	/// </summary>
	public static FultonGrip OnThigh(bool left, in FultonMotionBody body)
	{
		Vector3 hip = left ? body.HipLeft : body.HipRight;
		Vector3 knee = left ? body.KneeLeft : body.KneeRight;
		Vector3 thigh = knee - hip;
		Vector3 along = thigh.LengthSquared() > 1e-6f ? Vector3.Normalize(thigh) : -Vector3.UnitY;
		var outward = new Vector3(left ? -1f : 1f, 0f, 0f);
		Vector3 top = Vector3.Cross(along, outward);
		top = top.Y < 0f ? -top : top;
		top = top.LengthSquared() > 1e-6f ? Vector3.Normalize(top) : Vector3.UnitY;
		Vector3 at = Vector3.Lerp(hip, knee, 0.62f) + top * 0.1f;
		Vector3 fingers = Vector3.Normalize(along - outward * 0.25f);
		return FultonBodySolver.HandGrip(at, fingers, -top, left);
	}

	/// <summary>A hand hanging at its side from its shoulder (the solved shoulder): a little forward and out, the palm in.</summary>
	public static FultonGrip Hanging(bool left, in FultonMotionBody body)
	{
		float side = left ? -1f : 1f;
		Vector3 at = body.Shoulder(left) + new Vector3(0.035f * side, -0.57f, 0.05f);
		return FultonBodySolver.HandGrip(at, new Vector3(0.05f * side, -1f, 0.12f), new Vector3(-side, 0f, 0f), left);
	}

	public static float Smooth(float x)
	{
		x = Math.Clamp(x, 0f, 1f);
		return x * x * (3f - 2f * x);
	}
}

/// <summary>Shape the fingers only after the palm and elbow solve, keeping contact on the moving prop.</summary>
public static class FultonHandDetail
{
	public static void AtKit(FultonBodyOutput output, FultonDonFrame frame)
	{
		if (frame.Weight <= 0f) return;
		Hand(output, true, frame.HoldLeft, frame.NextLeft, frame.MoveLeft, frame.CurlLeft, frame.Weight, frame.Cinch * 24f);
		float pull = frame.NextRight == FultonDonHold.LaunchHandle ? frame.HandlePull / FultonLaunchPull.PullOut : 0f;
		Hand(output, false, frame.HoldRight, frame.NextRight, frame.MoveRight, frame.CurlRight, frame.Weight,
			Math.Clamp(frame.RingTug * 32f + frame.Cinch * 24f + pull, 0f, 1f));
	}

	public static void OnLine(FultonBodyOutput output, float weight, float sinceTaut)
	{
		if (weight <= 0f) return;
		// The two hands take the load a few frames apart.
		float squeeze = Math.Clamp(1f - MathF.Abs(sinceTaut - .12f) / .18f, 0f, 1f);
		float follow = Math.Clamp(1f - MathF.Abs(sinceTaut - .18f) / .18f, 0f, 1f);
		Hand(output, true, FultonDonHold.Grip, FultonDonHold.Grip, 0f, 1f, weight, follow);
		Hand(output, false, FultonDonHold.Grip, FultonDonHold.Grip, 0f, 1f, weight, squeeze);
	}

	private static float Pinch(FultonDonHold hold) => hold switch
	{
		FultonDonHold.SideEnd or FultonDonHold.Ring => 1f,
		FultonDonHold.Carabiner => .48f,
		FultonDonHold.StrapTop => .27f,
		_ => 0f,
	};

	private static void Hand(FultonBodyOutput output, bool left, FultonDonHold from, FultonDonHold to, float move,
		float curl, float weight, float load)
	{
		float pinch = Pinch(from) + (Pinch(to) - Pinch(from)) * Math.Clamp(move, 0f, 1f);
		// Fraction of closure with a bell-shaped envelope. Offset the knuckles,
		// middle joints and tips most when the hand is halfway open.
		float moving = 4f * curl * (1f - curl);
		for (int finger = 1; finger <= 5; finger++)
		{
			float delay = finger switch { 1 => -.16f, 2 => -.12f, 3 => 0f, 4 => .085f, _ => .14f };
			float shape = finger switch { 1 => .96f, 2 => .91f, 3 => .99f, 4 => 1.01f, _ => .97f };
			float pinchBias = finger switch { 1 => .095f, 2 => .125f, 3 => -.07f, 4 => -.26f, _ => -.37f };
			for (int joint = 1; joint <= 3; joint++)
			{
				FultonBone digit = FultonSkeleton.Digit(left, finger, joint);
				int i = (int)digit, parent = (int)FultonSkeleton.Parent(digit);
				float lead = delay * (1f - 1.8f * pinch) - .085f * (joint - 1);
				float bend = shape + pinchBias * pinch + moving * lead + load * (joint == 2 ? .07f : .035f);
				if (joint == 3) bend -= .055f;
				float factor = 1f + (Math.Clamp(bend, .38f, 1.09f) - 1f) * weight;
				Quaternion local = Quaternion.Normalize(Quaternion.Slerp(FultonSkeleton.LocalRotation(digit), output.Local[i], factor));
				output.Local[i] = local;
				output.WorldRotation[i] = Quaternion.Normalize(output.WorldRotation[parent] * local);
				output.WorldPosition[i] = output.WorldPosition[parent] + Vector3.Transform(output.Places[i], output.WorldRotation[parent]);
			}
		}
	}
}

/// <summary>A value through keys: eased between them, with no overshoot (as FultonDonning's tracks).</summary>
public sealed class FultonKeyTrack
{
	private readonly float[] _t;
	private readonly float[] _v;
	private readonly float[] _m;

	public FultonKeyTrack(params (float T, float V)[] keys)
	{
		_t = new float[keys.Length];
		_v = new float[keys.Length];
		_m = new float[keys.Length];
		for (int i = 0; i < keys.Length; i++)
		{
			_t[i] = keys[i].T;
			_v[i] = keys[i].V;
		}

		for (int i = 1; i < keys.Length - 1; i++)
		{
			float d0 = (_v[i] - _v[i - 1]) / Math.Max(1e-4f, _t[i] - _t[i - 1]);
			float d1 = (_v[i + 1] - _v[i]) / Math.Max(1e-4f, _t[i + 1] - _t[i]);
			_m[i] = d0 * d1 <= 0f ? 0f : 2f / (1f / d0 + 1f / d1);
		}
	}

	public float At(float t)
	{
		if (t <= _t[0])
		{
			return _v[0];
		}

		int n = _t.Length;
		if (t >= _t[n - 1])
		{
			return _v[n - 1];
		}

		int i = 0;
		while (i < n - 2 && t >= _t[i + 1])
		{
			i++;
		}

		float h = _t[i + 1] - _t[i];
		float s = (t - _t[i]) / h;
		float s2 = s * s;
		float s3 = s2 * s;
		return (2f * s3 - 3f * s2 + 1f) * _v[i] + (s3 - 2f * s2 + s) * h * _m[i] + (-2f * s3 + 3f * s2) * _v[i + 1] + (s3 - s2) * h * _m[i + 1];
	}
}
