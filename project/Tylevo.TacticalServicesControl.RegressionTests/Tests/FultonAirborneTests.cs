using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class FultonAirborneTests
{
	private static FultonTeam Flight(FultonFlightPlan plan)
	{
		var team = new FultonTeam { Towing = true, Taut = plan.TautTime, Lift = plan.LiftOffTime,
			Duration = plan.Tuning.TowSeconds + FultonWinch.Seconds };
		for (int i = 0; i < FultonTeam.Spares; i++)
		{
			team.Members[i] = new string((char)('a' + i), 64);
			team.State[i] = FultonSeat.Riding;
		}
		return team;
	}

	[RegressionTest]
	private static void AirborneFourRidersLeaveInOrderAndStaySeparatedToBlack()
	{
		foreach (float lean in new[] { 0f, 16f })
		{
			var plan = FultonFlightPlanner.Plan(FultonTimingPolicy.Defaults, FultonFlightPlanner.DefaultHarnessHeight, lean);
			var team = Flight(plan);
			var air = FultonAirframe.Neptune;
			var previous = new Vector3[3];
			for (int n = 0; n <= 120 * team.Duration; n++)
			{
				team.Tau = n / 120f;
				team.Root = FultonRidePath.HarnessAt(plan, air, team.Tau) - plan.HarnessHeight * Vector3.UnitY;
				FultonAirborne.Place(team, plan, air);
				AssertEx.True(team.Valid);
				for (int i = 0; i < 3; i++)
				{
					float since = team.Tau - team.Lift - (i+1) * .55f;
					Vector3 root = team.Root + FultonAirborne.Offset(team, i);
					if (since <= -.03f) AssertEx.True(Math.Abs(root.Y) < .03f, $"premature lift in bay {i} at {team.Tau}");
					if (since > .5f) AssertEx.True(root.Y > .65f, $"still grounded in bay {i}");
					if (n > 0) AssertEx.True(Vector3.Distance(root, previous[i]) < 1.08f, $"position jumped in bay {i} at {team.Tau}");
					previous[i] = root;
					for (int j = -1; j < i; j++)
					{
						float gap = Vector3.Distance(team.Passengers[i].Offset, FultonAirborne.Offset(team, j));
						AssertEx.True(gap > 1.15f, $"riders overlap at {team.Tau}");
						if (j == i-1 && team.Tau >= 5.5f)
							AssertEx.True(gap > 5.8f && gap < 7.6f, $"riders separated by {gap} at {team.Tau}");
					}
				}
			}
		}
	}

	[RegressionTest]
	private static void AirborneVacantSeatsAndDifferentLocalTiming()
	{
		var plan = FultonFlightPlanner.Plan(FultonTimingPolicy.Defaults);
		var team = Flight(plan);
		team.State[0] = FultonSeat.Empty;
		team.Members[0] = "";
		var guest = new FultonDanglePlan(Array.Empty<FultonDanglePose>(), 1f/60f, .81f, .95f, 7.4f);
		team.Tau = team.Lift + .55f;
		AssertEx.Near(.95f, FultonAirborne.PoseTime(team, 1, guest), .0001f);
		AssertEx.True(FultonAirborne.PoseTime(team, 2, guest) < .81f);
		team.Tau = team.Lift + 1.1f;
		AssertEx.Near(.95f, FultonAirborne.PoseTime(team, 2, guest), .0001f);
		team.Tau = 7f;
		team.Heading = 90f;
		FultonAirborne.Place(team, plan, FultonAirframe.Neptune);
		AssertEx.True(team.Passengers[1].Offset.X < -5f);
		AssertEx.True(team.Passengers[2].Offset.X < -11f);
	}

	[RegressionTest]
	private static void AirborneInterpolatesEachSeatOnTheSameFrameAsThePlane()
	{
		var plan = FultonFlightPlanner.Plan(FultonTimingPolicy.Defaults);
		var team = Flight(plan);
		FultonSceneFrame Frame(float sec, int n)
		{
			team.Tau = sec;
			team.Root = FultonRidePath.HarnessAt(plan, FultonAirframe.Neptune, sec);
			FultonAirborne.Place(team, plan, FultonAirframe.Neptune);
			var f = new FultonSceneFrame { Owner = new string('f', 64), Stream = 42, Number = n, Time = sec, Team = team.Copy(),
				Flags = FultonView.Plane | FultonView.Line | FultonView.Kit | FultonView.Caught,
				Lower = team.Root + Vector3.UnitY, Plane = plan.AircraftPointAt(sec) };
			f.Team.Launcher = new string('g', 64);
			var bytes = f.Encode();
			AssertEx.True(bytes.Length <= FultonSceneFrame.MaxBytes);
			return AssertEx.NotNull(FultonSceneFrame.Decode(bytes));
		}
		var a = Frame(3.45f, 1);
		var b = Frame(3.60f, 4);
		var mid = a.Blend(b, .4f);
		for (int i = 0; i < 3; i++)
		{
			var expected = Vector3.Lerp(a.Team.Root + a.Team.Passengers[i].Offset, b.Team.Root + b.Team.Passengers[i].Offset, .4f);
			AssertEx.True(Vector3.Distance(expected, mid.Team.Root + mid.Team.Passengers[i].Offset) < .0001f);
			AssertEx.Near(a.Team.Passengers[i].Speed * .6f + b.Team.Passengers[i].Speed * .4f, mid.Team.Passengers[i].Speed, .0001f);
		}
		mid.Team.Passengers[1] = new FultonPassenger(new Vector3(float.NaN), 30f, 1);
		AssertEx.False(mid.Valid);
		AssertEx.True(a.Valid && b.Valid);
	}

	[RegressionTest]
	private static void AirborneHostAndGuestStayOnOneRopeWithDroppedAndLateSamples()
	{
		var plan = FultonFlightPlanner.Plan(FultonTimingPolicy.Defaults);
		var team = Flight(plan);
		var air = FultonAirframe.Neptune;
		FultonSceneSync.Reset(client: true);
		try
		{
			var last = 0f;
			for (int n = 0; n <= 660; n++)
			{
				if (n % 3 == 0 && n % 51 != 15)
				{
					team.Tau = n / 60f;
					team.Root = FultonRidePath.HarnessAt(plan, air, team.Tau);
					FultonAirborne.Place(team, plan, air);
					var f = new FultonSceneFrame { Owner = "host", Stream = 1, Number = n+1, Time = team.Tau,
						Clock = 100f + team.Tau, Team = team.Copy(), Flags = FultonView.Plane | FultonView.Line,
						Lower = team.Root + Vector3.UnitY, Plane = plan.AircraftPointAt(team.Tau) };
					FultonSceneSync.Receive(AssertEx.NotNull(FultonSceneFrame.Decode(f.Encode())));
					if (n > 6 && n % 15 == 0) { f.Number -= 3; f.Time -= .05f; FultonSceneSync.Receive(f); }
				}
				var frame = AssertEx.NotNull(FultonSceneSync.Sample(1f/60f));
				var received = frame.Team;
				AssertEx.True(received.Tau >= last && received.Tau <= n / 60f + .001f);
				AssertEx.True(Vector3.Distance(frame.Lower, received.Root + Vector3.UnitY) <= .0002f);
				AssertEx.Near(frame.Time, received.Tau, .0001f);
				var expected = received.Copy();
				FultonAirborne.Place(expected, plan, air);
				for (int i = 0; i < 3; i++)
					AssertEx.True(Vector3.Distance(expected.Passengers[i].Offset, received.Passengers[i].Offset) < .20f,
						$"interpolated rider {i} at {received.Tau}");
				last = received.Tau;
			}
		}
		finally { FultonSceneSync.Reset(); }
	}

	[RegressionTest]
	private static void AirbornePressurePeaksThenSettlesAndKneesRemainFlexed()
	{
		FultonAirborne.Pressure(-1, 0, 0, out float dark, out float wind);
		AssertEx.Equal(0f, dark + wind);
		FultonAirborne.Pressure(.11f, 5, 1, out float peak, out float gust);
		FultonAirborne.Pressure(4, 52, .15f, out dark, out wind);
		AssertEx.True(peak > dark && dark > .6f && gust > .5f && wind > .75f);
		AssertEx.Equal(1f, FultonWinch.Fade(FultonWinch.Seconds - .23f));
		var plan = FultonFlightPlanner.Plan(FultonTimingPolicy.Defaults, FultonFlightPlanner.DefaultHarnessHeight, 16f);
		var pose = FultonDangle.Plan(plan, FultonAirframe.Neptune, Vector3.Zero, -Vector3.UnitZ);
		foreach (float t in new[] { 3f, 5f, 7f, 8f, 9f, 10f })
		{
			var sample = pose.Sample(t);
			float Knee(FultonDangleJoint hip)
			{
				var thigh = Vector3.Normalize(sample[hip+1] - sample[hip]);
				var shin = Vector3.Normalize(sample[hip+2] - sample[hip+1]);
				return MathF.Acos(Vector3.Dot(thigh, shin)) * 180f / MathF.PI;
			}
			AssertEx.True(Knee(FultonDangleJoint.HipLeft) > 26f && Knee(FultonDangleJoint.HipRight) > 16f);
		}
	}
}
