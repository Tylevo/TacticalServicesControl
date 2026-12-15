using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class ExtractionRoutingTests
{
	[RegressionTest]
	private static void OnlyAConfirmedSoloRouteCanStopTheSession()
	{
		AssertEx.Equal(ExtractionRoute.Solo, ExtractionRouting.Resolve(false, null));
		AssertEx.Equal(ExtractionRoute.Unavailable, ExtractionRouting.Resolve(true, null));
		foreach (bool detected in new[] { false, true })
		{
			int count = 0;
			Exception? failure = null;
			AssertEx.Equal(ExtractionRoute.Unavailable, ExtractionRouting.Resolve(detected,
				() => throw new InvalidOperationException("handoff"), ex => failure = ex));
			AssertEx.True(failure is InvalidOperationException);
			AssertEx.Equal(ExtractionRoute.Unavailable, ExtractionRouting.Resolve(detected, () => { count++; return false; }));
			AssertEx.Equal(1, count);
			AssertEx.Equal(ExtractionRoute.Fika, ExtractionRouting.Resolve(detected, () => true));
		}
	}

	[RegressionTest]
	private static void ARehearsalHasNoExitEndpointOrTeamSeats()
	{
		string source = Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project", "Tylevo.TacticalServicesControl.Fulton", "Fulton");
		var sequence = File.ReadAllText(Path.Combine(source, "FultonSequence.cs"));
		AssertEx.Contains("LowerInsteadOfExtract = developerRun || lowerInsteadOfExtract;", sequence);
		AssertEx.Contains("ExtractionEndpoint = LowerInsteadOfExtract ? null : extractionEndpoint;", sequence);
		var publishing = Directory.GetFiles(source, "FultonSequence*.cs").Select(File.ReadAllText)
			.Single(code => code.Contains("UpdateSeats(f);", StringComparison.Ordinal));
		AssertEx.Contains("!_options.IsCargo && !_options.LowerInsteadOfExtract &&", publishing);
	}

	[RegressionTest]
	private static void EverySessionStopRequiresAConfirmedSoloRoute()
	{
		foreach (string path in new[] {
			"SamSWAT.FireSupport/Unity/HeliExfiltrationPoint.cs",
			"SamSWAT.FireSupport/Unity/Hoist/HoistExtractionPoint.cs",
			"Tylevo.TacticalServicesControl.Fulton/Fulton/FultonService.cs" })
		{
			var code = File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project", path));
			AssertEx.Contains("route == ExtractionRoute.Solo && Singleton<AbstractGame>.Instance is ISessionStopper", code);
		}
	}
}
