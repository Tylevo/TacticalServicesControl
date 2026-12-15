using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Numerics;

internal static class FultonTeamTests
{
	private static FultonTeam Open() => new() { Launch = true, Brace = 80f, Duration = 9f };
	private static FultonRequest Ask(string who, FultonAsk action) => new() { Player = who, Stream = 12, Action = action };
	private static bool Act(FultonTeam t, string id, FultonAsk a, float time, bool near = true) =>
		t.Apply(Ask(id, a), 12, time, near);

	[RegressionTest]
	private static void GuestCaseConfirmationCannotClaimOrChangeASeat()
	{
		FultonRequests.Reset();
		try
		{
			var t = Open();
			t.Fit = true;
			var ready = Ask("guest", FultonAsk.CaseReady);
			FultonRequests.Receive(ready);
			AssertEx.Equal(ready, AssertEx.NotNull(FultonRequests.Take()));
			AssertEx.False(t.Apply(ready, 12, 1f, true));
			AssertEx.Equal(-1, t.Find("guest"));
			AssertEx.Equal("", t.Launcher);
			AssertEx.True(Act(t, "guest", FultonAsk.Fit, 2));
			AssertEx.False(t.Apply(ready, 12, 9f, true));
			AssertEx.Equal(FultonSeat.Fitting, t.State[t.Find("guest")]);
		}
		finally { FultonRequests.Reset(); }
	}

	[RegressionTest]
	private static void SharedBalloonIsPulledOnceAndThreeSparesAreExclusive()
	{
		var t = Open();
		AssertEx.False(t.Apply(Ask("p", FultonAsk.Launch), 11, 0, true));
		AssertEx.False(Act(t, "a", FultonAsk.Launch, 1, false));
		AssertEx.True(Act(t, "a", FultonAsk.Launch, 1));
		AssertEx.False(Act(t, "b", FultonAsk.Launch, 1));
		AssertEx.False(Act(t, "b", FultonAsk.Fit, 2));
		t.Fit = true;
		foreach (string id in new[] { "a", "b", "c" })
		{
			AssertEx.True(Act(t, id, FultonAsk.Fit, 10));
			AssertEx.False(Act(t, id, FultonAsk.Fit, 11));
		}
		AssertEx.False(Act(t, "d", FultonAsk.Fit, 11));
		AssertEx.True(Act(t, "b", FultonAsk.Leave, 12, false));
		AssertEx.True(Act(t, "d", FultonAsk.Fit, 13));
		AssertEx.Equal(1, t.Find("d"));
		AssertEx.Equal(-1, t.Find("b"));
		AssertEx.False(Act(t, "b", FultonAsk.Clipped, 14));
	}

	[RegressionTest]
	private static void OnlyFinishedAndNearbyPlayersCanBoard()
	{
		var t = Open();
		t.Fit = t.Clip = true;
		foreach (string id in new[] { "a", "b", "c" })
		{
			AssertEx.False(Act(t, id, FultonAsk.Clip, 8));
			AssertEx.True(Act(t, id, FultonAsk.Fit, 10));
			AssertEx.False(Act(t, id, FultonAsk.Fitted, 11));
			AssertEx.True(Act(t, id, FultonAsk.Fitted, 28.4f));
			if (id == "c") continue;
			AssertEx.True(Act(t, id, FultonAsk.Clip, 30));
			AssertEx.False(Act(t, id, FultonAsk.Clipped, 30.5f));
			AssertEx.True(Act(t, id, FultonAsk.Clipped, 34));
		}
		for (int i = 0; i < 3; i++) t.Check(i, t.Brace, i != 1, true);
		AssertEx.Equal(FultonSeat.Riding, t.State[0]);
		AssertEx.Equal(FultonSeat.Empty, t.State[1]);
		AssertEx.Equal(FultonSeat.Empty, t.State[2]);
		AssertEx.False(Act(t, "d", FultonAsk.Fit, 81));
		t.Towing = true;
		AssertEx.False(Act(t, "a", FultonAsk.Leave, 81));
	}

	[RegressionTest]
	private static void LostAndTimedOutReservationsFreeTheirBays()
	{
		var t = Open();
		t.Fit = true;
		AssertEx.True(Act(t, "a", FultonAsk.Fit, 15));
		AssertEx.True(Act(t, "b", FultonAsk.Fit, 15));
		t.Check(0, 16, false, false);
		t.Check(1, 40, true, false);
		AssertEx.Equal(-1, t.Find("a"));
		AssertEx.Equal(-1, t.Find("b"));
		FultonRequests.Reset();
		FultonRequests.Receive(Ask("one", FultonAsk.Fit));
		FultonRequests.Reset();
		AssertEx.Null(FultonRequests.Take());
	}

	[RegressionTest]
	private static void TeamFramesPreserveBoardingAndFinalConfirmationBeforeCleanup()
	{
		var team = Open();
		team.Fit = true;
		team.Root = new(5, 10, -16);
		team.Site = new(-3, 1, 7);
		var scene = new FultonSceneFrame { Owner = "host", Stream = 12, Number = 1, Flags = FultonView.Kit, Team = team.Copy() };
		AssertEx.True(Act(team, "a", FultonAsk.Fit, 7));
		var next = new FultonSceneFrame { Owner = "host", Stream = 12, Number = 2, Flags = FultonView.Kit, Team = team.Copy() };
		AssertEx.True(next.Changed(scene));
		var copy = AssertEx.NotNull(FultonSceneFrame.Decode(next.Encode()));
		AssertEx.Equal(team.Root, copy.Team.Root);
		AssertEx.Equal(team.Site, copy.Team.Site);
		AssertEx.Equal("a", copy.Team.Members[0]);
		AssertEx.Equal(FultonSeat.Fitting, copy.Team.State[0]);
		copy.Team.Members[1] = "a";
		copy.Team.State[1] = FultonSeat.Fitting;
		AssertEx.False(copy.Valid);
		FultonSceneSync.Reset(client: true);
		try
		{
			FultonSceneSync.Receive(scene);
			next.Team.State[0] = FultonSeat.Riding;
			next.Team.Success = next.Team.Towing = true;
			FultonSceneSync.Receive(next);
			FultonSceneSync.Receive(new FultonSceneFrame { Owner = "host", Stream = 12, Number = 3, Flags = FultonView.End });
			AssertEx.True(AssertEx.NotNull(FultonSceneSync.Sample(.02f)).Team.Success);
			AssertEx.Null(FultonSceneSync.Sample(.02f));
		}
		finally { FultonSceneSync.Reset(); }
	}

	[RegressionTest]
	private static void FailedGuestClipKeepsTheirFittedVestAndTheOtherRidersSlot()
	{
		var t = Open();
		t.Fit = t.Clip = true;
		AssertEx.True(Act(t, "a", FultonAsk.Fit, 4));
		AssertEx.True(Act(t, "b", FultonAsk.Fit, 5));
		AssertEx.True(Act(t, "a", FultonAsk.Fitted, 24));
		AssertEx.True(Act(t, "b", FultonAsk.Fitted, 25));
		AssertEx.True(Act(t, "a", FultonAsk.Clip, 26));
		AssertEx.True(Act(t, "a", FultonAsk.Clipped, 29));
		AssertEx.True(Act(t, "b", FultonAsk.Clip, 34));
		AssertEx.False(Act(t, "a", FultonAsk.RetryClip, 35));
		AssertEx.False(Act(t, "stranger", FultonAsk.RetryClip, 35));
		AssertEx.True(Act(t, "b", FultonAsk.RetryClip, 35, false));
		AssertEx.Equal(FultonSeat.Hooked, t.State[t.Find("a")]);
		AssertEx.Equal(FultonSeat.Worn, t.State[t.Find("b")]);
		AssertEx.True(Act(t, "b", FultonAsk.Clip, 36));
		AssertEx.True(Act(t, "b", FultonAsk.Clipped, 39));
		AssertEx.Equal(FultonSeat.Hooked, t.State[t.Find("b")]);
	}

	[RegressionTest]
	private static void TeamCircuitFitsTheExistingReservation()
	{
		var t = FultonTimingPolicy.Defaults;
		var plan = FultonFlightPlanner.Plan(t);
		var airframe = FultonAirframe.For(FultonAirframeKind.Neptune);
		float after = FultonDressing.RequiredSeconds(t) + FultonInteractionPolicy.TeamExtraSeconds;
		AssertEx.True(FultonDropPlanner.TryPlan(t, plan.CatchHeight, new Vector3(1.8f, 0f, -.6f), 1,
			out var drop, out var why, airframe.ReleaseBehindCatch, airframe.ReleaseAboveCatch, plan.CatchZ, after), why);
		AssertEx.True(drop!.TotalPreCatchSeconds - drop.DeliverySeconds >= after - .05f);
		AssertEx.True(drop.TotalPreCatchSeconds + FultonIngress.MaxSeconds <=
			FultonTimingPolicy.MaxPreCatchSeconds - FultonDropPlanner.PreCatchMarginSeconds);
		// In the December 13 take the caller finished at 35.38s on the kit
		// clock and the observer reached the spares about ten seconds later.
		float decision = drop.TotalPreCatchSeconds - drop.DeliverySeconds -
			Math.Max(t.BraceLeadSeconds, FultonGoAroundPlanner.MinBreakOffSeconds);
		AssertEx.True(decision - 46f > FultonInteractionPolicy.GuestFitLead);
		AssertEx.True(decision - 46f - 20.4f > FultonInteractionPolicy.GuestClipLead);
	}
}
