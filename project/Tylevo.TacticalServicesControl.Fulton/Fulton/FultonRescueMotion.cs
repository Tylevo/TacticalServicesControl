using System;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>The case animation is sampled in player space. The suit-up clock still owns
/// the transitions from the launch pull and into the tether.</summary>
internal static class FultonDressing
{
	internal const string FileName = "fulton_dressing.bin";
	internal const float Rate = 50f;
	internal const float Last = HoistDeliveryClip.CaseFrames - 1;
	internal const float Release = 841f;
	internal const float Extra = Last / Rate - FultonDonning.Duration;
	private const float Exit = FultonDonning.Duration - FultonDonning.OutSeconds;

	// Give the player time to reach the drop and use each item. The flight planner flies
	// this time on the return leg and checks the full route against the payment window.
	internal static float RequiredSeconds(FultonTuning tuning, bool hasCase = true) =>
		tuning.KitDeploySeconds + 20f + (hasCase ? Last / Rate + 2f : 0f) +
		2f + FultonLaunchPull.Seconds + 2f + FultonClipMotion.Seconds + Math.Max(3f, tuning.BraceLeadSeconds);

	internal static float Clock(float elapsed, float extra)
	{
		float span = FultonDonning.Duration + Math.Clamp(extra, 0f, Extra);
		float releaseAt = span - FultonDonning.OutSeconds;
		return elapsed < releaseAt ? elapsed * Exit / releaseAt :
			Exit + (elapsed - releaseAt) * FultonDonning.OutSeconds / (span - releaseAt);
	}

	internal static float Frame(float time) => Math.Clamp(time < Exit ? time * Release / Exit :
		Release + (time - Exit) * (Last - Release) / FultonDonning.OutSeconds, 0f, Last);

	internal static float GroundFollow(float f) => 1f - HoistDeliveryClip.Blend(f, 137, 206);
	private static readonly int[] Opposite = PairBones();
	private static int[] PairBones()
	{
		var map = new int[FultonSkeleton.Count];
		for (int i = 0; i < map.Length; i++)
		{
			string name = ((FultonBone)i).ToString();
			string other = name.StartsWith("L", StringComparison.Ordinal) ? "R" + name.Substring(1)
				: name.StartsWith("R", StringComparison.Ordinal) ? "L" + name.Substring(1) : name;
			map[i] = Enum.TryParse(other, out FultonBone pair) ? (int)pair : i;
		}
		return map;
	}

	// The two shoulder sockets have different local axes in the EFT rig.
	// Use their actual bisector for each reflection, retaining the bone lengths.
	private static readonly Quaternion ChestAxes = Axes(FultonBone.LCollarbone, FultonBone.RCollarbone);
	private static readonly Quaternion CollarAxes = Axes(FultonBone.LUpperarm, FultonBone.RUpperarm);
	private static Quaternion Axes(FultonBone a, FultonBone b)
	{
		var normal = Vector3.Normalize(FultonSkeleton.LocalPosition(a) - FultonSkeleton.LocalPosition(b));
		return new Quaternion(Vector3.UnitZ, 0f) * new Quaternion(normal, 0f);
	}

	private static Vector3 Reflect(Vector3 v) => new(-v.X, v.Y, v.Z);
	private static Quaternion Reflect(Quaternion q) => new(q.X, -q.Y, -q.Z, q.W);

	internal static Quaternion Pose(HoistDeliveryClip.Sample sample, FultonBodyOutput output,
		Vector3 origin, Quaternion facing, bool left, float weight)
	{
		// Mirroring the case swaps the hands. The rig's local symmetry plane
		// is normal to Z. In world space the plane is normal to X.
		if (!left) sample.Pose(output, origin, facing, weight);
		else
		{
			var pelvis = Reflect(Vector3.Lerp(sample.A.Pelvis, sample.B.Pelvis, sample.T));
			output.PelvisPosition = Vector3.Lerp(output.PelvisPosition, origin + Vector3.Transform(pelvis, facing), weight);
			for (int i = 0; i < Opposite.Length; i++)
			{
				int j = Opposite[i];
				var q = Quaternion.Slerp(sample.A.Bones[j], sample.B.Bones[j], sample.T);
				var local = i == 0 ? facing * Reflect(q) * new Quaternion(0, 1, 0, 0)
					: new Quaternion(-q.X, -q.Y, q.Z, q.W);
				local = (FultonBone)i switch
				{
					FultonBone.Ribcage => local * ChestAxes,
					FultonBone.LCollarbone or FultonBone.RCollarbone => Quaternion.Conjugate(ChestAxes) * local * CollarAxes,
					FultonBone.LUpperarm or FultonBone.RUpperarm => Quaternion.Conjugate(CollarAxes) * local,
					_ => local
				};
				output.Local[i] = Quaternion.Normalize(Quaternion.Slerp(output.Local[i], local, weight));
			}
			FultonBodySolver.Forward(output, FultonBone.Pelvis, (FultonBone)(FultonSkeleton.Count - 1));
		}
		Vector3 eye = left ? Reflect(sample.Eye) : sample.Eye;
		var view = facing * (left ? Reflect(sample.View) : sample.View);
		output.Eye = Vector3.Lerp(output.Eye, origin + Vector3.Transform(eye, facing), weight);
		output.Look = FultonMotionKeys.Gaze(output.Look, Vector3.Transform(Vector3.UnitZ, view), weight);
		return view;
	}

	// Cue positions are zero based in the same 50 Hz take as the fingers.
	private static readonly (int At, FultonDonSound Cue, HarnessTake Take)[] Cues =
	{
		(63, FultonDonSound.Rustle, HarnessTake.CaseLift),
		(118, FultonDonSound.Rustle, HarnessTake.Grip),
		(165, FultonDonSound.Rustle, HarnessTake.Unfold),
		(246, FultonDonSound.Rustle, HarnessTake.Shoulder),
		(306, FultonDonSound.Rustle, HarnessTake.Settle),
		(415, FultonDonSound.Buckle, HarnessTake.ChestSnap),
		(433, FultonDonSound.Cinch, HarnessTake.Draw),
		(449, FultonDonSound.Cinch, HarnessTake.Tuck),
		(517, FultonDonSound.Buckle, HarnessTake.Waist),
		(551, FultonDonSound.Rustle, HarnessTake.LegLeft),
		(611, FultonDonSound.Buckle, HarnessTake.LeftSnap),
		(650, FultonDonSound.Rustle, HarnessTake.LegRight),
		(696, FultonDonSound.Buckle, HarnessTake.RightSnap),
		(725, FultonDonSound.Cinch, HarnessTake.PullLeft),
		(749, FultonDonSound.Cinch, HarnessTake.PullRight),
		(795, FultonDonSound.Rustle, HarnessTake.Pat)
	};

	internal static HarnessTake TakeAt(int index) => Cues[index].Take;

	// Spectators can join halfway through a fitting. Consume skipped events silently so
	// a delayed pose or a backwards correction cannot play a stack of old contacts.
	internal static bool Observe(float frame, ref int next, out HarnessTake take)
	{
		take = default;
		bool play = false;
		while (next < Cues.Length && frame >= Cues[next].At)
		{
			var cue = Cues[next++];
			if (frame - cue.At > Rate * .2f) continue;
			take = cue.Take;
			play = true;
		}
		return play;
	}

	internal static bool NextSound(float time, ref int next, out FultonDonSound sound)
	{
		if (next >= 0 && next < Cues.Length && Frame(time) >= Cues[next].At)
		{
			sound = Cues[next++].Cue;
			return true;
		}
		sound = default;
		return false;
	}
}

/// <summary>Sample the helicopter's delivery take on the Fulton clock. The capsule replaces
/// the bridle release and the tether replaces the hook. The aircraft still owns the lift.</summary>
internal static class FultonRescueMotion
{
	internal const float Start = 138f;
	internal const float Seated = 286f;
	internal const float Ready = 290f;
	internal static readonly Vector3 Link = new(.025f, .05f, .29f);

	internal static void Fit(FultonDonHarness parts, Vector3 shift)
	{
		parts.Ring = Link + shift;
		parts.ClipSeat = new FultonGrip(parts.Ring, Quaternion.Identity);
		parts.GripLeft = Riser(-1f);
		parts.GripRight = Riser(1f);
		FultonGrip Riser(float side) => new(new Vector3(.078f * side, .01f, .263f) + shift, Quaternion.Identity);
	}

	// Both the hands and every piece of webbing sample this curve. Let the link
	// settle between the fists for a look before lifting it over the head.
	internal const float InspectFrom = 2.50f;
	internal const float InspectUntil = 2.95f;
	private static readonly FultonKeyTrack LiftFrames = new(
		(FultonDonning.OutAt, Start), (2.24f, 143.5f), (2.39f, 152f),
		(InspectFrom, 156.1f), (InspectUntil, 157.25f),
		(3.08f, 163.5f), (3.36f, 181f), (3.59f, 191.5f),
		(3.85f, 201f), (FultonDonning.OnShouldersAt, 209f), (FultonDonning.ClickLeftAt, 247f));

	// A small independent glance from the left strap to the D-ring. The
	// hands are already steady when the eyes move across.
	private static readonly FultonKeyTrack InspectYaw = new(
		(2.32f, 0f), (2.53f, -2.6f), (2.64f, -2.3f), (2.82f, 1.5f), (3.07f, 0f));
	private static readonly FultonKeyTrack InspectDown = new(
		(2.39f, 0f), (2.61f, 3f), (2.81f, 5.5f), (2.93f, 5f), (3.13f, 0f));

	// Keep the shoulder drop, buckle and cinch on their sound cues.
	internal static float DressingFrame(float time)
	{
		if (time < FultonDonning.OnShouldersAt) return LiftFrames.At(time);
		if (time < FultonDonning.ClickLeftAt) return Map(FultonDonning.OnShouldersAt, FultonDonning.ClickLeftAt, 209, 247);
		if (time < FultonDonning.CinchAt) return Map(FultonDonning.ClickLeftAt, FultonDonning.CinchAt, 247, 268);
		return Map(FultonDonning.CinchAt, FultonDonning.RingAt, 268, Ready);

		float Map(float a, float b, float c, float d) => c + (d - c) * Math.Clamp((time - a) / (b - a), 0f, 1f);
	}

	internal static float ClipFrame(float time) =>
		Math.Clamp(HoistDeliveryClip.Click + (time - FultonClipMotion.ClickAt) * 60f,
			313f + HoistDeliveryClip.FittingFrames, HoistDeliveryClip.Transfer);

	internal static float Seat(float frame) => HoistDeliveryClip.Blend(frame, HoistDeliveryClip.SeatStart, HoistDeliveryClip.SeatEnd);
	internal static float Chest(float frame) => HoistDeliveryClip.Blend(frame, 248, Seated);

	// Until the take begins, carry its first frame by the same folded shoulder
	// line used by the hands. At OutAt the local transform is exactly identity.
	internal static void Lift(FultonDonFrame frame, Vector3 pivot, out Vector3 origin, out Vector3 scale, out Quaternion turn)
	{
		if (frame.CaseScale != default)
		{
			turn = frame.Facing;
			scale = frame.CaseScale;
			origin = frame.ShoulderLine - Vector3.Transform(pivot * scale, turn);
			return;
		}
		float open = HoistDeliveryClip.Blend(frame.Time, FultonDonning.GrabAt, FultonDonning.OutAt);
		turn = Quaternion.Identity;
		scale = Vector3.Lerp(new Vector3(.51f, .73f, .51f), Vector3.One, open);
		origin = Vector3.Lerp(frame.ShoulderLine, pivot, open) - pivot * scale;
	}

	internal static void Pose(HoistDeliveryClip data, FultonStandingMotion motion, FultonDonFrame frame,
		FultonMotionKit kit, FultonDonHarness parts, FultonBodyOutput output, Vector3 feet, Quaternion facing)
	{
		bool suit = motion.Harness == FultonMotionHarness.Handled;
		bool clip = motion.Harness == FultonMotionHarness.Worn;
		if (!suit && !clip) return;
		float t = frame.Time;
		float f, weight;
		bool seating = false;
		if (suit)
		{
			f = DressingFrame(t);
			weight = HoistDeliveryClip.Blend(t, kit.CaseSide == 0 ? 1.46f : 1.83f, FultonDonning.OutAt);
		}
		else if (motion is FultonMotionChain chain && chain.Share < 1f)
		{
			f = Ready;
			weight = 1f - chain.Share;
		}
		else
		{
			f = ClipFrame(t);
			weight = HoistDeliveryClip.Blend(t, 1.24f, 1.65f) * (1f - HoistDeliveryClip.Blend(t, 2.22f, 2.50f));
			seating = true;
		}

		weight *= frame.Weight;
		if (weight <= 0f) return;
		// The case uses the shorter chest-to-tether transition. Skip the winch
		// fitting insert when sampling the last pose of that transition.
		if (!seating && f > HoistDeliveryClip.FittingStart) f += HoistDeliveryClip.FittingFrames;
		var take = data.At(f);
		take.Pose(output, feet, facing, weight);
		output.Eye = Vector3.Lerp(output.Eye, feet + Vector3.Transform(take.Eye, facing), weight);
		var view = take.View;
		if (suit)
		{
			const float rad = MathF.PI / 180f;
			view *= Quaternion.CreateFromYawPitchRoll(InspectYaw.At(t) * rad, InspectDown.At(t) * rad, 0f);
		}
		var gaze = Vector3.Transform(Vector3.UnitZ, facing * view);
		output.Look = FultonMotionKeys.Gaze(output.Look, gaze, weight);
		if (!seating) return;

		// Keep the take's shoulder, elbow, palm roll and fingers. The short carabiner
		// rests lower in the fist than the helicopter hook. Solve to the fitted link.
		int spine = (int)FultonBone.Spine3;
		var inverse = Quaternion.Conjugate(facing);
		Vector3 at = Vector3.Transform(output.WorldPosition[spine] - feet, inverse);
		var turn = Quaternion.Normalize(inverse * output.WorldRotation[spine] * Quaternion.Conjugate(FultonSkeleton.BindRotation(FultonBone.Spine3)));
		FultonClipMotion.CarabinerAt(t, parts, at, turn, kit, out var bow, out var rotation);
		var grip = FultonClipMotion.CarabinerGrip(bow, rotation, false, t, kit);
		Vector3 target = feet + Vector3.Transform(grip.Position, facing);
		int palm = (int)FultonBone.RPalm;
		var wristTurn = output.WorldRotation[palm];
		Vector3 centre = Vector3.Transform(FultonBodySolver.GripCentreInPalm(false), wristTurn);
		float contact = 1f - HoistDeliveryClip.Blend(t, FultonClipMotion.LetGoAt, 2.48f);
		var wrist = Vector3.Lerp(output.WorldPosition[palm], target - centre, contact);
		HoistDeliveryClip.Sample.PlaceWrist(output, wrist, wristTurn);
		output.GripErrorRight = Vector3.Distance(output.WorldPosition[palm], wrist);
	}
}
