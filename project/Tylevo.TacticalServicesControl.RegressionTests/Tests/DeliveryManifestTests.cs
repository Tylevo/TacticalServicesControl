using SamSWAT.FireSupport.ArysReloaded;
using Entry = SamSWAT.FireSupport.ArysReloaded.DeliveryManifest.Entry;

internal static class DeliveryManifestTests
{
	[RegressionTest]
	private static void CountUnitsInsteadOfStackRecords()
	{
		var source = new[] { new Entry("a", "supply", "stash", 50) };
		var expected = DeliveryManifest.Capture(source)!;
		source[0] = source[0] with { Stack = 1 };
		AssertEx.False(expected.Matches(DeliveryManifest.Capture(source)));
		AssertEx.True(expected.Matches(DeliveryManifest.Capture([
			new("b", "supply", "mail", 20), new("c", "supply", "mail", 30)])));
		AssertEx.False(expected.Matches(DeliveryManifest.Capture([
			new("b", "supply", "mail", 20), new("c", "other", "mail", 30)])));
		AssertEx.False(expected.Matches(DeliveryManifest.Capture([new("a", "supply", null, 51)])));
	}

	[RegressionTest]
	private static void KeepContentsWithTheirContainers()
	{
		Entry[] cargo = [new("one", "bag", "stash", null), new("two", "bag", "stash", 1),
			new("a", "food", "one", 2), new("b", "food", "two", null)];
		var expected = DeliveryManifest.Capture(cargo)!;
		cargo[0] = cargo[0] with { ParentId = "mail", Stack = 1 };
		AssertEx.True(expected.Matches(DeliveryManifest.Capture(cargo.Reverse())));
		cargo[2] = cargo[2] with { ParentId = "two" };
		AssertEx.False(expected.Matches(DeliveryManifest.Capture(cargo)));
	}

	[RegressionTest]
	private static void RetryTheSaveWithoutSendingMailOrCompletingAReplacementProfile()
	{
		object profile = new();
		var pending = new DeliverySaveRetry();
		int completed = 0, writes = 0;
		Task<bool> Save() => Task.FromResult(++writes == 3);
		AssertEx.False(pending.SaveAsync(profile, Save, () => completed++).GetAwaiter().GetResult());
		AssertEx.True(pending.HasPending(profile));
		AssertEx.True(pending.FlushAsync(new object(), Save).GetAwaiter().GetResult());
		AssertEx.False(pending.FlushAsync(profile, Save).GetAwaiter().GetResult());
		AssertEx.Equal(0, completed);
		AssertEx.True(pending.FlushAsync(profile, Save).GetAwaiter().GetResult());
		AssertEx.True(pending.FlushAsync(profile, Save).GetAwaiter().GetResult());
		AssertEx.Equal(3, writes);
		AssertEx.Equal(1, completed);
		AssertEx.False(pending.HasPending(profile));
	}

	[RegressionTest]
	private static void InvalidOrAmbiguousReceiptsCannotComplete()
	{
		foreach (var amount in new[] { 0d, -1d, 1.5d, double.NaN, double.PositiveInfinity, 3e10 })
			AssertEx.True(DeliveryManifest.Capture([new("id", "food", null, amount)]) == null);
		AssertEx.True(DeliveryManifest.Capture([]) == null);
		AssertEx.True(DeliveryManifest.Capture([new("id", "food", null, 2), new("id", "food", null, 2)]) == null);
	}
}
