using System;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>The two containers share a landing, with the player at the centre of their arc.
/// Coordinates are relative to the standing spot, looking at the arming handle.</summary>
internal static class FultonCaseMotion
{
	internal const float Angle = 72f;
	// The authored tray anchor is a fixed reference point.
	internal const float TrayHeight = .41f;
	internal const float Floor = .1225f;
	internal const float TakeWeight = 1.30f;
	private const float Rad = MathF.PI / 180f;

	// Spend only the spare time before clip-in. Shoulder, buckle and tether
	// cues stay on their original motion frames, including on short approaches.
	internal const float Extra = 1f;
	private static readonly FultonKeyTrack Handling = new(
		(0f, 0f), (.38f, .38f), (.55f, .55f), (.72f, .70f),
		(.94f, .815f), (1.17f, .915f), (1.34f, .986f), (1.52f, 1.084f),
		(1.65f, FultonDonning.GrabAt), (1.77f, 1.236f), (1.86f, TakeWeight),
		(2.11f, 1.53f), (2.23f, 1.603f), (2.39f, 1.633f), (2.50f, 1.65f),
		(2.70f, 1.759f), (2.96f, 1.96f), (3.10f, FultonDonning.OutAt), (4.1f, 3.1f));

	internal static float Clock(float elapsed, float extra)
	{
		const float first = .55f;
		if (elapsed <= first || extra <= 0f) return elapsed;
		if (elapsed >= FultonDonning.OutAt + extra) return elapsed - extra;
		float phase = (elapsed - first) / (FultonDonning.OutAt + extra - first);
		float relaxed = Handling.At(first + phase * (FultonDonning.OutAt + Extra - first));
		float direct = first + phase * (FultonDonning.OutAt - first);
		return direct + (relaxed - direct) * (extra / Extra);
	}

	// The delivery take is held at frame 138. The chest lies face up with the
	// shoulder straps nearest the player. The tilt compensates for the back pad
	// so both the pad and the folded seat rest on the liner.
	internal static readonly Vector3 Folded = new(.74f, .345f, .32f);
	private static readonly FultonKeyTrack Pitch = new(
		(TakeWeight, -73f), (1.39f, -69f), (1.50f, -50f), (1.64f, -21f),
		(1.80f, -3f), (1.92f, 3f), (FultonDonning.OutAt, 0f));
	private static readonly FultonKeyTrack Height = new(
		(TakeWeight, .212f), (1.39f, .24f), (1.50f, .36f), (1.64f, .615f),
		(1.81f, .974f), (1.97f, 1.302f), (FultonDonning.OutAt, 1.416f));
	private static readonly FultonKeyTrack Depth = new(
		(TakeWeight, -.135f), (1.44f, -.132f), (1.61f, -.082f), (1.78f, -.038f),
		(1.90f, -.023f), (FultonDonning.OutAt, -.063f));
	private static readonly FultonKeyTrack Length = new(
		(TakeWeight, .345f), (1.54f, .355f), (1.67f, .407f), (1.82f, .535f),
		(1.95f, .811f), (FultonDonning.OutAt, 1f));
	private static readonly FultonKeyTrack Roll = new(
		(TakeWeight, 0f), (1.42f, 3f), (1.62f, -.8f), (1.80f, -2.4f), (FultonDonning.OutAt, 0f));

	internal static void Pickup(float t, Vector3 ground, int side, out Vector3 position, out Quaternion rotation, out Vector3 scale)
	{
		float release = LeaveCase(t);
		var flat = Vector3.Lerp(ground, FultonDonContext.Level.Kit, release);
		position = flat + new Vector3(-.003f * release, Height.At(t), Depth.At(t));
		rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * Roll.At(t) * Rad)
			* Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch.At(t) * Rad);
		scale = Vector3.Lerp(Folded, Vector3.One, Ease(t, 1.79f, FultonDonning.OutAt));
		scale.Y = Length.At(t);
	}

	private static float LeaveCase(float t) => Ease(t, 1.76f, FultonDonning.OutAt);

	private static readonly FultonKeyTrack Bend = new(
		(.24f, 0f), (.60f, .24f), (.805f, .688f), (.88f, .769f), (.966f, .93f), (1.078f, .978f), (1.141f, 1f), (1.29f, 1f),
		(1.43f, .948f), (1.55f, .78f), (1.615f, .66f), (1.646f, .651f), (1.85f, .18f), (2.06f, 0f));

	internal static void Reach(FultonDonFrame f, FultonMotionKit kit)
	{
		float t = f.Time;
		if (t >= FultonDonning.OutAt) return;
		Pickup(t, kit.Ground, kit.CaseSide, out f.ShoulderLine, out f.Facing, out f.CaseScale);
		f.Packed = t <= TakeWeight;
		float bend = Bend.At(t);
		// Hold the vertical compensation while the hands take the load on
		// uneven ground. Releasing it with the first hip motion loses the straps.
		float follow = Math.Max(bend, Ease(t, .55f, .87f) * (1f - LeaveCase(t)));
		float drop = .357f * bend;
		// Sit back first, then hinge over the open rim. The feet stay planted
		// while the elbows pass either side of the knees.
		float hips = Ease(t, .18f, .96f) * (1f - Ease(t, 1.37f, 1.96f));
		var stance = f.Key;
		var pelvis = f.Pelvis;
		float tilt = f.PelvisTilt;
		FultonMotionKeys.Stance(f, t, drop, .135f * hips, 48f * bend, 19f * bend, 0f, 8f * bend, .34f);
		float share = Ease(t, .2f, .62f) * (1f - Ease(t, 1.74f, 2.06f));
		f.Key = FultonBodyKey.Lerp(stance, f.Key, share);
		f.Pelvis = Vector3.Lerp(pelvis, f.Pelvis, share);
		// Compensate after the blend so it cannot fade the terrain offset twice.
		f.Pelvis.Y = Math.Min(FultonMotionKeys.StandingPelvis.Y, f.Pelvis.Y + kit.Ground.Y * follow);
		float brace = Ease(t, .63f, .843f) * (1f - Ease(t, .948f, 1.11f));
		f.Pelvis.X -= .034f * kit.CaseSide * brace;
		f.PelvisTilt = tilt + (f.PelvisTilt - tilt) * share;
		f.ElbowLeft = Vector3.Lerp(f.ElbowLeft, new Vector3(-.46f, -.82f, -.62f), bend);
		f.ElbowRight = Vector3.Lerp(f.ElbowRight, new Vector3(.46f, -.82f, -.62f), bend);
		f.CurlLeft = Close(kit.CaseSide < 0);
		f.CurlRight = Close(kit.CaseSide > 0);
		f.ThumbLeft = Math.Min(1f, f.CurlLeft + .07f);
		f.ThumbRight = Math.Min(1f, f.CurlRight + .07f);
		float Close(bool lead) => lead
			? .19f + .81f * Ease(t, 1.016f, 1.146f)
			: .19f + .28f * brace + .81f * Ease(t, 1.128f, 1.285f) - .30f * Adjust(t);
	}

	private static float Adjust(float t) => Ease(t, 1.586f, 1.623f) * (1f - Ease(t, 1.623f, 1.682f));

	// Two points on the upper webbing, measured from the delivery link.
	internal static Vector3 Strap(FultonDonFrame f, bool left, bool adjusting = false)
	{
		var shoulder = new Vector3((left ? -.136f : .136f) + .003f, -.073f, .122f);
		if (adjusting) shoulder += new Vector3(0, .039f, -.018f) * Adjust(f.Time);
		return f.ShoulderLine + Vector3.Transform(f.CaseScale * shoulder, f.Facing);
	}

	internal static FultonGrip Hand(FultonDonFrame f, bool left, FultonMotionKit kit, in FultonMotionBody body)
	{
		float sign = left ? -1f : 1f;
		bool lead = sign == kit.CaseSide;
		float t = f.Time;
		var ready = FultonBodySolver.HandGrip(new Vector3(sign * .19f, 1.035f, .255f),
			new Vector3(-sign * .25f, -.4f, .92f), new Vector3(-sign, -.5f, 0), left);
		var waiting = FultonDonning.Blend(FultonMotionKeys.Hanging(left, body), ready,
			Ease(t, lead ? .24f : .31f, lead ? .62f : .67f));
		var at = Strap(f, left, !lead);
		// Once the link reaches the rim, roll the supporting wrist under the
		// webbing and slide along the strap before taking the full load.
		float adjust = lead ? 0f : Adjust(t);
		var fingers = Vector3.Lerp(new Vector3(-sign * .08f, -.93f, .34f), new Vector3(-sign * .15f, .28f, 1f),
			Ease(t, lead ? 1.43f : 1.51f, lead ? 1.86f : 1.94f));
		var grip = FultonBodySolver.HandGrip(at, fingers, new Vector3(-sign, -.32f - .46f * adjust, -.12f), left);
		if (lead)
		{
			var over = FultonBodySolver.HandGrip(kit.Ground + new Vector3(sign * .124f, .591f, -.07f),
				new Vector3(-sign * .14f, -1f, .42f), new Vector3(-sign, -.32f, -.11f), left);
			var reach = FultonDonning.Blend(waiting, over, Ease(t, .51f, .816f));
			return FultonDonning.Blend(reach, grip, Ease(t, .78f, 1.032f));
		}

		// Load the heel of the other palm on the near edge. Unweight the palm
		// first, then swing the fingers inside the lip and down to the second strap.
		var rim = FultonBodySolver.HandGrip(kit.Ground + new Vector3(sign * .157f, .506f, -.194f),
			new Vector3(-sign * .18f, -.30f, 1f), new Vector3(-sign * .22f, -1f, -.15f), left);
		var support = FultonDonning.Blend(waiting, rim, Ease(t, .54f, .837f));
		float inward = Ease(t, .951f, FultonDonning.GrabAt);
		var grab = FultonDonning.Blend(support, grip, inward);
		float overLip = Ease(t, .938f, .998f) * (1f - Ease(t, .998f, 1.115f));
		return new FultonGrip(grab.Position + new Vector3(0f, .068f, .055f) * overLip, grab.Rotation);
	}

	internal static Vector3 Look(FultonDonFrame f, FultonMotionKit kit, Vector3 eye, Vector3 gaze)
	{
		float t = f.Time;
		var straps = (Strap(f, true) + Strap(f, false)) * .5f;
		var target = Vector3.Lerp(kit.Ground + Vector3.UnitY * .48f, straps, Ease(t, .40f, .98f));
		target.X += kit.CaseSide * (.023f * Ease(t, .51f, .87f) - .043f * Ease(t, .94f, 1.11f) + .02f * Ease(t, 1.28f, 1.53f));
		target.Z = Math.Max(target.Z, eye.Z + .081f);
		target = Vector3.Transform(target, Yaw(kit.CaseSide, 1f - BodyShare(t)));
		return FultonMotionKeys.Gaze(gaze, Vector3.Normalize(target - eye), 1f - Ease(t, 1.78f, 2.08f));
	}

	internal static Quaternion Yaw(float side, float amount = 1f) =>
		Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * Angle * (MathF.PI / 180f) * amount);

	internal static Vector3 Centre(float side) => Vector3.Transform(Vector3.UnitZ * FultonDonning.KitDistance, Yaw(side));
	internal static Vector3 InKit(float side) => FultonDonning.SpotInKit + Vector3.Transform(Centre(side), FultonDonning.FacingInKit);
	internal static Quaternion TurnInKit(float side) => FultonDonning.FacingInKit * Yaw(side);
	// Anchor the bay nearest the canister at the exact captured hand position.
	// All remaining width extends away from it, including on a left-hand landing.
	internal const float BayHalfPitch = .27f;
	internal const float HingeHeight = .314f;
	internal const float HingeDepth = .28f;
	internal static Vector3 PrimaryBay(int side) => new(-side * BayHalfPitch, 0f, 0f);
	internal static Vector3 BagInKit(int side) =>
		InKit(side) - Vector3.Transform(PrimaryBay(side), TurnInKit(side));

	// The release starts on the captured motion. The second tray then continues
	// over the spine and settles flat, without lifting back up with the old lid bounce.
	internal static float Unfold(float degrees, float frame)
	{
		float initial = Math.Max(0f, Math.Min(degrees, 113f));
		return initial + (180f - initial) * Ease(frame, 30f, 63f);
	}

	internal static float Catch(float t, bool left) => -119f * Ease(t - (left ? .04f : .095f), 0, .145f);
	internal static float Lid(float t) => 119f * Ease(t, .22f, .62f) - 9f * Ease(t, .62f, .72f) + 3f * Ease(t, .72f, .86f);
	internal static float Ease(float t, float start, float end) => FultonMotionKeys.Smooth((t - start) / (end - start));

	// Plant both feet in time for the eye-level check, before the next lift.
	private const float ReturnFrom = 1.86f;
	private const float ReturnBy = FultonRescueMotion.InspectFrom + .04f;
	private static float Returning(float t) => 1f - Ease(t, ReturnFrom, ReturnBy);
	internal static float BodyShare(float t) => Ease(t, .025f, .84f) * Returning(t);

	// The case stays still while the player turns. Only after the lower loops
	// clear the rim does the webbing follow the shoulders back toward the line.
	internal static Quaternion Carry(float t, float side) => Yaw(side, Returning(t));

	internal static void Turn(FultonBodyOutput body, float time, float side, Vector3 feet)
	{
		if (side == 0f || time >= ReturnBy || time <= .025f) return;
		var turn = Yaw(side, BodyShare(time));
		body.PelvisPosition = feet + Vector3.Transform(body.PelvisPosition - feet, turn);
		body.Local[0] = Quaternion.Normalize(turn * body.Local[0]);
		body.Eye = feet + Vector3.Transform(body.Eye - feet, turn);
		body.Look = Vector3.Transform(body.Look, turn);
		FultonBodySolver.Forward(body, FultonBone.Pelvis, (FultonBone)(FultonSkeleton.Count - 1));
		Step(true);
		Step(false);

		void Step(bool left)
		{
			bool lead = left == (side < 0f);
			float begin = lead ? .035f : .47f;
			const float step = (ReturnBy - ReturnFrom) * .5f;
			float back = lead ? ReturnFrom + step : ReturnFrom;
			float outward = Ease(time, begin, begin + .43f);
			float inward = Ease(time, back, back + step);
			var offset = Yaw(side, outward - inward) * Quaternion.Conjugate(turn);
			float lift = .055f * 4f * (outward * (1f - outward) + inward * (1f - inward));
			var thigh = FultonSkeleton.Side(FultonBone.LThigh1, left);
			var calf = FultonSkeleton.Side(FultonBone.LCalf, left);
			var foot = FultonSkeleton.Side(FultonBone.LFoot, left);
			var hip = body.WorldPosition[(int)thigh];
			var knee = body.WorldPosition[(int)calf];
			var ankle = body.WorldPosition[(int)foot];
			var target = feet + Vector3.Transform(ankle - feet, offset) + Vector3.UnitY * lift;
			if (Vector3.DistanceSquared(target, ankle) < 1e-10f) return;
			var newKnee = FultonBodySolver.TwoBone(hip, target, Vector3.Distance(hip, knee), Vector3.Distance(knee, ankle), knee - hip, out var reached);
			var upper = FultonBodyMath.FromTo(Vector3.Normalize(knee - hip), Vector3.Normalize(newKnee - hip)) * body.WorldRotation[(int)thigh];
			var lower = FultonBodyMath.FromTo(Vector3.Normalize(ankle - knee), Vector3.Normalize(reached - newKnee)) * body.WorldRotation[(int)calf];
			var sole = offset * body.WorldRotation[(int)foot];
			body.Local[(int)thigh] = Quaternion.Normalize(Quaternion.Conjugate(body.WorldRotation[0]) * upper);
			FultonBodySolver.Forward(body, thigh, FultonSkeleton.Parent(calf));
			body.Local[(int)calf] = Quaternion.Normalize(Quaternion.Conjugate(body.WorldRotation[(int)FultonSkeleton.Parent(calf)]) * lower);
			body.Local[(int)foot] = Quaternion.Normalize(Quaternion.Conjugate(lower) * sole);
			FultonBodySolver.Forward(body, calf, FultonSkeleton.Side(FultonBone.LToe, left));
		}
	}
}
