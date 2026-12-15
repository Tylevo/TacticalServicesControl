using SamSWAT.FireSupport.ArysReloaded.Integration;
using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class ArmPoseSyncTests
{
	private static ArmPose Make(string who, ArmActivity action, int number = 1) => new()
	{
		Owner = who, Activity = action, Number = number, Worn = true, Transition = true,
		Joints = action == ArmActivity.Idle ? [] : Enumerable.Range(0, action is ArmActivity.Fulton or ArmActivity.Hoist ? FultonSkeleton.Count : ArmPose.Count)
			.Select(i => Quaternion.CreateFromYawPitchRoll(.7f * i, -.27f * i, .11f * i)).ToArray(),
		Places = action is ArmActivity.Fulton or ArmActivity.Hoist
			? Enumerable.Range(0, FultonSkeleton.Count).Select(i => new Vector3(.00543f * i, -.02f, .03f)).ToArray()
			: []
	};

	[RegressionTest]
	private static void UplinkAndBothHarnessesPreserveAllArmAndFingerRotations()
	{
		AssertEx.Equal(42, ArmPose.Count);
		foreach (var activity in Enum.GetValues<ArmActivity>())
		{
			var frame = Make("client", activity);
			var bytes = frame.Encode();
			AssertEx.True(bytes.Length < ArmPose.MaxBytes);
			var copy = AssertEx.NotNull(ArmPose.Decode(bytes));
			AssertEx.Equal(activity, copy.Activity);
			AssertEx.Equal(frame.Screen, copy.Screen);
			AssertEx.Equal(frame.Joints.Length, copy.Joints.Length);
			AssertEx.Equal(frame.Places.Length, copy.Places.Length);
			for (int i = 0; i < frame.Places.Length; i++)
				AssertEx.True(Vector3.Distance(frame.Places[i], copy.Places[i]) < .001f);
			for (int i = 0; i < frame.Joints.Length; i++)
			{
				var error = frame.Joints[i] - copy.Joints[i];
				AssertEx.True(error.Length() < .00004f, "joint " + i);
			}
			AssertEx.Null(ArmPose.Decode(bytes[..^1]));
			AssertEx.Null(ArmPose.Decode([.. bytes, 0]));
		}
	}

	[RegressionTest]
	private static void ObservedHoistUsesTheRidersClockAndFacingOnlyDuringDelivery()
	{
		var p = Make(new string('x', 64), ArmActivity.Hoist);
		var old = p.Encode();
		AssertEx.Equal(-1f, AssertEx.NotNull(ArmPose.Decode(old)).HoistSeconds);
		p.HoistSeconds = 8.25f;
		p.HoistYaw = 278.3f;
		var bytes = p.Encode();
		AssertEx.True(bytes.Length <= ArmPose.MaxBytes);
		var decoded = AssertEx.NotNull(ArmPose.Decode(bytes));
		AssertEx.Equal(p.HoistSeconds, decoded.HoistSeconds);
		AssertEx.Equal(p.HoistYaw, decoded.HoistYaw);
		AssertEx.Null(ArmPose.Decode(bytes[..^1]));
		AssertEx.Null(ArmPose.Decode([.. bytes, 0]));
		p.HoistYaw = float.NaN;
		AssertEx.Null(ArmPose.Decode(p.Encode()));
		p.HoistYaw = 0;
		p.HoistSeconds = HoistDeliveryClip.Seconds + .01f;
		AssertEx.False(p.Valid);
		p.HoistSeconds = 2f;
		p.Activity = ArmActivity.Fulton;
		AssertEx.False(p.Valid);
	}

	[RegressionTest]
	private static void RejectUnwornScreensAndInvalidJoints()
	{
		var pose = Make("guest", ArmActivity.Buy);
		pose.Worn = false;
		AssertEx.Null(ArmPose.Decode(pose.Encode()));
		pose = Make("guest", ArmActivity.Hoist);
		pose.Places[0] = new Vector3(0, 6, 0);
		AssertEx.False(pose.Valid);
		pose.Places[0] = Vector3.Zero;
		pose.Joints[15] = default;
		AssertEx.Null(ArmPose.Decode(pose.Encode()));
		pose.Joints[15].W = float.NaN;
		AssertEx.False(pose.Valid);
		pose = Make("guest", (ArmActivity)250);
		AssertEx.Null(ArmPose.Decode(pose.Encode()));
	}

	[RegressionTest]
	private static void PoseQueueSeparatesPlayersRejectsReordersAndClearsOnRaidEnd()
	{
		var received = new List<ArmPose>();
		ArmPoseSync.Reset(_ => {});
		try
		{
			ArmPoseSync.Receive(Make("guest", ArmActivity.Buy, 3));
			ArmPoseSync.Receive(Make("guest", ArmActivity.Idle, 5));
			ArmPoseSync.Receive(Make("guest", ArmActivity.Deploy, 4));
			ArmPoseSync.Receive(Make("host", ArmActivity.Fulton, 1));
			ArmPoseSync.Drain(received);
			AssertEx.Equal(2, received.Count);
			AssertEx.Equal(ArmActivity.Idle, received.Single(p => p.Owner == "guest").Activity);
			AssertEx.Equal(ArmActivity.Fulton, received.Single(p => p.Owner == "host").Activity);
			ArmPoseSync.Receive(Make("guest", ArmActivity.Radar, 6));
			ArmPoseSync.Reset();
			ArmPoseSync.Receive(Make("guest", ArmActivity.Hoist, 7));
			ArmPoseSync.Drain(received);
			AssertEx.Equal(0, received.Count);
		}
		finally { ArmPoseSync.Reset(); }
	}
}
