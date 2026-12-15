using SamSWAT.FireSupport.ArysReloaded.Unity;
using System;
using EFT;
using TscHh60Visual;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

public static class EscortBridge
{
	public static DedicatedCoverRoster<Player> Roster { get; } = new();

	public static bool IsHostileBot(Player caller, Player player) =>
		EscortBenchTargeting.HasLocalHostility(caller, player);

	public static bool IsReady => Hh60Controller.IsReady;
	public static EscortAddonStatus Status => IsReady ? EscortAddonStatus.Ready : EscortAddonStatus.NotInstalled;

	public static bool CanHostDedicated()
	{
		try { return IsReady && Hh60Controller.DedicatedPickupAvailable(true, out _); }
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC dedicated pickup check failed. {ex.Message}");
			return false;
		}
	}

	public static bool TryCheckReady(out string reason, out string detail)
	{
		detail = string.Empty;
		if (!IsReady)
		{
			reason = EscortServiceMessages.NotInstalled;
			return false;
		}
		try
		{
			bool remote = FireSupportServerConfigClient.IsFikaClientHostAuthorityActive;
			if (remote && !DedicatedServices.CoveredPickup)
			{
				reason = EscortServiceMessages.HostOnly;
				return false;
			}
			bool available = remote
				? Hh60Controller.DedicatedPickupAvailable(false, out detail)
				: Hh60Controller.TryGetLocalRaid(out _, out _, out detail);
			detail ??= string.Empty;
			reason = available ? string.Empty : EscortServiceMessages.Refused;
			return available;
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC covered pickup check failed. {ex.Message}");
			reason = EscortServiceMessages.Failed;
			return false;
		}
	}
}
