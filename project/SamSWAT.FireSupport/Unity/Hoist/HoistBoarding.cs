using System;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Both clients sample the same times relative to the end of the vertical
// lift. Positions are in b_vhc_main space so they follow the moving cabin.
internal readonly struct HoistBoarding
{
	internal const float Duration = 2.60f;
	internal const float OffHook = .95f;
	internal const float Shut = 2.34f;
	internal const float Travel = 1.75f;
	private static readonly Vector3 Threshold = new(1.66f, .37f, 1.46f);
	internal static readonly Vector3 Inside = new(.34f, .35f, 1.46f);
	internal static readonly Vector3 Latch = new(1.65f, 1.42f, 1.46f);
	internal static readonly Vector3 Parked = new(HoistPolicy.PulleyRight, HoistPolicy.PulleyUp - .30f, HoistPolicy.PulleyForward);
	private readonly float _time;
	internal HoistBoarding(float time) => _time = time;
	internal float Slide => Travel * Ramp(-1.14f, -.31f) * (1f - Ramp(1.69f, Shut));
	internal float Crouch => Ramp(-.54f, .50f);
	internal float Release => Ramp(.13f, .81f);
	internal float Reel => Ramp(OffHook, 1.53f);
	internal bool Finished => _time >= Duration;

	// Clear the sill outside the airframe, then lower onto the deck in
	// the aisle between the seat rows. End with room for a backpack.
	internal Vector3 Feet(Vector3 suspended)
	{
		float rise = Ramp(0f, .64f);
		float settle = Ramp(1.17f, 1.64f);
		Vector3 ledge = Vector3.Lerp(suspended, Threshold, rise);
		float pull = Ramp(.64f, 1.61f);
		return new Vector3(ledge.X + (Inside.X - ledge.X) * pull,
			ledge.Y + (Inside.Y - Threshold.Y) * settle, ledge.Z);
	}

	internal Vector3 Hook(Vector3 suspendedHook)
	{
		return Vector3.Lerp(Vector3.Lerp(suspendedHook, Latch, Ramp(0f, .69f)), Parked, Reel);
	}

	private float Ramp(float begin, float end)
	{
		float x = Math.Clamp((_time - begin) / (end - begin), 0f, 1f);
		return x * x * (3f - 2f * x);
	}
}
