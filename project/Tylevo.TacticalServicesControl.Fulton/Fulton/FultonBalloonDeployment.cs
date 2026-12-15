using System;
using System.Numerics;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>The balloon at one moment of the launch.</summary>
public readonly struct FultonBalloonPhase
{
	public FultonBalloonPhase(bool visible, float scale, float climb, Vector2 wobble)
	{
		Visible = visible;
		Scale = scale;
		Climb = climb;
		Wobble = wobble;
	}

	public bool Visible { get; }
	/// <summary>The envelope's size: the packed balloon (<see cref="FultonBalloonLaunch.PackedScale"/>) to full (1).</summary>
	public float Scale { get; }
	/// <summary>How far the line's ring has come from the kit's mouth to its station, 0..1.</summary>
	public float Climb { get; }
	/// <summary>Pitch (X) and roll (Y) of the filling envelope, degrees, dying away as it fills.</summary>
	public Vector2 Wobble { get; }
}

/// <summary>
/// Times are relative to the start of the kit opening. The lid swings clear at launch
/// before the packed balloon leaves the canister at <see cref="FireTime"/>. It inflates
/// during the climb. The clips stay on the kit until the line pulls tight.
/// </summary>
public static class FultonBalloonLaunch
{
	/// <summary>The packed balloon's size, of full size, as it leaves the mouth.</summary>
	public const float PackedScale = 0.12f;
	/// <summary>It leaves the mouth this long after the lid is kicked (the lid is past standing by then).</summary>
	public const float FireDelay = 0.06f;
	/// <summary>From leaving the mouth to full size.</summary>
	public const float FillSeconds = 1.1f;
	/// <summary>How fast it leaves the mouth, m/s.</summary>
	public const float MuzzleSpeed = 14f;
	/// <summary>The kicked lid reaches the wall this long after the launch, and bounces off it twice.</summary>
	public const float LidSwingSeconds = 0.16f;
	/// <summary>The balloon is clear of the kit this long after it is fired (1.4 m up): the harness under it shows and can be reached.</summary>
	public const float ClearSeconds = 0.1f;

	public static float LaunchTime(float kitDeploySeconds) => kitDeploySeconds;

	public static float FireTime(float kitDeploySeconds) => kitDeploySeconds + FireDelay;

	public static float RiseEndTime(float kitDeploySeconds, float balloonRiseSeconds) => kitDeploySeconds + balloonRiseSeconds;

	/// <summary>When the balloon is clear of the kit's mouth.</summary>
	public static float ClearOfKitTime(float kitDeploySeconds) => FireTime(kitDeploySeconds) + ClearSeconds;

	/// <summary>
	/// The lid's angle from closed, degrees, <paramref name="sinceLaunch"/> seconds after the kick: thrown open, it hits
	/// the wall at <see cref="LidSwingSeconds"/> as it comes down the side to <paramref name="openDegrees"/>, bounces off it
	/// twice and rests there.
	/// </summary>
	public static float LidDegrees(float sinceLaunch, float openDegrees)
	{
		if (!(sinceLaunch > 0f))
		{
			return 0f;
		}

		// A single fast stroke to the stop. Each impact gives up speed and shortens
		// the next swing. Keep the same first impact for the lid audio and balloon.
		float t = sinceLaunch / LidSwingSeconds;
		if (t <= 1f) return openDegrees * t * (1.40f - .40f * t);
		if (t >= 3.2f) return openDegrees;
		float u = t < 2.4f ? (t - 1f) / 1.4f : (t - 2.4f) / .8f;
		float bounce = t < 2.4f ? .094f : .016f;
		return openDegrees * (1f - bounce * 4f * u * (1f - u));
	}

	/// <summary>
	/// The balloon at <paramref name="clock"/>, for a climb of <paramref name="pathMeters"/> from the mouth to the line's ring
	/// at its station: it leaves the mouth at <see cref="MuzzleSpeed"/>, speeds up and slows to a stop on the station at the
	/// end of the rise, filling to full size in <see cref="FillSeconds"/>.
	/// </summary>
	public static FultonBalloonPhase Evaluate(float clock, float kitDeploySeconds, float balloonRiseSeconds, float pathMeters)
	{
		float fire = FireTime(kitDeploySeconds);
		if (clock < fire)
		{
			return new FultonBalloonPhase(false, PackedScale, 0f, Vector2.Zero);
		}

		float t = clock - fire;
		float fill = Math.Clamp(t / FillSeconds, 0f, 1f);
		float grow = 1f - (1f - fill) * (1f - fill) * (1f - fill);
		float scale = PackedScale + (1f - PackedScale) * grow;
		float duration = Math.Max(0.2f, RiseEndTime(kitDeploySeconds, balloonRiseSeconds) - fire);
		return new FultonBalloonPhase(true, scale, Climb(t / duration, StartSlope(duration, pathMeters)), Wobble(t));
	}

	/// <summary>The climb's start, as a share of its average pace: the mouth's speed over the climb's average speed.</summary>
	public static float StartSlope(float duration, float pathMeters) =>
		Math.Clamp(MuzzleSpeed * duration / Math.Max(1f, pathMeters), 0.2f, 2.5f);

	/// <summary>
	/// The share of the climb at <paramref name="u"/> of its time (0..1): leaving at <paramref name="startSlope"/> times
	/// the average pace and stopping on the station (a cubic: no jump, no overshoot, monotonic for slopes up to 3).
	/// </summary>
	public static float Climb(float u, float startSlope)
	{
		float x = Math.Clamp(u, 0f, 1f);
		float k = startSlope;
		return k * x + (3f - 2f * k) * x * x + (k - 2f) * x * x * x;
	}

	/// <summary>The envelope rocking as it fills, degrees (pitch, roll), gone within about two seconds.</summary>
	public static Vector2 Wobble(float sinceFired)
	{
		if (!(sinceFired > 0f))
		{
			return Vector2.Zero;
		}

		float fade = MathF.Exp(-sinceFired / 0.45f);
		return new Vector2(9f * fade * MathF.Sin(2f * MathF.PI * 2.2f * sinceFired), 7f * fade * MathF.Sin(2f * MathF.PI * 1.7f * sinceFired + 0.9f));
	}
}
