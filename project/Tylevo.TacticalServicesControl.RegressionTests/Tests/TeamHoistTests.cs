using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Fika;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class TeamHoistTests
{
	private static readonly HoistRideCue Drop = new("flight", "caller", HoistPhase.Lowering, 8f, true);
	private static readonly float Down = HoistPolicy.LowerSeconds(Drop.Value - .30f);
	private static TeamHoistQueue Start(params string[] ids) => new(Drop, 20, ids);

	private static TeamHoistMessage Wire(TeamHoistMessage message)
	{
		var writer = new NetDataWriter();
		new TeamHoistPacket { Message = message }.Serialize(writer);
		var reader = new NetDataReader(writer.CopyData());
		var packet = new TeamHoistPacket();
		packet.Deserialize(reader);
		AssertEx.Equal(0, reader.AvailableBytes);
		AssertEx.True(packet.Message.Valid);
		AssertEx.Equal(message.Cue.Phase, packet.Message.Cue.Phase);
		AssertEx.Equal(message.Cue.Value, packet.Message.Cue.Value);
		AssertEx.Equal(message.Action, packet.Message.Action);
		AssertEx.Equal(message.Turn, packet.Message.Turn);
		AssertEx.True(message.Eligible.SequenceEqual(packet.Message.Eligible));
		return packet.Message;
	}

	private static TeamHoistMessage Input(string rider, int turn, HoistPhase? phase = null,
		string request = "flight", string caller = "caller") =>
		Wire(new TeamHoistMessage(phase.HasValue ? TeamHoistAction.Ride : TeamHoistAction.Claim, caller, turn,
			new HoistRideCue(request, rider, phase ?? HoistPhase.Ready, phase == HoistPhase.Lifting ? 8f : 0f, true)));

	[RegressionTest]
	private static void CallerAndTwoTeammatesUseOneFlightInOrder()
	{
		var queue = Start("caller", "b", "c", "c");
		var first = Wire(queue.Poll(0)!.Value);
		AssertEx.Equal(TeamHoistAction.Offer, first.Action);
		AssertEx.Equal(2, first.Eligible.Length);
		AssertEx.False(first.Eligible.Contains("caller"));
		AssertEx.Equal(TeamHoistAction.Grant, Wire(queue.Accept(Input("b", 1), "b", Down + 19)!.Value).Action);
		AssertEx.False(queue.Accept(Input("c", 1), "c", Down + 19).HasValue, "same frame claim");
		Wire(queue.Accept(Input("b", 1, HoistPhase.TakingUp), "b", Down + 19)!.Value);
		AssertEx.False(queue.Poll(Down + 25).HasValue, "hold the flight during clip");
		Wire(queue.Accept(Input("b", 1, HoistPhase.Lifting), "b", Down + 29)!.Value);
		var next = Wire(queue.Accept(Input("b", 1, HoistPhase.Aboard), "b", Down + 40)!.Value);
		AssertEx.Equal(2, next.Turn);
		AssertEx.Equal("c", next.Eligible.Single());
		float last = 2 * Down + 59;
		AssertEx.False(queue.Accept(Input("c", 1), "c", last).HasValue, "stale turn");
		AssertEx.False(queue.Accept(Input("b", 2), "b", last).HasValue, "already boarded");
		Wire(queue.Accept(Input("c", 2), "c", last)!.Value);
		Wire(queue.Accept(Input("c", 2, HoistPhase.TakingUp), "c", last)!.Value);
		Wire(queue.Accept(Input("c", 2, HoistPhase.Lifting), "c", last + 10)!.Value);
		AssertEx.Equal(TeamHoistAction.Depart, Wire(queue.Accept(Input("c", 2, HoistPhase.Aboard), "c", last + 20)!.Value).Action);
		AssertEx.True(queue.Finished);
		AssertEx.False(queue.Poll(last + 30).HasValue);
	}

	[RegressionTest]
	private static void OnlyTheGrantedTeammateCanAdvanceTheFlight()
	{
		var queue = Start("b", "c");
		AssertEx.False(queue.Accept(Input("b", 1), "b", Down).HasValue);
		queue.Poll(0);
		AssertEx.False(queue.Accept(Input("b", 1), "b", 0).HasValue, "vest in air");
		AssertEx.False(queue.Accept(Input("b", 1), "c", Down).HasValue, "sender mismatch");
		AssertEx.False(queue.Accept(Input("d", 1), "d", Down).HasValue, "outside the group");
		AssertEx.False(queue.Accept(Input("b", 1, request: "old"), "b", Down).HasValue);
		AssertEx.False(queue.Accept(Input("b", 1, caller: "other"), "b", Down).HasValue);
		AssertEx.False(queue.Accept(Input("b", 1, HoistPhase.TakingUp), "b", Down).HasValue);
		queue.Accept(Input("b", 1), "b", Down);
		AssertEx.False(queue.Accept(Input("c", 1, HoistPhase.TakingUp), "c", Down).HasValue);
		AssertEx.False(queue.Accept(Input("b", 1, HoistPhase.Aboard), "b", Down).HasValue);
		AssertEx.False(queue.Accept(Input("b", 1, HoistPhase.Lifting), "b", Down).HasValue);
		AssertEx.Equal("b", queue.Rider!);
	}

	[RegressionTest]
	private static void NoWaitingForSoloDeadOrExtractedPlayers()
	{
		var solo = Start("caller");
		AssertEx.False(solo.Poll(0).HasValue);
		AssertEx.True(solo.Finished);
		var queue = Start("b", "c");
		queue.Prune(id => id == "b");
		AssertEx.Equal("b", queue.Poll(0)!.Value.Eligible.Single());
		queue.Prune(_ => false);
		AssertEx.Equal(TeamHoistAction.Depart, queue.Poll(1)!.Value.Action);
		AssertEx.False(queue.Accept(Input("b", 1), "b", Down).HasValue);
	}

	[RegressionTest]
	private static void CancelAndDisconnectReleaseTheVestWithoutInfiniteWaits()
	{
		var queue = Start("b", "c");
		queue.Poll(0);
		queue.Accept(Input("b", 1), "b", Down);
		queue.Accept(Input("b", 1, HoistPhase.TakingUp), "b", Down);
		var retry = queue.Accept(Input("b", 1, HoistPhase.Ready), "b", Down + 2)!.Value;
		AssertEx.Equal(2, retry.Turn);
		AssertEx.Equal(2, retry.Eligible.Length);
		queue.Accept(Input("b", 2), "b", 2 * Down + 2);
		queue.Remove("b");
		var afterLoss = queue.Poll(2 * Down + 3)!.Value;
		AssertEx.Equal(3, afterLoss.Turn);
		AssertEx.Equal("c", afterLoss.Eligible.Single());
		AssertEx.False(queue.Poll(Down + 19).HasValue);
		AssertEx.False(queue.Accept(Input("c", 3), "c", Down + 20).HasValue);
		AssertEx.Equal(TeamHoistAction.Depart, queue.Poll(Down + 20)!.Value.Action);
	}

	[RegressionTest]
	private static void FikaCanRemoveTheRiderBeforeTheReliableBoardingPacket()
	{
		foreach (bool arrives in new[] { true, false })
		{
			var queue = Start("b", "c");
			queue.Poll(0);
			queue.Accept(Input("b", 1), "b", Down + 15);
			queue.Accept(Input("b", 1, HoistPhase.TakingUp), "b", Down + 16);
			queue.Accept(Input("b", 1, HoistPhase.Lifting), "b", Down + 24);
			queue.Prune(id => id != "b");
			float t = Down + 35;
			AssertEx.False(queue.Poll(t).HasValue);
			AssertEx.False(queue.Accept(Input("c", 1), "c", t).HasValue);
			var offer = arrives ? queue.Accept(Input("b", 1, HoistPhase.Aboard), "b", t + .2f) : queue.Poll(t + 1);
			AssertEx.Equal("c", offer!.Value.Eligible.Single());
			AssertEx.Equal(2, offer.Value.Turn);
			AssertEx.False(queue.Accept(Input("b", 1, HoistPhase.Aboard), "b", t + 2).HasValue);
			AssertEx.Equal(TeamHoistAction.Grant, queue.Accept(Input("c", 2), "c", t + Down + 19)!.Value.Action);
		}
	}

	[RegressionTest]
	private static void SilentGrantAndMissingBoardingCueTimeOut()
	{
		var queue = Start("b", "c");
		queue.Poll(0);
		queue.Accept(Input("b", 1), "b", Down);
		AssertEx.Equal("c", queue.Poll(Down + 7)!.Value.Eligible.Single());
		float t = 2 * Down + 8;
		queue.Accept(Input("c", 2), "c", t);
		queue.Accept(Input("c", 2, HoistPhase.TakingUp), "c", t);
		queue.Accept(Input("c", 2, HoistPhase.Lifting), "c", t + 5);
		AssertEx.Equal(TeamHoistAction.Depart, queue.Poll(t + HoistPolicy.MaxDepartureHoldSeconds)!.Value.Action);
		AssertEx.False(default(TeamHoistMessage).Valid);
		AssertEx.False(new TeamHoistMessage(TeamHoistAction.Offer, "caller", 1, Drop, new string[65]).Valid);
	}
}
