using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using SamSWAT.FireSupport.ArysReloaded.Patches;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public static class DedicatedCargo
{
	private static readonly Dictionary<string, DedicatedCargoTicket> Tickets = new(StringComparer.Ordinal);
	private static readonly ConditionalWeakTable<GlobalConfiguration.ServiceData, Tag> Tags = new();
	private sealed class Tag { public string Request; }

	public static bool PatchesReady { get; private set; }

	// Invoked by the optional interop only after Fika has loaded. Neither patch
	// is part of Core's automatic patch scan on a solo SPT installation.
	public static void EnableForFika()
	{
		if (PatchesReady) return;
		if (!DedicatedCargoDescriptorPatch.Installed) new DedicatedCargoDescriptorPatch().Enable();
		if (!DedicatedCargoReplayPatch.Installed) new DedicatedCargoReplayPatch().Enable();
		PatchesReady = DedicatedCargoDescriptorPatch.Installed && DedicatedCargoReplayPatch.Installed;
	}
	public static void Reset() => Tickets.Clear();

	public static bool CanDispatch => PatchesReady &&
		FireSupportItemTransfer.TryResolveCanonicalController(Singleton<GameWorld>.Instance, out _, out _);

	public static bool Prepare(string id, string profile, Player player, float waitSeconds)
	{
		if (string.IsNullOrEmpty(id) || id.Length > 96 || string.IsNullOrWhiteSpace(profile) ||
		    !FireSupportItemTransfer.TryResolveCanonicalController(Singleton<GameWorld>.Instance, out var controller, out _))
			return false;
		if (player != null && (player.ProfileId != profile ||
		    !FireSupportItemTransfer.TryEnsurePlayerTransferGrid(controller, player, out _))) return false;
		if (Tickets.TryGetValue(id, out var existing))
			return existing.Matches(profile, id, (int)controller.ServiceType, Time.unscaledTime);
		if (Tickets.Count >= 512) return false;
		Tickets[id] = new DedicatedCargoTicket(profile, id, (int)controller.ServiceType,
			Time.unscaledTime + Math.Max(0f, waitSeconds) + 300f);
		return true;
	}

	internal static bool Matches(string request, string profile, ETraderServiceType type, float margin = 0f) =>
		!string.IsNullOrEmpty(request) && Tickets.TryGetValue(request, out var ticket) &&
		ticket.Matches(profile, request, (int)type, Time.unscaledTime + margin);

	internal static void Mark(GlobalConfiguration.ServiceData copy, string request)
	{
		Tags.Add(copy, new Tag { Request = request });
	}

	// Only copies made for the active UH-60 purchase can acquire a wire tag.
	// The game keeps the original empty subservice ID for local execution.
	internal static void TagDescriptor(GlobalConfiguration.ServiceData copy, InventoryOperationDescriptor descriptor)
	{
		if (copy == null || !Tags.TryGetValue(copy, out var tag) ||
		    descriptor is not PurchaseTraderServiceOperationDescriptor purchase ||
		    !string.IsNullOrEmpty(purchase.SubServiceId)) return;
		purchase.SubServiceId = DedicatedCargoTicket.Prefix + tag.Request;
	}

	internal static bool TryReplay(Player player, PurchaseTraderServiceOperationDescriptor descriptor,
		out GlobalConfiguration.ServiceData copy)
	{
		copy = null;
		if (player == null || player.InventoryController == null ||
		    descriptor.ServiceType is not (ETraderServiceType.TransitItemsDelivery or ETraderServiceType.BtrItemsDelivery))
			return false;
		string request = descriptor.SubServiceId.Substring(DedicatedCargoTicket.Prefix.Length);
		if (!Tickets.TryGetValue(request, out var ticket) ||
		    !Singleton<GlobalConfiguration>.Instance.ServicesData.TryGetValue(descriptor.ServiceType, out var source) ||
		    !ticket.TryBind(player.ProfileId, request, (int)descriptor.ServiceType, descriptor.OperationId, Time.unscaledTime))
			return false;
		copy = CargoTransferServiceData.CopyWithIncludedHandling(source);
		Mark(copy, request);
		return true;
	}

	public static bool Close(string id, string profile) =>
		!string.IsNullOrEmpty(id) && Tickets.TryGetValue(id, out var ticket) && ticket.Close(profile, id);
}
