using System.Reflection;
using System.Threading.Tasks;
using EFT.InventoryLogic;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SPT.Reflection.Patching;
using UnityEngine;
using ItemIconRenderer = IconCreatorBase<EFT.InventoryLogic.Item, ItemIcon>;

namespace SamSWAT.FireSupport.ArysReloaded.Patches;

internal sealed class UplinkItemIconPatch : ModulePatch
{
	private sealed class TabletCapture
	{
		internal Sprite Sprite;
	}

	protected override MethodBase GetTargetMethod() =>
		typeof(ItemIconCreator).GetMethod(nameof(ItemIconCreator.RenderModel));

	[PatchPrefix]
	private static void Prefix(Item item, ref ItemIconRenderer.SpriteFactory spriteFactory, out TabletCapture __state)
	{
		__state = null;
		if (!UavDeviceConstants.IsUavDeviceTemplate(item) || !UplinkTabletModel.WantTabletFor(item))
		{
			return;
		}

		bool wrist = UavDeviceConstants.IsWristUplink(item);
		var tabletCapture = new TabletCapture();
		__state = tabletCapture;
		ItemIconRenderer.SpriteFactory render = spriteFactory;
		spriteFactory = async (model, pivot) =>
		{
			UplinkInspectTablet.Apply(model, wrist);
			bool tabletApplied = model != null &&
			                     UplinkTabletModel.DirectChild(model.transform, UplinkInspectTablet.ObjectName) != null;
			Sprite sprite = await render(model, pivot);
			if (tabletApplied)
			{
				tabletCapture.Sprite = sprite;
			}
			return sprite;
		};
	}

	[PatchPostfix]
	private static void Postfix(ref Task<ItemIconRenderer.RenderModelResult> __result, TabletCapture __state)
	{
		if (__state != null)
		{
			__result = UseTabletCapture(__result, __state);
		}
	}

	private static async Task<ItemIconRenderer.RenderModelResult> UseTabletCapture(
		Task<ItemIconRenderer.RenderModelResult> render, TabletCapture capture)
	{
		ItemIconRenderer.RenderModelResult result = await render;
		// The loot prefab can override the generated sprite with its original phone icon.
		if (capture.Sprite != null)
		{
			result.sprite = capture.Sprite;
		}
		return result;
	}
}

internal sealed class UplinkItemIconHashPatch : ModulePatch
{
	private const int HandheldTabletIconSalt = 0x39D978A5;
	private const int WristTabletIconSalt = 0x472BA9EB;

	protected override MethodBase GetTargetMethod() => typeof(IconsHash).GetMethod(nameof(IconsHash.GetItemHash));

	[PatchPostfix]
	private static void Postfix(Item item, ref int __result)
	{
		if (UavDeviceConstants.IsUavDeviceTemplate(item) && UplinkTabletModel.WantTabletFor(item))
		{
			__result ^= UavDeviceConstants.IsWristUplink(item) ? WristTabletIconSalt : HandheldTabletIconSalt;
		}
	}
}
