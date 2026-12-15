using SamSWAT.FireSupport.ArysReloaded.Integration;
using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using static SamSWAT.FireSupport.ArysReloaded.Unity.FultonInteractionPolicy;

internal static class FultonApproachTests
{
	[RegressionTest]
	private static void TheActionIsOnlyOfferedAtTheStance()
	{
		AssertEx.True(AtStance(.25f * .25f, -.16f));
		AssertEx.False(AtStance(.251f * .251f, 0f));
		AssertEx.False(AtStance(0f, .161f));
		AssertEx.False(AtStance(float.NaN, 0f));
		AssertEx.False(AtStance(0f, float.NaN));
		AssertEx.True(FacingTarget(1f));
		AssertEx.False(FacingTarget(-1f));
		foreach (float meters in new[] { 1.96f, 2.36f })
		{
			AssertEx.True(InReach(meters * meters, 0f));
			AssertEx.False(AtStance(meters * meters, 0f), "v34's long approaches must be manual");
		}
	}

	[RegressionTest]
	private static void AGuestCanUseAFreeSideWithoutMovingAnotherPlayer()
	{
		AssertEx.True(float.IsPositiveInfinity(ClipApproachCost(1, 0, true, .01f, 0f)));
		AssertEx.True(float.IsPositiveInfinity(ClipApproachCost(0, 0, true, .26f, 0f)));
		AssertEx.True(float.IsPositiveInfinity(ClipApproachCost(0, -1, false, .1f, 0f)));
		AssertEx.True(float.IsFinite(ClipApproachCost(0, 0, true, .24f, 0f)));
		AssertEx.True(ClipApproachCost(2, 0, false, .05f, 0f) < ClipApproachCost(0, 0, true, .2f, 0f));
	}

	[RegressionTest]
	private static void AConfirmedGuestGetsACatchWindowButCannotBoardMidFlight()
	{
		AssertEx.True(InBoardingRange(2.62f * 2.62f, 1.65f));
		AssertEx.False(InBoardingRange(2.66f * 2.66f, 0f));
		AssertEx.False(InBoardingRange(0f, 1.71f));
		AssertEx.True(HoldSeatForReturn(true, true, false, true, false));
		AssertEx.False(HoldSeatForReturn(false, true, false, true, false));
		AssertEx.False(HoldSeatForReturn(true, true, true, true, false));
		AssertEx.True(CanStartBoarding(false, false, -1.4f, .85f));
		AssertEx.True(CanStartBoarding(true, false, .12f, .85f));
		AssertEx.False(CanStartBoarding(true, false, .31f, .85f));
		AssertEx.False(CanStartBoarding(true, false, .21f, .2f));
		AssertEx.False(CanStartBoarding(true, true, .01f, .85f));
		AssertEx.False(CanStartBoarding(true, false, float.NaN, .85f));
	}

	[RegressionTest]
	private static void VerifyBothSidesOfTheRecordedCaseReach()
	{
		using var data = File.OpenRead(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project/Tylevo.TacticalServicesControl.Fulton/CopyToOutput/assets/content/fulton", FultonDressing.FileName));
		var clip = new HoistDeliveryClip(data, fromCase: true);
		var body = new FultonBodyOutput { Look = Vector3.UnitZ };
		for (int i = 0; i < FultonSkeleton.Count; i++)
		{
			body.Places[i] = FultonSkeleton.LocalPosition((FultonBone)i);
			body.Local[i] = Quaternion.Identity;
		}
		float miss = 0f, worstKnee = 0f;
		foreach (bool left in new[] { false, true })
		for (int angle = 0; angle < 8; angle++)
		{
			float yaw = angle * MathF.PI * .25f;
			var shift = new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw)) * StanceRadius;
			var previous = new Vector3[2];
			for (int frame = 0; frame < clip.Keys.Length; frame++)
			{
				FultonDressing.Pose(clip.At(frame), body, Vector3.Zero, Quaternion.Identity, left, 1f);
				Vector3 l = body.WorldPosition[(int)FultonBone.LPalm], r = body.WorldPosition[(int)FultonBone.RPalm];
				Vector3 a = body.WorldPosition[(int)FultonBone.LFoot], b = body.WorldPosition[(int)FultonBone.RFoot];
				FultonBodySolver.OffsetStance(body, shift);
				AssertEx.Equal(l, body.WorldPosition[(int)FultonBone.LPalm]);
				AssertEx.Equal(r, body.WorldPosition[(int)FultonBone.RPalm]);
				for (int j = 0; j < 2; j++)
				{
					var foot = body.WorldPosition[(int)(j == 0 ? FultonBone.LFoot : FultonBone.RFoot)];
					var knee = body.WorldPosition[(int)(j == 0 ? FultonBone.LCalf : FultonBone.RCalf)];
					miss = Math.Max(miss, Vector3.Distance(foot, (j == 0 ? a : b) + shift));
					if (frame != 0) worstKnee = Math.Max(worstKnee, Vector3.Distance(previous[j], knee));
					previous[j] = knee;
				}
			}
		}
		Console.WriteLine($"     case stance at {StanceRadius:F2}m: worst reach error {miss:F4}m, knee change {worstKnee:F4}m/frame");
		AssertEx.True(miss < .015f && worstKnee < .04f, "check leg reach and smoothness at the edges of the prompt");
	}

	[RegressionTest]
	private static void BootsStayPutUntilEachRiderLifts()
	{
		var team = new FultonTeam { Lift = .84f, Towing = true };
		team.State[0] = team.State[2] = FultonSeat.Riding;
		foreach (var slot in new[] { -1, 0, 2 })
		{
			var lift = team.Lift + FultonAirborne.Interval * FultonAirborne.Order(team, slot);
			float previous = 0f;
			for (int i = -90; i < 90; i++)
			{
				team.Tau = lift + i / 60f;
				float now = FultonAirborne.LiftBlend(team, slot);
				if (i <= 0) AssertEx.Near(0f, now, 1e-6f, "a later rider must not slide at the caller's catch");
				AssertEx.True(now >= previous && now - previous < .05f, "no single-frame snap");
				previous = now;
			}
			AssertEx.Equal(1f, previous);
		}
	}
}
