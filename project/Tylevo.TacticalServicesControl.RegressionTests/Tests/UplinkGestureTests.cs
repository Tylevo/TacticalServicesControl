using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class UplinkGestureTests
{
	[RegressionTest]
	private static void UplinkOpensImmediatelyAndDoesNotRepeatWithoutActiveScan()
	{
		var key = new UplinkGesture();
		AssertEx.Equal(UplinkAction.Toggle, key.Read(true, true, true, false, 1));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, true, true, 2));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, true, 3));
	}

	[RegressionTest]
	private static void UplinkShortTapDuringScanOpensOnce()
	{
		var key = new UplinkGesture();
		AssertEx.Equal(UplinkAction.None, key.Read(true, true, true, true, 0));
		AssertEx.Equal(UplinkAction.Toggle, key.Read(true, false, false, false, 0.18f));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, false, 0.19f));
		AssertEx.Equal(UplinkAction.Toggle, key.Read(true, true, false, true, 4));
	}

	[RegressionTest]
	private static void RadarReleaseDuringRaiseCannotOpenBuy()
	{
		var key = new UplinkGesture();
		AssertEx.Equal(UplinkAction.None, key.Read(true, true, true, true, 0));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, true, false, 0.23f));
		AssertEx.Equal(UplinkAction.Peek, key.Read(true, false, true, false, UplinkGesture.HoldSeconds));
		AssertEx.Equal(UplinkAction.Peek, key.Read(true, false, true, false, 0.29f));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, false, 0.30f));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, false, 0.31f));
	}

	[RegressionTest]
	private static void FocusInventoryIncomingCallAndRaidResetDiscardPress()
	{
		var key = new UplinkGesture();
		foreach (float elapsed in new [] { 0.1f, 0.4f })
		{
			key.Read(true, true, true, true, 0);
			key.Read(true, false, true, true, elapsed);
			AssertEx.Equal(UplinkAction.None, key.Read(false, false, true, false, 0.5f));
			AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, true, 0.7f));
			key.Read(true, true, true, true, 1);
			key.Reset();
			AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, true, 2));
		}
	}

	[RegressionTest]
	private static void DroppedFrameDuringRadarHoldDoesNotOpenTheUplinkOnRelease()
	{
		var key = new UplinkGesture();
		AssertEx.Equal(UplinkAction.None, key.Read(true, true, true, true, 0));
		AssertEx.Equal(UplinkAction.None, key.Read(true, false, false, true, .45f));
		AssertEx.Equal(UplinkAction.Toggle, key.Read(true, true, true, false, .55f));
	}

	[RegressionTest]
	private static void UplinkPagesWrapBothWays()
	{
		var pages = new[] { TerraGroupPhoneState.ServiceCategory, TerraGroupPhoneState.DeploySelect, TerraGroupPhoneState.UavRadarLive };
		for (int i = 0; i < pages.Length; i++)
		{
			var next = PhoneMenuLayout.AdjacentPage(pages[i], true);
			AssertEx.Equal(pages[(i + 1) % pages.Length], next);
			AssertEx.Equal(pages[i], PhoneMenuLayout.AdjacentPage(next, false));
		}
	}
}
