namespace SamSWAT.FireSupport.ArysReloaded;

internal static class StockDeliveryGuard
{
	// BtrDelivery.ExtensionData round-trips with the queued package, even across
	// restarts. A hold belongs to one delivery, never the entire profile.
	private const string HoldKey = "tscStockMailHold";

	internal static bool IsHeld(Dictionary<string, object>? data) => data?.ContainsKey(HoldKey) == true;

	internal static Dictionary<string, object> Hold(Dictionary<string, object>? data)
	{
		data ??= new();
		data[HoldKey] = true;
		return data;
	}

	// Older builds never recorded the message ID. Multiple matching deliveries
	// on different ticks are grounds to pause for review, never to discard loot.
	internal static bool HasRepeatedMail(long? scheduled, DeliveryManifest expected,
		IEnumerable<(string Id, long? SentAt, Func<DeliveryManifest?> Contents)> messages)
	{
		if (scheduled is not > 0) return false;
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		long? first = null;
		foreach (var message in messages)
		{
			if (message.SentAt is not long sent || sent < scheduled.Value ||
			    !seen.Add(message.Id) || !expected.Matches(message.Contents())) continue;
			if (first.HasValue && first.Value != sent) return true;
			first = sent;
		}
		return false;
	}
}
