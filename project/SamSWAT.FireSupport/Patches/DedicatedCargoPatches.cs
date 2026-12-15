using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using HarmonyLib;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SPT.Reflection.Patching;
using System;
using System.Reflection;
using System.Linq;

namespace SamSWAT.FireSupport.ArysReloaded.Patches;

// Fika serializes ServiceType and SubServiceId, but not the private cost
// dictionary. Recreate that exact purchase on the receiving inventory.
[IgnoreAutoPatch]
internal sealed class DedicatedCargoDescriptorPatch : ModulePatch
{
	private static MethodBase Target => AccessTools.Method(
		typeof(PurchaseTraderServiceOperation), nameof(PurchaseTraderServiceOperation.ToDescriptor));
	protected override MethodBase GetTargetMethod() => Target;
	internal static bool Installed => Harmony.GetPatchInfo(Target)?.Postfixes.Any(
		p => p.PatchMethod.DeclaringType == typeof(DedicatedCargoDescriptorPatch)) == true;

	[PatchPostfix]
	private static void Postfix(GlobalConfiguration.ServiceData ___serviceData_0, InventoryOperationDescriptor __result) =>
		DedicatedCargo.TagDescriptor(___serviceData_0, __result);
}

[IgnoreAutoPatch]
internal sealed class DedicatedCargoReplayPatch : ModulePatch
{
	private static MethodBase Target => AccessTools.Method(
		typeof(PurchaseTraderServiceOperationDescriptor), nameof(PurchaseTraderServiceOperationDescriptor.ToInventoryOperation));
	protected override MethodBase GetTargetMethod() => Target;
	internal static bool Installed => Harmony.GetPatchInfo(Target)?.Prefixes.Any(
		p => p.PatchMethod.DeclaringType == typeof(DedicatedCargoReplayPatch)) == true;

	[PatchPrefix]
	private static bool Prefix(PurchaseTraderServiceOperationDescriptor __instance, IPlayer __0,
		ref OperationCreationResult<AbstractOperation> __result)
	{
		if (__instance.SubServiceId?.StartsWith(DedicatedCargoTicket.Prefix, StringComparison.Ordinal) != true)
			return true;

		if (__0 is not Player player || !DedicatedCargo.TryReplay(player, __instance, out var copy))
		{
			__result = new StringError("UH-60 transfer has no matching dispatch.");
			return false;
		}
		var result = ItemManipulator.PurchaseTraderService(copy, null, player.QuestController, player.InventoryController, true);
		if (result.Failed) __result = result.Error;
		else __result = new PurchaseTraderServiceOperation(__instance.OperationId, player.InventoryController, result.Value);
		return false;
	}
}
