using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class A10AudioTimingTests
{
	[RegressionTest]
	private static void SoundOrderDependsOnListenerDistanceFromEachEvent()
	{
		const float fireTime = 10f;
		const float impactTime = 10.5f;

		float gunNearImpact = A10AudioTiming.ArrivalTime(fireTime, 686f);
		float hitNearImpact = A10AudioTiming.ArrivalTime(impactTime, 34.3f);
		AssertEx.Near(12f, gunNearImpact, 0.001f, "gun sound travels from the muzzle");
		AssertEx.Near(10.6f, hitNearImpact, 0.001f, "impact sound travels from the simulated hit");
		AssertEx.True(hitNearImpact < gunNearImpact);

		float gunNearMuzzle = A10AudioTiming.ArrivalTime(fireTime, 34.3f);
		float hitFarFromMuzzle = A10AudioTiming.ArrivalTime(impactTime, 686f);
		AssertEx.True(gunNearMuzzle < hitFarFromMuzzle);
		AssertEx.Equal(impactTime, A10AudioTiming.ArrivalTime(impactTime, 0f));
	}

	[RegressionTest]
	private static void ImpactCueUsesEarliestSimulatedImpactIncludingFlightTime()
	{
		var firstFired = new A10TracerSegment { DelaySeconds = 0f, FlightTimeSeconds = 1.2f, IsValid = true };
		var firstImpact = new A10TracerSegment { DelaySeconds = 0.4f, FlightTimeSeconds = 0.5f, IsValid = true };
		var invalid = new A10TracerSegment { DelaySeconds = 0.1f };
		var badDelay = new A10TracerSegment { DelaySeconds = float.NaN, IsValid = true };

		AssertEx.True(A10AudioTiming.TryFindFirstImpact(new[] { firstFired, invalid, badDelay, firstImpact }, out var selected));
		AssertEx.Near(0.9f, selected.ImpactDelaySeconds, 0.001f, "earliest impact can come from a later shot");
		AssertEx.False(A10AudioTiming.TryFindFirstImpact(new[] { invalid, badDelay }, out _));
	}

	[RegressionTest]
	private static void FikaUsesTheAlignedTraceClockAndSchedulesOneImpactCuePerBurst()
	{
		string project = Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project");
		string interop = File.ReadAllText(Path.Combine(project, "SamSWAT.FireSupport.Fika.Interop", "FikaIntegration.cs"));
		string network = File.ReadAllText(Path.Combine(project, "SamSWAT.FireSupport", "Unity", "Vehicles", "A10TracerNetworking.cs"));
		string aircraft = File.ReadAllText(Path.Combine(project, "SamSWAT.FireSupport", "Unity", "Vehicles", "A10Behaviour.cs"));

		AssertEx.Contains("playImpactAudio: packet.SegmentOffset == 0", interop);
		AssertEx.Contains("ScheduleImpactAudio(pending.Segments, localFireStartTime, pending.CancellationToken)", network);
		AssertEx.Contains("firstImpact.TracerEnd", aircraft);
		AssertEx.Contains("fireStart + firstImpact.ImpactDelaySeconds", aircraft);
		AssertEx.Contains("PlayStrikeCue(shot.ProjectileOrigin", aircraft);
		AssertEx.Contains("float untilArrival = arrival - Time.time;", aircraft);
	}
}
