using System;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The cradle is fixed. A differently sized case must never be stretched
// to fit the shoes, lid rails or the throw of the two catches.
internal static class CargoCradle
{
	internal const float Deck = .039f;
	internal const float Width = 1.1105f;
	internal const float Depth = .79566f;
	internal const float HingeHeight = .718f;
	internal const float HingeDepth = .399f;

	// Reserve clearance for the outer corners of the lid as they pass the beam.
	internal const float BeamDrop = .07f;

	// A parabolic bow takes up the 7 cm released at touchdown. Its
	// extra length is approximately quadratic in the lateral deflection.
	internal static Vector3 Bend(int side, int front, float slack) =>
		new Vector3(.151f * side, -.036f, .04f * front) * (float)Math.Sqrt(slack);

	internal static bool Fits(Vector3 body, Vector3 lid)
	{
		static bool Near(float actual, float expected) => Math.Abs(actual - expected) <= .003f;
		return Near(body.X, Width) && Near(body.Y, Depth) && Near(body.Z, HingeHeight - Deck)
			&& Near(lid.X, 1.0963f) && Near(lid.Y, Depth) && Near(lid.Z, .1086f);
	}
}

// Both local and observer visuals run the same two clips. Only the requester
// opens the transfer UI. The deposit window starts at the end of the first clip.
internal readonly struct CargoMotion
{
	internal const float Door = 1.35f;
	internal const float SuspendedHeight = 2.095f;
	internal const float CableStow = .46f;
	internal const float LockHeight = SuspendedHeight + CableStow;
	internal const float Settle = .38f;
	internal readonly float Length, PayOut, ReelIn, TakeUp;
	private readonly float _liftRamp;
	internal float LiftStart => Door + TakeUp;

	internal CargoMotion(float pulleyAboveGround, bool loaded = false)
	{
		Length = Math.Max(.01f, pulleyAboveGround - LockHeight);
		PayOut = HoistPolicy.LowerSeconds(Length);
		// Both clients know whether the transfer succeeded. No inventory
		// contents or item weights have to be sent to the observer.
		TakeUp = loaded ? .64f : .42f;
		float ramp = loaded ? 1.22f : .8f;
		ReelIn = HoistPolicy.TrapezoidSecondsForSpeed(Length, 2.35f, ramp);
		_liftRamp = Math.Min(ramp, ReelIn * .5f);
	}

	internal float Duration(bool returning) => returning ? LiftStart + ReelIn : PayOut + Settle + Door;

	// The winch clock starts at payout. Use negative time for unloading so
	// the landing, lid and audio cues keep their existing offsets from payout.
	internal static float ArrivalStart(bool cabin) => cabin ? -CargoHandoff.End : 0f;
	internal float EndTime(bool returning, bool cabin) =>
		Duration(returning) + (returning && cabin ? CargoHandoff.End : 0f);
	internal CargoHandoff HandoffAt(float t, bool returning) =>
		new(returning ? t - Duration(true) : -t);
	internal float SlingCue(bool returning) =>
		returning ? Duration(true) + CargoHandoff.Release : -CargoHandoff.Release;

	internal float Airborne(float t, bool returning)
	{
		if (!returning) return Math.Clamp(1f - HoistPolicy.LoweredLength(Math.Max(0f, t), Length) / Length, 0f, 1f);
		if (t <= LiftStart) return 0f;
		if (t >= Duration(true)) return 1f;

		// Integrate a smooth speed ramp at each end. The motor takes the
		// weight gradually and reaches zero speed before the aircraft leaves.
		float elapsed = t - LiftStart;
		float near = Math.Min(elapsed, ReelIn - elapsed);
		float x = near / _liftRamp;
		float travel = near < _liftRamp ? near * x * x * (1f - .5f * x) : near - .5f * _liftRamp;
		float fraction = travel / (ReelIn - _liftRamp);
		return elapsed <= ReelIn * .5f ? fraction : 1f - fraction;
	}

	internal float Opening(float t, bool returning) =>
		Math.Clamp((returning ? Door - t : t - PayOut - Settle) / Door, 0f, 1f);

	// The wire goes taut before the four straps straighten. At touchdown
	// the beam settles first, then the bare wire bows in the rotor wash.
	internal float Slack(float t, bool returning) => returning
		? 1f - Ramp(t, Door + .2f * TakeUp, LiftStart)
		: Ramp(t, PayOut, PayOut + .8f * Settle);

	internal float WireSlack(float t, bool returning) => returning
		? 1f - Ramp(t, Door, Door + .32f * TakeUp)
		: Ramp(t, PayOut + .64f * Settle, PayOut + Settle);

	// Reuse the hoist's short knock for ground and lid contact. One click
	// already contains two transients, matching the staggered pair of catches.
	internal float KnockAt(bool returning) => returning ? Door * (1f - .32f) : PayOut;
	internal float ClickAt(bool returning) => returning ? Door * (1f - .13f) : PayOut + Settle + Door * .16f;

	internal float MotorPitch(float t, bool returning)
	{
		if (returning)
		{
			if (t < Door || t >= Duration(true)) return 0f;
			float speed = Ramp(t, LiftStart, LiftStart + _liftRamp)
				* (1f - Ramp(t, Duration(true) - _liftRamp, Duration(true)));
			return .73f + .23f * speed;
		}
		if (t >= PayOut + Settle) return 0f;
		float ramp = Math.Min(HoistPolicy.LowerRampSeconds, PayOut / 3f);
		return .81f + .23f * Ramp(t, 0, ramp) * (1f - Ramp(t, PayOut - ramp, PayOut));
	}

	// Start levelling early enough that a downhill corner never cuts into
	// the supporting plane. Smoothstep's largest output/input ratio is 1.125.
	internal static float TiltShare(float clearance, float upDot, float width, float depth)
	{
		float radius = .5f * MathF.Sqrt(width * width + depth * depth);
		float tilt = MathF.Acos(Math.Clamp(upDot, -1f, 1f));
		return Ramp(clearance, 0f, Math.Max(.23f, 1.13f * radius * tilt));
	}

	internal static float WireBow(float span, float slack) =>
		Math.Min(.18f, .043f * MathF.Sqrt(Math.Max(0f, span))) * slack;

	internal static float Ramp(float t, float start, float end)
	{
		float x = Math.Clamp((t - start) / (end - start), 0f, 1f);
		return x * x * (3f - 2f * x);
	}

	internal static float Latch(float open, bool left) => -151f * Ramp(open, left ? .08f : .13f, left ? .23f : .28f);
	internal static float Lid(float open, bool returning = false) => returning
		? 112f * Ramp(open, .32f, .98f)
		: 117f * Ramp(open, .32f, .81f) - 8f * Ramp(open, .81f, .91f) + 3f * Ramp(open, .91f, 1f);
}

// Times are relative to the end of the normal reel-in. Work in b_vhc_main
// space so the doorway and the load stay aligned as the helicopter hovers.
internal readonly struct CargoHandoff
{
	internal const float End = 2.62f;
	internal const float Release = .48f;
	internal const float DoorTravel = 1.75f;
	internal const float ArrivalDoorClosed = 1.18f;
	private static readonly Vector3 Sill = new(1.695f, .42f, 1.521f);
	private readonly float _time;
	internal CargoHandoff(float time) => _time = time;

	internal float Slide => DoorTravel * CargoMotion.Ramp(_time, -ArrivalDoorClosed, -.39f)
		* (1f - CargoMotion.Ramp(_time, 1.95f, 2.57f));
	internal float Align => CargoMotion.Ramp(_time, -.58f, .29f);
	internal float Gather => CargoMotion.Ramp(_time, Release, .70f);
	internal float Recover => CargoMotion.Ramp(_time, .70f, 1.15f);
	internal float BeamHeight => 1.60f - .65f * Align;
	private float Lift => .46f * CargoMotion.Ramp(_time, .99f, 1.42f);
	private float Pull => 1.34f * CargoMotion.Ramp(_time, 1.32f, 2.08f);
	internal Vector3 RailTip => new(.955f + 1.34f * CargoMotion.Ramp(_time, .20f, .70f) - Pull,
		Sill.Y + Lift, Sill.Z);

	// Bring the inboard skid over the lip before releasing the sling.
	// The stock cabin has a row of seats just inside the door.
	internal Vector3 CasePosition(Vector3 free)
	{
		float dock = CargoMotion.Ramp(_time, -.06f, Release);
		return new Vector3(
			free.X + (Sill.X - free.X) * dock - Pull,
			free.Y + (Sill.Y - free.Y) * Align + Lift,
			free.Z + (Sill.Z - free.Z) * Align);
	}

	// The bar stays on the hook and turns fore-and-aft as it comes home.
	internal Vector3 ParkedBeam => Vector3.Lerp(Sill + .95f * Vector3.UnitY,
		new Vector3(HoistPolicy.PulleyRight, 1.445f, HoistPolicy.PulleyForward), Recover);
}

// A cable can pull but cannot push. Integrate the load in world space, project
// onto the paid-out length, then resolve contact against the landing surface.
// This stays local to the visual. A dynamic collider could push a nearby PMC
// and move the interaction away from a player using the transfer screen.
internal sealed class CargoSuspension
{
	private Vector3 _previousPulley, _velocity;
	private float _previousLength;
	internal Vector3 Foot { get; private set; }

	internal CargoSuspension(Vector3 pulley, Vector3 releaseVelocity)
	{
		_previousPulley = pulley;
		_previousLength = CargoMotion.LockHeight;
		Foot = pulley - Vector3.UnitY * _previousLength;
		_velocity = releaseVelocity;
	}

	// Freeze the footprint while the player is loading, including through
	// a long inventory frame. Feed the actual slant distance back to the
	// solver so taking up a sideways cable cannot jerk the case off the ground.
	private Vector3 _pickup;
	private bool _planted;

	internal void Advance(CargoMotion motion, float time, bool returning, Vector3 pulley, Vector3 normal, float seconds)
	{
		if (!HoistPolicy.IsFinite(seconds) || seconds <= 0f) return;
		if (!returning && time <= 0f)
		{
			// Track the hovering aircraft without spending the release impulse
			// or building up pendulum motion while the rails hold the case.
			_previousPulley = pulley;
			Foot = pulley - Vector3.UnitY * _previousLength;
			return;
		}
		if (!returning) seconds = Math.Min(seconds, time);
		float air = motion.Airborne(time, returning);
		if (_planted && air <= 0f)
		{
			_previousPulley = pulley;
			_previousLength = Vector3.Distance(pulley, _pickup);
			return;
		}

		float extended = returning ? Vector3.Distance(pulley, _pickup) : pulley.Y;
		float length = extended + (CargoMotion.LockHeight - extended) * air;
		if (!returning) length += .12f * motion.Slack(time, false);

		// Ignore the original slope after the load is aboard.
		bool carried = returning && air >= .999f;
		Step(pulley, length, carried ? new Vector3(0, pulley.Y - 10f, 0) : Vector3.Zero,
			carried ? Vector3.UnitY : normal, seconds);

		if (!returning && time >= motion.PayOut + CargoMotion.Settle)
		{
			Foot -= normal * Vector3.Dot(Foot, normal);
			_pickup = Foot;
			_velocity = Vector3.Zero;
			_planted = true;
			_previousLength = Vector3.Distance(pulley, Foot);
		}
	}

	internal void Step(Vector3 pulley, float length, Vector3 floor, Vector3 normal, float seconds)
	{
		if (!HoistPolicy.IsFinite(seconds) || seconds <= 0f) return;
		length = Math.Max(CargoMotion.LockHeight, length);
		var travel = pulley - _previousPulley;
		// Rebase on animation cuts and very large hitches. Neither should impart
		// a one-frame impulse to the suspended case.
		if (seconds > .25f || travel.LengthSquared() > 16f)
		{
			Foot = pulley - Vector3.UnitY * length;
			_velocity = Vector3.Zero;
			_previousLength = length;
			_previousPulley = pulley;
			travel = Vector3.Zero;
			seconds = 1f / 60f;
		}
		int count = Math.Max(1, (int)MathF.Ceiling(seconds * 120f));
		float dt = seconds / count;
		for (int i = 1; i <= count; ++i)
		{
			float t = (float)i / count;
			var pivot = _previousPulley + travel * t;
			float limit = _previousLength + (length - _previousLength) * t;
			Vector3 old = Foot;
			_velocity -= Vector3.UnitY * (HoistPolicy.Gravity * dt);
			_velocity *= 1f / (1f + .39f * dt);
			Vector3 next = old + _velocity * dt;
			Vector3 line = next - pivot;
			if (line.LengthSquared() > limit * limit)
				next = pivot + Vector3.Normalize(line) * limit;
			_velocity = (next - old) / dt;
			float clearance = Vector3.Dot(next - floor, normal);
			if (clearance <= 0f)
			{
				next -= normal * clearance;
				float impact = Vector3.Dot(_velocity, normal);
				_velocity -= normal * impact;
				// Static friction must be able to oppose the downhill component
				// of gravity. Viscous damping alone leaves the case creeping.
				float speed = _velocity.Length();
				float friction = .62f * Math.Max(0f, -impact);
				if (speed <= friction + .002f) _velocity = Vector3.Zero;
				else _velocity *= (speed - friction) / speed;
				if (impact < -.25f) _velocity -= normal * (.12f * impact);
				if (_velocity == Vector3.Zero && Math.Abs(Vector3.Dot(old - floor, normal)) < .0001f)
					next = old;
			}
			Foot = next;
		}
		_previousPulley = pulley;
		_previousLength = length;
	}
}
