using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class JetTrailMotion
{
	// The existing packet carries the end time and an origin on the straight
	// flight animation. Derive the start per streak, independent of packet order.
	internal static bool TryWindow(A10TracerSegment segment, Vector3 reference, Vector3 forward,
		out float start, out float end)
	{
		end = segment.ImpactDelaySeconds;
		start = segment.FlightTimeSeconds > 0f ? segment.DelaySeconds :
			Mathf.Max(0f, Vector3.Dot(segment.ProjectileOrigin - reference, forward) / A10ShotPlanner.StrafeSpeed);
		return segment.IsValid && start >= 0f && end > start && end < 30f &&
			(segment.TracerEnd - reference).sqrMagnitude < 25000000f;
	}

	internal static bool Sample(Vector3 source, Vector3 destination, float progress,
		out Vector3 tail, out Vector3 head)
	{
		tail = head = destination;
		if (!(progress >= 0f && progress < 1f)) return false;
		Vector3 path = destination - source;
		float distance = path.magnitude;
		if (!(distance > 0.01f)) return false;
		// Shorten near the ground. A stationary end segment looks suspended
		// when viewed from the side and persists after the effect has landed.
		float left = 1f - progress;
		float length = Mathf.Min(0.095f, (9f + 90f * left) / distance);
		head = source + path * progress;
		tail = source + path * Mathf.Max(0f, progress - length);
		return true;
	}
}
