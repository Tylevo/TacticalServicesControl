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
	private static void MailReassignsIdsButKeepsEachNestedContainer()
	{
		Entry[] shipment = [new("a","bag","stash",1), new("b","bag","stash",1),
			new("1","pouch","a",1), new("2","water","1",3), new("3","water","b",4)];
		Entry[] mail = [new("11","bag","mail",1), new("12","bag","mail",1),
			new("13","pouch","11",1), new("14","water","13",1),
			new("15","water","12",4), new("16","water","13",2)];
		var manifest = DeliveryManifest.Capture(shipment)!;
		AssertEx.True(manifest.Matches(DeliveryManifest.Capture(mail.Reverse())));
		AssertEx.False(manifest.Matches(DeliveryManifest.Capture(mail[..^1])));
		mail[^1] = mail[^1] with { ParentId = "12" };
		AssertEx.False(manifest.Matches(DeliveryManifest.Capture(mail)));
		mail[^1] = mail[^1] with { ParentId = "13", Template = "other" };
		AssertEx.False(manifest.Matches(DeliveryManifest.Capture(mail)));
		AssertEx.True(DeliveryManifest.Capture([new("1","a","2",1), new("2","b","1",1),
			new("ok","root",null,1)]) == null);
	}

	[RegressionTest]
	private static void PreserveAStockMailHoldAcrossSavesWithoutBlockingOtherDeliveries()
	{
		var data = StockDeliveryGuard.Hold(new() { ["anotherMod"] = "kept" });
		string saved = System.Text.Json.JsonSerializer.Serialize(data);
		var loaded = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(saved)!;
		AssertEx.True(StockDeliveryGuard.IsHeld(loaded));
		AssertEx.Equal("kept", loaded["anotherMod"].ToString());
		AssertEx.False(StockDeliveryGuard.IsHeld(null));
		AssertEx.False(StockDeliveryGuard.IsHeld(new()));
	}

	[RegressionTest]
	private static void RepeatedStockMailRequiresDistinctMatchingMessagesAfterTheDueTime()
	{
		var expected = DeliveryManifest.Capture([new("q","box",null,1)])!;
		DeliveryManifest? Match() => DeliveryManifest.Capture([new("different","box","mail",1)]);
		DeliveryManifest? Partial() => DeliveryManifest.Capture([new("other","paper","mail",1)]);
		AssertEx.False(StockDeliveryGuard.HasRepeatedMail(100, expected, [("a",99,Match),("b",130,Match)]));
		AssertEx.False(StockDeliveryGuard.HasRepeatedMail(100, expected, [("a",100,Match),("a",130,Match)]));
		AssertEx.False(StockDeliveryGuard.HasRepeatedMail(100, expected, [("a",100,Match),("b",100,Match)]));
		AssertEx.False(StockDeliveryGuard.HasRepeatedMail(100, expected, [("a",100,Match),("b",130,Partial)]));
		AssertEx.True(StockDeliveryGuard.HasRepeatedMail(100, expected, [("a",100,Match),("b",130,Match)]));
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
