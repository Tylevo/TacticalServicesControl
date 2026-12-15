namespace SamSWAT.FireSupport.ArysReloaded;

/// <summary>Snapshot taken before SPT reparents the delivered item trees for mail.</summary>
internal sealed class DeliveryManifest
{
	internal readonly record struct Entry(string Id, string Template, string? ParentId, double? Stack);
	private readonly record struct Key(string Parent, string Template, string ContainerId);
	private readonly Dictionary<Key, long> _quantities = new();

	private DeliveryManifest() { }

	internal static DeliveryManifest? Capture(IEnumerable<Entry> items)
	{
		var entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
		foreach (Entry item in items)
		{
			if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Template) ||
			    !entries.TryAdd(item.Id, item))
				return null;
		}
		if (entries.Count == 0) return null;

		var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Entry item in entries.Values)
		{
			if (item.ParentId != null && entries.ContainsKey(item.ParentId))
				parents.Add(item.ParentId);
		}

		var result = new DeliveryManifest();
		foreach (Entry entry in entries.Values)
		{
			double quantity = entry.Stack ?? 1d;
			if (!double.IsFinite(quantity) || quantity <= 0 || quantity > int.MaxValue ||
			    Math.Truncate(quantity) != quantity)
				return null;

			// External parents are inventory/mail roots. Within the delivery, keep
			// every container distinct and allow leaf stacks to split or merge.
			string parent = entry.ParentId != null && parents.Contains(entry.ParentId)
				? entry.ParentId.ToUpperInvariant() : string.Empty;
			string container = parents.Contains(entry.Id) ? entry.Id.ToUpperInvariant() : string.Empty;
			var key = new Key(parent, entry.Template.ToUpperInvariant(), container);
			result._quantities[key] = checked(result._quantities.GetValueOrDefault(key) + (long)quantity);
		}
		return result;
	}

	internal bool Matches(DeliveryManifest? actual) =>
		actual != null && _quantities.Count == actual._quantities.Count &&
		_quantities.All(pair => actual._quantities.TryGetValue(pair.Key, out long count) && count == pair.Value);
}
