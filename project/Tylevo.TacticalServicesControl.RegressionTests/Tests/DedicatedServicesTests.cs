using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class DedicatedServicesTests
{
	[RegressionTest]
	private static void OnlyTheApprovedPeerCanPollDuringItsPickup()
	{
		var window = new DedicatedCoverWindow();
		AssertEx.False(window.TryReply(1, true, true, true, false));
		window.Open(5, 30);
		AssertEx.False(window.TryReply(5, false, true, true, false));
		AssertEx.False(window.TryReply(5, true, false, true, false));
		AssertEx.False(window.TryReply(5, true, true, false, false));
		AssertEx.True(window.TryReply(5, true, true, true, false));
		AssertEx.False(window.TryReply(5.1f, true, true, true, false));
		AssertEx.True(window.TryReply(5.5f, true, true, true, false));
		AssertEx.False(window.TryReply(6, true, true, true, true));
		AssertEx.False(window.TryReply(155, true, true, true, false));
	}

	[RegressionTest]
	private static void CoveredPickupReplacesTheRosterAndIgnoresOldOrMissingReplies()
	{
		var bots = new DedicatedCoverRoster<object>();
		var bot = new object();
		var list = new[] { bot };
		AssertEx.False(bots.TryPoll(1, out _));
		bots.Start("first");
		AssertEx.True(bots.TryPoll(2, out int first));
		AssertEx.False(bots.TryPoll(2.1f, out _));
		AssertEx.False(bots.Apply("other", first, 2.1f, list));
		AssertEx.True(bots.Apply("first", first, 2.1f, list));
		AssertEx.False(bots.Apply("first", first, 2.2f, Array.Empty<object>()));
		AssertEx.True(bots.Contains(bot, 2.4f));
		AssertEx.False(bots.Contains(new object(), 2.4f));
		AssertEx.True(bots.TryPoll(2.5f, out int second));
		AssertEx.False(bots.Apply("first", first, 2.6f, list));
		AssertEx.True(bots.Apply("first", second, 2.6f, Array.Empty<object>()));
		AssertEx.False(bots.Contains(bot, 2.6f));
		AssertEx.True(bots.TryPoll(3, out int third));
		AssertEx.True(bots.Apply("first", third, 3.1f, list));
		AssertEx.True(bots.TryPoll(3.5f, out int lost));
		AssertEx.False(bots.Apply("first", lost, 4.2f, list));
		AssertEx.False(bots.Contains(bot, 4.5f));
		AssertEx.True(bots.TryPoll(5, out int old));
		bots.Start("second");
		AssertEx.True(bots.TryPoll(5, out int current));
		AssertEx.False(bots.Apply("first", old, 5.1f, list));
		AssertEx.True(bots.Apply("second", current, 5.1f, list));
		bots.Reset();
		AssertEx.False(bots.Contains(bot, 5.2f));
		AssertEx.False(bots.TryPoll(6, out _));
	}

	[RegressionTest]
	private static void CoveredPickupNeedsTheActiveNegotiatedCallerAndBothHostChecks()
	{
		for (int flags = 0; flags < 32; ++flags)
			AssertEx.Equal(flags == 31, DedicatedServices.CanAcceptCoveredPickup(
				(flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0, (flags & 16) != 0));
	}

	[RegressionTest]
	private static void CoveredPickupReadsHostPriceAndClearsOldOrInvalidOffers()
	{
		try
		{
			DedicatedServices.Cargo = true;
			foreach (var currency in Enum.GetValues<PaymentCurrency>())
			{
				int price = currency == PaymentCurrency.GP ? 3 : 300000;
				var data = DedicatedServices.EncodeCoveredPickup(price, currency);
				DedicatedServices.ApplyCoveredPickup(7, data);
				AssertEx.True(DedicatedServices.CoveredPickup);
				AssertEx.Equal(price, DedicatedServices.EscortCost!.Value);
				AssertEx.Equal(currency, DedicatedServices.EscortCurrency!.Value);
				DedicatedServices.ApplyCoveredPickup(3, data);
				AssertEx.False(DedicatedServices.CoveredPickup);
			}
			foreach (var invalid in new string?[] { null, "", "10", "-5/RUB", "0/2", "5/XXX", "2/GP/GP", "55555555555/RUB" })
			{
				DedicatedServices.ApplyCoveredPickup(4, "0/USD");
				AssertEx.True(DedicatedServices.CoveredPickup);
				DedicatedServices.ApplyCoveredPickup(4, invalid);
				AssertEx.False(DedicatedServices.CoveredPickup);
			}
			AssertEx.True(DedicatedServices.Cargo);
			DedicatedServices.ApplyCoveredPickup(4, "10/EUR");
		}
		finally { DedicatedServices.Reset(); }
		AssertEx.False(DedicatedServices.CoveredPickup);
	}

	private static FultonSceneFrame Pose(int number) => new()
	{
		Owner = "caller", Stream = 7, Number = number, Time = number / 20f,
		Flags = FultonView.Kit, Team = new FultonTeam { Fit = true, Duration = 11f }
	};

	[RegressionTest]
	private static void AGuestCannotStartReplayOrFinishSomeoneElsesPickup()
	{
		var lease = new DedicatedPickup("caller", 7, 0);
		AssertEx.False(lease.Accept("guest", Pose(1), .1f));
		var stale = Pose(1);
		stale.Stream--;
		AssertEx.False(lease.Accept("caller", stale, .1f));
		var pose = Pose(1);
		pose.Team.Success = true;
		AssertEx.True(lease.Accept("caller", pose, .1f));
		AssertEx.False(pose.Team.Success);
		AssertEx.False(lease.Accept("caller", Pose(1), .2f));
		AssertEx.True(lease.Complete(true) == null);
		AssertEx.True(lease.Expired(16));
		AssertEx.False(lease.Accept("caller", Pose(2), 16));
		AssertEx.True(lease.End()!.Has(FultonView.End));
		AssertEx.True(lease.End() == null);
	}

	[RegressionTest]
	private static void ThreeGuestsMustEachFitAndClipBeforeAConfirmedExit()
	{
		var lease = new DedicatedPickup("caller", 7, 0);
		AssertEx.True(lease.Accept("caller", Pose(1), .1f));
		var tow = Pose(2);
		tow.Team.Towing = true;
		tow.Team.Tau = 1;
		for (int i = 0; i < 3; i++)
		{
			string guest = "guest" + i;
			tow.Team.Members[i] = guest;
			tow.Team.State[i] = FultonSeat.Riding;
			FultonRequest Ask(FultonAsk action) => new() { Stream = 7, Player = guest, Action = action };
			AssertEx.False(lease.Request(Ask(FultonAsk.Fit), false));
			AssertEx.False(lease.Accept("caller", tow, 1));
			AssertEx.True(lease.Request(Ask(FultonAsk.Fit), true));
			AssertEx.False(lease.Accept("caller", tow, 1));
			AssertEx.False(lease.Request(Ask(FultonAsk.Clipped), true));
			AssertEx.True(lease.Request(Ask(FultonAsk.Fitted), true));
			AssertEx.True(lease.Request(Ask(FultonAsk.Clip), true));
			AssertEx.True(lease.Request(Ask(FultonAsk.Clipped), true));
		}
		AssertEx.True(lease.Accept("caller", tow, 1));
		AssertEx.True(lease.Complete(true) == null);
		tow.Team.Tau = 10.7f;
		AssertEx.True(lease.Complete(false) == null);
		var confirmed = lease.Complete(true)!;
		AssertEx.True(confirmed.Team.Success);
		AssertEx.Equal(11f, confirmed.Team.Tau);
		AssertEx.Equal(3, confirmed.Number);
		AssertEx.True(lease.Complete(true) == null);
		AssertEx.True(lease.End() == null);
	}

	[RegressionTest]
	private static void AClipRetryAndLeavingRevokeThePreviousConsent()
	{
		var lease = new DedicatedPickup("caller", 7, 0);
		AssertEx.True(lease.Accept("caller", Pose(1), .1f));
		bool Ask(FultonAsk action) => lease.Request(new FultonRequest { Stream = 7, Player = "rider", Action = action }, true);
		AssertEx.False(Ask(FultonAsk.Clip));
		AssertEx.True(Ask(FultonAsk.Fit));
		AssertEx.True(Ask(FultonAsk.Fitted));
		AssertEx.True(Ask(FultonAsk.Clip));
		AssertEx.True(Ask(FultonAsk.RetryClip));
		AssertEx.False(Ask(FultonAsk.Clipped));
		var frame = Pose(2);
		frame.Team.Members[0] = "rider";
		frame.Team.State[0] = FultonSeat.Hooked;
		AssertEx.False(lease.Accept("caller", frame, 1));
		AssertEx.True(Ask(FultonAsk.Clip));
		AssertEx.True(Ask(FultonAsk.Clipped));
		AssertEx.True(lease.Accept("caller", frame, 1));
		AssertEx.True(Ask(FultonAsk.Leave));
		frame = Pose(3);
		frame.Team.Members[0] = "rider";
		frame.Team.State[0] = FultonSeat.Riding;
		AssertEx.False(lease.Accept("caller", frame, 2));
	}

	[RegressionTest]
	private static void FeatureGrantsAreScopedToTheCurrentRaid()
	{
		DedicatedServices.Reserve = (_, _) => Task.FromResult(5);
		DedicatedServices.Stream = 5;
		DedicatedServices.Cargo = true;
		AssertEx.True(DedicatedServices.IsCaller);
		DedicatedServices.Reset();
		AssertEx.False(DedicatedServices.IsCaller || DedicatedServices.CanOrder || DedicatedServices.Cargo);
		AssertEx.Equal(0, DedicatedServices.Stream);
	}

	[RegressionTest]
	private static void CargoIsBoundToOneRequesterDispatchControllerAndNativeOperation()
	{
		var ticket = new DedicatedCargoTicket("person", "request", 3, 40f);
		AssertEx.False(ticket.TryBind("other", "request", 3, 8, 10));
		AssertEx.False(ticket.TryBind("person", "other", 3, 8, 10));
		AssertEx.False(ticket.TryBind("person", "request", 2, 8, 10));
		AssertEx.False(ticket.TryBind("person", "request", 3, 8, 40));
		AssertEx.True(ticket.TryBind("person", "request", 3, 8, 10));
		AssertEx.True(ticket.TryBind("person", "request", 3, 8, 10));
		AssertEx.False(ticket.TryBind("person", "request", 3, 9, 10));
		AssertEx.False(ticket.Close("other", "request"));
		AssertEx.True(ticket.Close("person", "request"));
		AssertEx.False(ticket.Close("person", "request"));
		AssertEx.False(ticket.TryBind("person", "request", 3, 8, 10));
	}
}
