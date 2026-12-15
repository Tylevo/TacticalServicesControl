using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class PhoneDeploymentHandoffTests
{
	[RegressionTest]
	private static void RestoredCameraDoesNotDispatchWhileHandsAreSwitching()
	{
		var handoff = new PhoneDeploymentHandoff(3, 10f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 10.5f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 12f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Ready, handoff.Advance(3, 12.2f, false, false, handsReady: true));
	}

	[RegressionTest]
	private static void StalledHandsSwitchCancelsTheIntentAndCannotDispatchLate()
	{
		var handoff = new PhoneDeploymentHandoff(3, 10f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 10.5f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 18.49f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.HandsTimedOut, handoff.Advance(3, 18.5f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Cancelled, handoff.Advance(3, 19f, false, false, handsReady: true));
	}

	[RegressionTest]
	private static void PausedTimeDoesNotExpireTheHandsRestore()
	{
		var handoff = new PhoneDeploymentHandoff(3, 10f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 10.5f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 90f, false, true, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 91f, false, false, handsReady: false));
		AssertEx.Equal(PhoneDeploymentHandoffState.Ready, handoff.Advance(3, 92f, false, false, handsReady: true));
	}

	[RegressionTest]
	private static void LongNativeZoomRestoreFinishesBeforeDesignationIsDispatched()
	{
		var handoff = new PhoneDeploymentHandoff(3, 10f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 10.34f, false, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 10.4f, true, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(3, 10.8f, true, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Ready, handoff.Advance(3, 10.82f, false, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Cancelled, handoff.Advance(3, 11f, false, false, handsReady: true),
			"A finished handoff cannot dispatch another request.");
	}

	[RegressionTest]
	private static void PauseCannotBeMistakenForCompletedScaledTimeCameraRestore()
	{
		var handoff = new PhoneDeploymentHandoff(4, 1f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(4, 30f, true, true, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(4, 60f, true, false, handsReady: true),
			"Unpausing does not finish the native camera tween that was paused mid-transition.");
		AssertEx.Equal(PhoneDeploymentHandoffState.Ready, handoff.Advance(4, 60.5f, false, false, handsReady: true));
	}

	[RegressionTest]
	private static void DisabledZoomStillSeparatesInputAndDoesNotDeployWhilePaused()
	{
		var handoff = new PhoneDeploymentHandoff(4, 1f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(4, 1.2f, false, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(4, 90f, false, true, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Ready, handoff.Advance(4, 91f, false, false, handsReady: true));
	}

	[RegressionTest]
	private static void ReopeningAnyPhonePermanentlyCancelsThePreviousDeploymentHandoff()
	{
		var handoff = new PhoneDeploymentHandoff(4, 1f);
		AssertEx.Equal(PhoneDeploymentHandoffState.Waiting, handoff.Advance(4, 1.2f, true, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Cancelled, handoff.Advance(5, 1.3f, true, true, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Cancelled, handoff.Advance(5, 2f, false, false, handsReady: true));
		AssertEx.Equal(PhoneDeploymentHandoffState.Cancelled, handoff.Advance(4, 3f, false, false, handsReady: true),
			"A stale handoff must not revive after a newer phone is closed.");
	}
}
