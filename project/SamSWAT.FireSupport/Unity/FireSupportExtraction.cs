using BepInEx.Bootstrap;
using EFT;
using System;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public static class FireSupportExtraction
{
	public delegate bool ExtractOverrideHandler(Player player, string exitName);

	// Installed by the Fika integration when a Fika session is possible.
	// Fika reroutes extraction so an extracting host keeps the session alive
	// for remaining players; stopping the session directly instead strands
	// everyone else in a dead lobby.
	public static ExtractOverrideHandler ExtractOverride;

	// Installed by the Fika integration: true on a Fika client, in a raid that
	// another PC (a friend or the headless) hosts.
	public static Func<bool> RaidHostedElsewhereCheck;

	private static bool FikaPresent => Chainloader.PluginInfos.ContainsKey("com.fika.core");

	public static ExtractionRoute TryOverrideExtract(Player player, string exitName)
	{
		try
		{
			var route = ExtractOverride;
			return ExtractionRouting.Resolve(FikaPresent,
				route == null ? null : () => route(player, exitName),
				ex => FireSupportPlugin.LogSource?.LogWarning($"TSC extraction handoff failed: {ex.Message}"));
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC extraction handoff unavailable: {ex.Message}");
			return ExtractionRoute.Unavailable;
		}
	}

	public static bool IsRaidHostedElsewhere
	{
		get
		{
			try
			{
				return RaidHostedElsewhereCheck?.Invoke() ?? FikaPresent;
			}
			catch (Exception)
			{
				// Unknown: lock host-only services rather than risk them on a client.
				return true;
			}
		}
	}
}
