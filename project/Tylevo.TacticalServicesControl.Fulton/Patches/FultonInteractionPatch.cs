using EFT;
using EFT.UI;
using HarmonyLib;
using JetBrains.Annotations;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SPT.Reflection.Patching;
using System.Collections.Generic;
using System.Reflection;

namespace SamSWAT.FireSupport.ArysReloaded.Patches;

/// <summary>Like the helicopter hoist, defer to loot and doors and use EFT's bound interaction key.</summary>
[UsedImplicitly]
internal sealed class FultonInteractionPatch : ModulePatch
{
	protected override MethodBase GetTargetMethod() =>
		AccessTools.Method(typeof(GamePlayerOwner), nameof(GamePlayerOwner.InteractionsChangedHandler));

	[PatchPostfix]
	private static void Postfix(GamePlayerOwner __instance)
	{
		FultonSequence pickup = FultonSequence.Active;
		var guest = FultonGuest.Current;
		if ((pickup == null && guest == null) || __instance?.AvailableInteractionState == null ||
		    __instance.AvailableInteractionState.Value != null) return;

		Player player = __instance.Player;
		FultonKitAction step = pickup != null ? pickup.OfferedAction(player) : guest.OfferedAction(player);
		if (step == FultonKitAction.None) return;
		var actions = new AvailableInteractionState
		{
			Actions = new List<InteractionAction>
			{
				new()
				{
					Name = step switch
					{
						FultonKitAction.Launch => "LAUNCH FULTON BALLOON",
						FultonKitAction.Fit => "PUT ON FULTON HARNESS",
						_ => "CLIP IN TO FULTON"
					},
					Action = () =>
					{
						if (pickup != null && pickup == FultonSequence.Active) pickup.Interact(player, step);
						else if (guest != null && guest == FultonGuest.Current) guest.Interact(player, step);
					}
				}
			}
		};
		actions.InitSelected();
		__instance.AvailableInteractionState.Value = actions;
	}
}
