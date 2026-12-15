using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SamSWAT.FireSupport.ArysReloaded;

/// <summary>
/// Allows the TSC devices (the hand-held Uplink and the TSC Wrist Uplink) in
/// pocket special slots without replacing another mod's layout or moving items
/// in player profiles. The client allows only one of them there at a time.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class TscUplinkSpecialSlotService(TemplateTable templateTable)
{
	public const string UplinkTemplateId = "66f51f3a0000000000000a01";
	public const string WristUplinkTemplateId = "66f51f3a0000000000000a06";
	public const string StandardPocketsTemplateId = "627a4e6b255f7527fb05a0f6";
	public const string UnheardPocketsTemplateId = "65e080be269cbd5c5005e529";
	public const string PocketsParentId = "557596e64bdc2dc2118b4571";
	private static readonly string[] DeviceTemplateIds = [UplinkTemplateId, WristUplinkTemplateId];

	/// <summary>
	/// Runs after item registration and again after other mods have configured
	/// pockets. Only the TSC devices are added to existing special-slot allowlists.
	/// </summary>
	public void ConfigurePocketTemplates()
	{
		foreach ((MongoId templateId, TemplateItem pockets) in templateTable.Items)
		{
			if (pockets.Properties?.Slots == null || !IsPocketsTemplate(templateId, pockets))
			{
				continue;
			}

			foreach (Slot slot in pockets.Properties.Slots.Where(IsSpecialSlot))
			{
				AddUplinkEligibility(slot);
			}
		}
	}

	private bool IsPocketsTemplate(MongoId templateId, TemplateItem template)
	{
		if (templateId.Equals(new MongoId(StandardPocketsTemplateId)) ||
		    templateId.Equals(new MongoId(UnheardPocketsTemplateId)))
		{
			return true;
		}

		var visited = new HashSet<MongoId> { templateId };
		MongoId parentId = template.Parent;
		while (!parentId.IsEmpty && visited.Add(parentId))
		{
			if (parentId.Equals(new MongoId(PocketsParentId))) return true;
			if (!templateTable.Items.TryGetValue(parentId, out TemplateItem? parent)) return false;
			parentId = parent.Parent;
		}
		return false;
	}

	private static bool IsSpecialSlot(Slot slot)
	{
		// Match EFT's Slot.IsSpecial, including names supplied by custom layouts.
		return slot.Name?.Contains("SpecialSlot", StringComparison.Ordinal) == true;
	}

	private static void AddUplinkEligibility(Slot slot)
	{
		// No filters means unrestricted in EFT; do not narrow an unrestricted slot.
		foreach (SlotFilter filter in slot.Properties?.Filters ?? [])
		{
			filter.Filter ??= [];
			foreach (string templateId in DeviceTemplateIds)
			{
				var device = new MongoId(templateId);
				if (!filter.Filter.Contains(device))
				{
					filter.Filter.Add(device);
				}
			}
		}
	}
}
