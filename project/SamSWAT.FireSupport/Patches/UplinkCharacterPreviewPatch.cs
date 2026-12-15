using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SPT.Reflection.Patching;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Patches;

internal sealed class UplinkPreviewEquipmentPatch : ModulePatch
{
	private static readonly ConditionalWeakTable<PlayerVisualRepresentation, InventoryEquipment> s_sourceEquipment = new();

	protected override MethodBase GetTargetMethod() => typeof(Profile).GetMethod(nameof(Profile.GetVisualEquipmentState));

	[PatchPostfix]
	private static void Postfix(Profile __instance, PlayerVisualRepresentation __result)
	{
		InventoryEquipment equipment = __instance.Inventory?.Equipment;
		if (equipment != null && __result != null && !ReferenceEquals(equipment, __result.Equipment))
		{
			// Visual clones omit pocket contents. Keep the source for this preview without modifying the clone.
			s_sourceEquipment.GetValue(__result, _ => equipment);
		}
	}

	internal static InventoryEquipment GetSourceEquipment(PlayerVisualRepresentation preview) =>
		preview != null && s_sourceEquipment.TryGetValue(preview, out InventoryEquipment equipment)
			? equipment
			: preview?.Equipment;
}

internal sealed class UplinkCharacterPreviewPatch : ModulePatch
{
	protected override MethodBase GetTargetMethod() => typeof(PlayerModelView).GetMethod(nameof(PlayerModelView.Show),
		new[] { typeof(PlayerVisualRepresentation), typeof(InventoryController), typeof(Action), typeof(float), typeof(Vector3?), typeof(bool) });

	[PatchPrefix]
	private static void Prefix(PlayerModelView __instance, PlayerVisualRepresentation playerVisual)
	{
		UplinkArmTabletController.BindPreview(__instance, UplinkPreviewEquipmentPatch.GetSourceEquipment(playerVisual));
	}
}
