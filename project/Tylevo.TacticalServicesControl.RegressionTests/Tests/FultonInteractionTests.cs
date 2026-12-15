using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class FultonInteractionTests
{
	[RegressionTest]
	private static void EachActionNeedsItsOwnSelection()
	{
		var next = FultonKitAction.Launch;
		foreach (var expected in new[] { FultonKitAction.Fit, FultonKitAction.Clip, FultonKitAction.None })
		{
			AssertEx.True(FultonInteractionPolicy.PendingAtDecision(next, 20f, 20f), "incomplete kits cannot advance to brace");
			next = FultonInteractionPolicy.After(next, true);
			AssertEx.Equal(expected, next);
		}
		AssertEx.False(FultonInteractionPolicy.PendingAtDecision(next, 21f, 20f));
		AssertEx.Equal(FultonKitAction.Clip, FultonInteractionPolicy.After(FultonKitAction.Launch, false),
			"no case still needs a clip confirmation");
		AssertEx.True(FultonInteractionPolicy.InReach(6.25f, -1.6f));
		AssertEx.False(FultonInteractionPolicy.InReach(6.26f, 0f));
		AssertEx.False(FultonInteractionPolicy.InReach(0f, 1.61f));
	}

	[RegressionTest]
	private static void PlayerHasTimeToPauseBetweenFullLengthMotions()
	{
		FultonTuning d = FultonTimingPolicy.Defaults;
		float decision = FultonDressing.RequiredSeconds(d) - d.BraceLeadSeconds;
		float lead = FultonSuitUpPolicy.MaxSlideSeconds;
		float launch = 9f;
		float fit = launch + lead + FultonLaunchPull.Seconds + 5f;
		float clip = fit + lead + FultonDressing.Last / FultonDressing.Rate + 5f;
		AssertEx.True(FultonInteractionPolicy.CanFinish(FultonKitAction.Launch, true, launch, decision, d.BalloonRiseSeconds));
		AssertEx.True(FultonInteractionPolicy.CanFinish(FultonKitAction.Fit, true, fit, decision, d.BalloonRiseSeconds));
		AssertEx.True(FultonInteractionPolicy.CanFinish(FultonKitAction.Clip, true, clip, decision, d.BalloonRiseSeconds));
		AssertEx.True(clip + lead + FultonClipMotion.Seconds < decision);
		AssertEx.False(FultonInteractionPolicy.CanFinish(FultonKitAction.Fit, true, decision - 15f, decision, d.BalloonRiseSeconds),
			"never squeeze the full vest animation into the old short window");
		AssertEx.True(FultonInteractionPolicy.CanFinish(FultonKitAction.Fit, true, decision - 15f, decision + 25f, d.BalloonRiseSeconds),
			"a go-around gives the same unfinished step more time");
		AssertEx.False(FultonInteractionPolicy.CanFinish(FultonKitAction.None, false, 0, 60, 4));
	}

	[RegressionTest]
	private static void LateFittingCanUseOneAlreadyValidatedReturnPass()
	{
		FultonTuning d = FultonTimingPolicy.Defaults;
		var flight = FultonFlightPlanner.Plan(d);
		float before = Math.Max(d.BraceLeadSeconds, FultonGoAroundPlanner.MinBreakOffSeconds);
		float decision = FultonDressing.RequiredSeconds(d) - before;
		AssertEx.True(FultonGoAroundPlanner.TryPlan(flight, before, 9f, 1, out var turn, out var why), why);
		float late = decision - 4f;
		AssertEx.False(FultonInteractionPolicy.CanFinish(FultonKitAction.Fit, true, late, decision, d.BalloonRiseSeconds));
		float next = decision + turn!.AddedSeconds;
		AssertEx.True(FultonInteractionPolicy.CanFinish(FultonKitAction.Fit, true, late, next, d.BalloonRiseSeconds));
		AssertEx.False(FultonInteractionPolicy.CanFinish(FultonKitAction.Clip, true, next - .5f, next, d.BalloonRiseSeconds));
	}
}
