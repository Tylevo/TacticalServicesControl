using System.Collections.Generic;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class A10AudioTiming
{
	private const float SoundMetresPerSecond = 343f;

	internal static float ArrivalTime(float emissionTime, float distanceMetres) =>
		emissionTime + distanceMetres / SoundMetresPerSecond;

	internal static bool TryFindFirstImpact(IReadOnlyList<A10TracerSegment> segments, out A10TracerSegment first)
	{
		first = default;
		foreach (A10TracerSegment segment in segments)
		{
			float impactDelay = segment.ImpactDelaySeconds;
			if (segment.IsValid && impactDelay >= 0f && !float.IsInfinity(impactDelay) &&
			    (!first.IsValid || impactDelay < first.ImpactDelaySeconds))
			{
				first = segment;
			}
		}
		return first.IsValid;
	}
}
