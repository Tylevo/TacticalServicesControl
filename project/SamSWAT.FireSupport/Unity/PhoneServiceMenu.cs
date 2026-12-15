using System;
using System.Collections.Generic;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The on-screen tabs, pointer regions and number keys share one service order.
internal static class PhoneServiceMenu
{
	internal static readonly IReadOnlyList<ESupportType> Tabs =
		Array.AsReadOnly(new[] { ESupportType.Extract, ESupportType.Strafe, ESupportType.Uav });

	private static readonly IReadOnlyList<ESupportType> Extraction =
		Array.AsReadOnly(new[] { ESupportType.Extract, ESupportType.PriorityExfil, ESupportType.Escort });
	private static readonly IReadOnlyList<ESupportType> ExtractionWithFulton =
		Array.AsReadOnly(new[] { ESupportType.Extract, ESupportType.PriorityExfil, ESupportType.Escort, ESupportType.Fulton });
	private static readonly IReadOnlyList<ESupportType> Support =
		Array.AsReadOnly(new[] { ESupportType.Strafe, ESupportType.DoubleStrafe, ESupportType.Mortar });
	private static readonly IReadOnlyList<ESupportType> Recon =
		Array.AsReadOnly(new[] { ESupportType.Uav, ESupportType.FocusedSweep });

	internal static ESupportType FirstService => Tabs[0];

	internal static IReadOnlyList<ESupportType> Rows(ESupportType selected, bool fultonInstalled) =>
		FireSupportDeploymentSelection.GetServiceFamily(selected) switch
		{
			ESupportType.Extract => fultonInstalled ? ExtractionWithFulton : Extraction,
			ESupportType.Strafe => Support,
			ESupportType.Uav => Recon,
			_ => Array.Empty<ESupportType>()
		};

	internal static ESupportType AdjacentTab(ESupportType selected, bool next)
	{
		var family = FireSupportDeploymentSelection.GetServiceFamily(selected);
		for (int i = 0; i < Tabs.Count; i++)
			if (Tabs[i] == family)
				return Tabs[(i + (next ? 1 : -1) + Tabs.Count) % Tabs.Count];
		return FirstService;
	}
}
