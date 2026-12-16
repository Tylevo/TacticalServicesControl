namespace SamSWAT.FireSupport.ArysReloaded;

/// <summary>Snapshot of item quantities and nesting before SPT creates a mail attachment.</summary>
internal sealed class DeliveryManifest
{
	internal readonly record struct Entry(string Id, string Template, string? ParentId, double? Stack);
	private readonly string _contents;
	private readonly Dictionary<string, string> _containers;

	private DeliveryManifest(string contents, Dictionary<string, string> containers)
	{
		_contents = contents;
		_containers = containers;
	}

	internal static DeliveryManifest? Capture(IEnumerable<Entry> items)
	{
		var entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
		foreach (Entry item in items)
		{
			double quantity = item.Stack ?? 1d;
			if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Template) ||
			    !double.IsFinite(quantity) || quantity <= 0 || quantity > int.MaxValue ||
			    Math.Truncate(quantity) != quantity || !entries.TryAdd(item.Id, item))
				return null;
		}
		if (entries.Count == 0) return null;

		// SPT’s mail service assigns fresh IDs to the entire tree. Resolve
		// parents within each snapshot, then compare each bag with its own contents.
		var children = entries.Values.ToLookup(
			e => e.ParentId != null && entries.ContainsKey(e.ParentId) ? e.ParentId : string.Empty,
			StringComparer.OrdinalIgnoreCase);
		var containers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		int visited = 0;

		string? Describe(string parent, int depth)
		{
			if (depth > 64) return null;
			var leaves = new Dictionary<string, long>(StringComparer.Ordinal);
			var parts = new List<string>();
			foreach (Entry item in children[parent])
			{
				visited++;
				string template = item.Template.ToUpperInvariant();
				long count = (long)(item.Stack ?? 1d);
				if (!children.Contains(item.Id))
				{
					// SPT can split or merge stacks within a single parent.
					leaves[template] = checked(leaves.GetValueOrDefault(template) + count);
					continue;
				}

				string? nested = Describe(item.Id, depth + 1);
				if (nested == null) return null;
				string bag = $"{template.Length}:{template}*{count}[{nested}]";
				containers.Add(item.Id, bag);
				parts.Add(bag);
			}
			foreach (var (template, count) in leaves)
				parts.Add($"{template.Length}:{template}*{count};");
			parts.Sort(StringComparer.Ordinal);
			return string.Concat(parts);
		}

		string? tree = Describe(string.Empty, 0);
		// A cycle has no root. Never confirm a partial traversal.
		return tree != null && visited == entries.Count ? new DeliveryManifest(tree, containers) : null;
	}

	internal bool Matches(DeliveryManifest? actual) =>
		actual != null && _contents == actual._contents &&
		_containers.All(pair => !actual._containers.TryGetValue(pair.Key, out string? value) || pair.Value == value);
}
