using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class SlingMotionTests
{
	private static readonly Vector3 Held = new(.031f, .045f, .32f);
	private static readonly Quaternion Facing = Quaternion.CreateFromYawPitchRoll(.6f, -1.2f, .23f);

	[RegressionTest]
	private static void HandoffUsesTheInitialMeshAndLandsExactlyOnTheStaticFit()
	{
		foreach (bool pack in new[] { false, true })
		foreach (bool second in new[] { false, true })
		foreach (float length in new[] { .42f, .88f, 1.55f })
		{
			AssertEx.True(ExtractionStowFit.TryFit(new Vector3(.4f, -.15f, .5f),
				new Vector3(.08f, .225f, length), second, pack, out var fit));
			var start = new SlingMotion(fit, Held, Facing, 0f);
			AssertEx.Equal(Held, start.Centre);
			AssertEx.True(Math.Abs(Quaternion.Dot(Facing, start.Rotation)) > .99999f);
			var end = new SlingMotion(fit, Held, Facing, 1f);
			AssertEx.True(Vector3.Distance(end.Centre, fit.Centre) < .00001f);
			AssertEx.True(Math.Abs(Quaternion.Dot(end.Rotation, fit.Rotation)) > .99999f);
			for (int i = 0; i <= 28; i++)
				AssertEx.True(Vector3.Distance(fit.Webbing(i * .25f, end), fit.Webbing(i * .25f)) < .00001f);
		}
	}

	[RegressionTest]
	private static void WebbingTracksBothMovingEndsAndTheHandsReleaseSeparately()
	{
		foreach (bool second in new[] { false, true })
		{
			AssertEx.True(ExtractionStowFit.TryFit(Vector3.Zero, new Vector3(.095f, 1.43f, .21f), second, true, out var fit));
			var prior = new SlingMotion(fit, Held, Facing, 0f);
			for (int i = 1; i <= 120; i++)
			{
				var pose = new SlingMotion(fit, Held, Facing, i / 120f);
				AssertEx.True(pose.Contact(true) >= pose.Contact(false));
				AssertEx.True(pose.Contact(true) <= prior.Contact(true) && pose.Contact(false) <= prior.Contact(false));
				AssertEx.True(Vector3.Distance(pose.Centre, prior.Centre) < .018f);
				if (Math.Abs(pose.Centre.Z) < .085f) AssertEx.True(Math.Abs(pose.Centre.X) > .21f);
				foreach (var j in new[] { 0, 7 })
				{
					var moving = Vector3.Transform(fit.Webbing(j, pose) - pose.Centre, Quaternion.Conjugate(pose.Rotation));
					var resting = Vector3.Transform(fit.StrapPoint(j) - fit.Centre, Quaternion.Conjugate(fit.Rotation));
					AssertEx.True(Vector3.Distance(moving, resting) < .0001f);
				}
				if (i == 60) AssertEx.True(pose.Contact(true) == 1 && pose.Contact(false) == 0);
				prior = pose;
			}
			AssertEx.Equal(0f, prior.Contact(true));
		}
	}

	[RegressionTest]
	private static void ADelayedSampleUsesRemainingTimeAndExpires()
	{
		var normal = new SlingCue(5, 1, false, .1f);
		var quick = new SlingCue(6, 2, true, .1f);
		AssertEx.True(normal.Duration < .6f && quick.Duration < 23f / 60f);
		AssertEx.Near(.3f / normal.Duration, normal.Advance(.2f).Phase, .0001f);
		AssertEx.True(quick.Advance(.28f).Phase == 1 && normal.Advance(.28f).Phase < 1);
		AssertEx.False(normal.Advance(3).Active);
		AssertEx.False(default(SlingCue).Advance(.1f).Active);
	}

	[RegressionTest]
	private static void StowCueSurvivesIdleLeadInAndBothFullPoseFormats()
	{
		foreach (var action in new[] { ArmActivity.Idle, ArmActivity.Fulton, ArmActivity.Hoist })
		{
			var p = new ArmPose { Activity = action, Owner = new string('a', 64), Number = 24, Transition = true };
			p.Joints = Enumerable.Repeat(Quaternion.Identity, p.Length).ToArray();
			p.Places = new Vector3[p.Length];
			if (action == ArmActivity.Fulton) p.Dress = 7;
			if (action == ArmActivity.Hoist) { p.HoistSeconds = .22f; p.HoistYaw = 170f; }
			var original = p.Encode();
			p.Sling = new SlingCue(31, 2, action == ArmActivity.Hoist, .192f);
			var data = p.Encode();
			AssertEx.True(data.Length <= ArmPose.MaxBytes);
			var copy = AssertEx.NotNull(ArmPose.Decode(data));
			AssertEx.Equal(p.Sling, copy.Sling);
			AssertEx.Equal(p.HoistSeconds, copy.HoistSeconds);
			AssertEx.Equal(p.Dress, copy.Dress);
			AssertEx.Null(ArmPose.Decode(data[..^1]));
			p.Sling = default;
			AssertEx.True(original.SequenceEqual(p.Encode()));
			AssertEx.False(AssertEx.NotNull(ArmPose.Decode(original)).Sling.Active);
		}
	}

	[RegressionTest]
	private static void StowRejectsInvalidSlotsClocksAndSequences()
	{
		foreach (var cue in new[] { new SlingCue(-1, 1, false, 0), new SlingCue(1, 3, false, 0),
			new SlingCue(2, 0, true, .1f), new SlingCue(5, 1, true, float.NaN), new SlingCue(6, 1, false, 4f) })
		{
			var p = new ArmPose { Owner = "guest", Number = 5, Sling = cue };
			AssertEx.False(p.Valid);
			if (cue.Active) AssertEx.Null(ArmPose.Decode(p.Encode()));
		}
	}
}
