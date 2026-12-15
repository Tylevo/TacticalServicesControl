using System;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// A pass starts well outside the map. Fly through the first crossing, then
// roll out on the returning line shortly before the second set of effects.
internal sealed class JetReturnPath
{
	internal const float OutboundSeconds = 18f;
	internal const float MinimumSpacing = ServiceDefaults.MinReturnSeconds;
	internal const float RolloutSeconds = 6.5f;
	private const int Samples = 128;
	private readonly float[] _distance = new float[Samples + 1];
	private readonly Vector3 _start, _outbound, _inbound, _finish;
	private readonly float _entrySpeed, _climb;
	private readonly float _duration;
	private float _adjustFrom, _correction;

	internal static float Spacing(float configured) =>
		configured >= MinimumSpacing ? Math.Min(ServiceDefaults.MaxReturnSeconds, configured) : MinimumSpacing;

	internal static Vector3 ReturnDirection(Vector3 direction)
	{
		// Rotate the return crossing 55 degrees away from the outbound track.
		Vector3 d = A10ShotPlanner.GetAircraftForward(direction);
		return d * 0.57357644f + Vector3.Cross(Vector3.up, d) * 0.81915204f;
	}

	internal static bool Matches(string first, string second)
	{
		const string suffix = ":pass:0";
		return first != null && first.Length > suffix.Length &&
			first.EndsWith(suffix, StringComparison.Ordinal) &&
			second != null && second.Length == first.Length && second[second.Length - 1] == '1' &&
			string.CompareOrdinal(first, 0, second, 0, first.Length - 1) == 0;
	}

	internal JetReturnPath(Vector3 current, Vector3 forward, float speed, Vector3 centre,
		Vector3 returnDirection, float secondsUntilPass)
	{
		_duration = secondsUntilPass + RolloutSeconds;
		_entrySpeed = speed;
		float extra = Math.Max(0f, _duration - (MinimumSpacing - OutboundSeconds + RolloutSeconds));
		_start = current;
		_outbound = current + forward * (3200f + extra * 120f);
		_finish = A10ShotPlanner.GetOriginalAircraftOrigin(centre, returnDirection)
			- returnDirection * (A10ShotPlanner.StrafeSpeed * RolloutSeconds);
		_inbound = _finish + returnDirection * (1650f + extra * 90f);
		_climb = 150f + 5f * extra;

		// Sample once. Uniform Bezier time would all but stop at the apex.
		Vector3 previous = current;
		for (int i = 1; i <= Samples; ++i)
		{
			Vector3 next = Point((float)i / Samples);
			_distance[i] = _distance[i - 1] + Vector3.Distance(previous, next);
			previous = next;
		}
	}

	private Vector3 Point(float t)
	{
		float s = 1f - t;
		return _start * (s * s * s) + _outbound * (3f * s * s * t) +
			_inbound * (3f * s * t * t) + _finish * (t * t * t) +
			Vector3.up * (16f * _climb * t * t * s * s);
	}

	private static float Smooth(float x)
	{
		x = Math.Max(0f, Math.Min(1f, x));
		return x * x * (3f - 2f * x);
	}

	// Only the second acceptance tells a peer the actual start time. Blend
	// transport jitter out over the remaining turn without moving the plane on receipt.
	internal void Confirm(float elapsed)
	{
		_adjustFrom = elapsed;
		_correction = _duration - (elapsed + RolloutSeconds);
	}

	internal bool Sample(float elapsed, out Vector3 position, out Vector3 heading, out float bank)
	{
		float blend = Math.Max(0f, Math.Min(1f, (elapsed - _adjustFrom) / RolloutSeconds));
		// Severe jitter may leave very little arc before rollout. Keep the
		// clock monotone even if the normal easing would briefly run backwards.
		float ease = _correction < -4f ? blend : Smooth(blend);
		float clock = elapsed + _correction * ease;
		if (clock >= _duration)
		{
			heading = (_finish - _inbound).normalized;
			position = _finish + heading * ((clock - _duration) * A10ShotPlanner.StrafeSpeed);
			bank = 0f;
			return true;
		}

		float u = Math.Max(0f, clock / _duration);
		float v = 1f - u;
		float distance = _distance[Samples] * Smooth(u) +
			_duration * u * v * (_entrySpeed * v - A10ShotPlanner.StrafeSpeed * u);
		int lo = 0, hi = Samples;
		while (hi - lo > 1)
		{
			int mid = (lo + hi) / 2;
			if (_distance[mid] < distance) lo = mid;
			else hi = mid;
		}
		float t = (lo + (distance - _distance[lo]) / (_distance[hi] - _distance[lo])) / Samples;
		float s = 1f - t;
		position = Point(t);
		heading = ((_outbound - _start) * (3f * s * s) + (_inbound - _outbound) * (6f * s * t) +
			(_finish - _inbound) * (3f * t * t) + Vector3.up * (32f * _climb * t * s * (s - t))).normalized;
		bank = -(22f + 35f * Smooth((u - 0.18f) / 0.40f)) *
			Smooth(clock / 2.8f) * Smooth((_duration - clock) / 3.6f);
		return false;
	}
}
