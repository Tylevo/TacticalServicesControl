using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Numerics;

internal static class FultonSceneTests
{
	private static FultonSceneFrame Pose(int number, float time = 0f, int stream = 1) => new()
	{
		Stream = stream, Number = number, Time = time, Owner = "host", Flags = FultonView.Plane,
		Clock = time - 42f, Plane = new Vector3(80f * time, 125f, 500f)
	};

	[RegressionTest]
	private static void FultonRoundTripIncludesApproachKitSuitAndLine()
	{
		var p = Pose(12, 17.5f);
		p.Flags |= FultonView.Drop | FultonView.Kit | FultonView.Landed | FultonView.NativeChute |
			FultonView.LandingLights | FultonView.Balloon | FultonView.Clip | FultonView.Dressing |
			FultonView.Lead | FultonView.Line | FultonView.Fairlead | FultonView.Lamps | FultonView.Fired;
		p.Passes = 2; p.Flares = 4; p.Kind = 1; p.Side = -1; p.ClipSide = 3;
		p.PassAge = 1.4f; p.FlareAge = .45f; p.Step = -.1f; p.CaseTime = 2.4f; p.LaunchAge = .62f;
		p.Scale = .9f; p.Pull = .12f; p.Open = 1f; p.Collapse = .7f;
		p.Opening = 4; p.Landed = .53f; p.Slack = 11; p.DressFrame = 385.5f;
		p.Kit = new(1,2,3); p.Balloon = new(3,4,5); p.Velocity = new(4,5,6); p.Away = new(7,8,9);
		p.Lower = new(10,11,12); p.Upper = new(13,14,15); p.Via = new(16,17,18); p.Sway = new(19,20,21);
		p.Ring = new(22,23,24); p.DressOrigin = new(25,26,27); p.Wind = new(28,29,30);
		p.Heading = Quaternion.CreateFromYawPitchRoll(.1f,.2f,.3f);
		p.KitTurn = Quaternion.CreateFromYawPitchRoll(.4f,.5f,.6f);
		p.DressFacing = Quaternion.CreateFromYawPitchRoll(.7f,.8f,.9f);
		p.BalloonTurn = Quaternion.CreateFromYawPitchRoll(1f,1.1f,1.2f);
		var bytes = p.Encode();
		AssertEx.True(bytes.Length < FultonSceneFrame.MaxBytes);
		var q = AssertEx.NotNull(FultonSceneFrame.Decode(bytes));
		foreach (var field in typeof(FultonSceneFrame).GetFields())
			if (!field.IsStatic) AssertEx.Equal(field.GetValue(p), field.GetValue(q), field.Name);
		AssertEx.False(q.Changed(p));
		q.Flags |= FultonView.Caught;
		AssertEx.True(q.Changed(p));
		q.Flags = p.Flags;
		q.Passes++;
		AssertEx.True(q.Changed(p));
	}

	[RegressionTest]
	private static void FultonMismatchedProtocolWarnsOncePerGuestRaidAndDoesNotCreateAScene()
	{
		var old = Pose(1).Encode();
		old[0] = 2; // The v29 build did not have the v30 passenger data.
		FultonSceneSync.Reset(client: true);
		try
		{
			AssertEx.Null(FultonSceneFrame.Decode(old));
			FultonSceneSync.ReportVersionMismatch(FultonSceneFrame.Version);
			AssertEx.Equal(0, FultonSceneSync.TakeVersionMismatch());
			FultonSceneSync.ReportVersionMismatch(old[0]);
			AssertEx.Equal(2, FultonSceneSync.TakeVersionMismatch());
			FultonSceneSync.ReportVersionMismatch(old[0]);
			AssertEx.Equal(0, FultonSceneSync.TakeVersionMismatch());
			AssertEx.Null(FultonSceneSync.Sample(.05f));
			FultonSceneSync.Receive(FultonSceneFrame.Decode(Pose(2).Encode()));
			AssertEx.Equal(2, AssertEx.NotNull(FultonSceneSync.Sample(.05f)).Number);
			FultonSceneSync.Reset(client: true);
			FultonSceneSync.ReportVersionMismatch(old[0]);
			AssertEx.Equal(2, FultonSceneSync.TakeVersionMismatch());
		}
		finally { FultonSceneSync.Reset(); }
	}

	[RegressionTest]
	private static void FultonRejectsInvalidOrIncompleteSnapshots()
	{
		var p = Pose(1);
		var bytes = p.Encode();
		for (int length = 0; length < bytes.Length; length++)
			AssertEx.Null(FultonSceneFrame.Decode(bytes[..length]));
		AssertEx.Null(FultonSceneFrame.Decode([.. bytes, 0]));
		AssertEx.Null(FultonSceneFrame.Decode(new byte[FultonSceneFrame.MaxBytes + 1]));
		bytes[0]++;
		AssertEx.Null(FultonSceneFrame.Decode(bytes));
		p.Plane.X = float.NaN;
		AssertEx.Null(FultonSceneFrame.Decode(p.Encode()));
		p = Pose(1);
		p.KitTurn = default;
		AssertEx.False(p.Valid);
		p = Pose(1);
		p.ClipSide = 5;
		AssertEx.False(p.Valid);
	}

	[RegressionTest]
	private static void FultonRecoversFromGapsButNeverReplaysAnEndedScene()
	{
		FultonSceneSync.Reset(client: true);
		try
		{
			FultonSceneSync.Receive(Pose(1));
			var frame = Pose(4, .15f);
			frame.Flags |= FultonView.Kit;
			frame.Kit = new(140, 27, 65);
			FultonSceneSync.Receive(frame);
			FultonSceneSync.Receive(Pose(3, .16f));
			var other = Pose(5, .17f);
			other.Owner = "someone else";
			FultonSceneSync.Receive(other);
			FultonSceneSync.Receive(Pose(6, .1f));
			var mid = AssertEx.NotNull(FultonSceneSync.Sample(.15f));
			AssertEx.True(mid.Plane.X > 0 && mid.Plane.X < 12);
			AssertEx.False(mid.Has(FultonView.Kit), "never fly a newly visible kit in from the map origin");
			var last = AssertEx.NotNull(FultonSceneSync.Sample(.2f));
			AssertEx.Equal(4, last.Number);
			AssertEx.Equal(frame.Kit, last.Kit);
			var end = Pose(7, .2f);
			end.Flags = FultonView.End;
			FultonSceneSync.Receive(end);
			FultonSceneSync.Receive(Pose(8, .3f));
			AssertEx.Null(FultonSceneSync.Sample(.1f));
			FultonSceneSync.Receive(Pose(90, 12, 2));
			FultonSceneSync.Receive(end);
			AssertEx.Equal(2, AssertEx.NotNull(FultonSceneSync.Sample(.1f)).Stream);
		}
		finally { FultonSceneSync.Reset(); }
	}

	[RegressionTest]
	private static void FultonClearsOnSilenceAndOnChangingNetworkRole()
	{
		FultonSceneSync.Reset(client: true);
		try
		{
			FultonSceneSync.Receive(Pose(8, 15));
			AssertEx.NotNull(FultonSceneSync.Sample(.01f));
			for (int i = 0; i < 17; i++) FultonSceneSync.Sample(.25f);
			AssertEx.Null(FultonSceneSync.Sample(.01f));
			FultonSceneSync.Receive(Pose(9, 20));
			AssertEx.NotNull(FultonSceneSync.Sample(.01f));
			FultonSceneSync.Reset(send: (_, _) => { });
			AssertEx.NotNull(FultonSceneSync.Publish);
			FultonSceneSync.Receive(Pose(1));
			AssertEx.Null(FultonSceneSync.Sample(.1f));
			FultonSceneSync.Reset(client: true);
			AssertEx.Null(FultonSceneSync.Publish);
			FultonSceneSync.Receive(Pose(1));
			AssertEx.NotNull(FultonSceneSync.Sample(.1f));
		}
		finally { FultonSceneSync.Reset(); }
	}

	[RegressionTest]
	private static void HoistWatchHoldsForFullDeliveryAndRestartsOnRetry()
	{
		var watch = new HoistWatch("ride");
		void Cue(HoistPhase phase, float value = 0) =>
			watch.Apply(new HoistRideCue("ride", "friend", phase, value, true));
		Cue(HoistPhase.Lowering, 14);
		Cue(HoistPhase.Ready);
		Cue(HoistPhase.TakingUp);
		watch.Advance(.85f);
		Cue(HoistPhase.Ready);
		Cue(HoistPhase.TakingUp);
		AssertEx.Equal(0f, watch.Elapsed);
		watch.Advance(HoistDeliveryClip.Seconds);
		AssertEx.True(watch.Holds);
		AssertEx.Equal(14f, watch.Depth);
		Cue(HoistPhase.Lifting, 5);
		watch.Advance(5f + HoistBoarding.Duration);
		Cue(HoistPhase.Aboard);
		AssertEx.True(watch.Complete);
		AssertEx.False(watch.Holds);
	}
}
