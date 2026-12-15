using EFT;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// No input ownership and no movement here. The real props, visible prompt and
// pose solver must all agree on which side of the kit the player is using.
internal static class FultonApproach
{
	internal static Vector3 Origin(FultonKitProp kit, int spare)
	{
		if (spare < 0) return kit.Position;
		Vector3 shift = kit.HarnessCase.Spare(spare) - kit.HarnessCase.Position;
		shift.y = 0f;
		return kit.Position + Vector3.ClampMagnitude(shift, 1.4f);
	}

	internal static Quaternion Orientation(FultonKitProp kit, int side) =>
		kit.Root.transform.rotation * Quaternion.Euler(0f, 90f * (side + 1), 0f);

	internal static Vector3 Mark(FultonKitProp kit, int spare = -1, int side = -1) =>
		Origin(kit, spare) - Orientation(kit, side) * Vector3.right * FultonDonning.KitDistance;

	internal static bool Close(Player player, Vector3 spot)
	{
		var d = player.Position - spot;
		return FultonInteractionPolicy.AtStance(d.x * d.x + d.z * d.z, d.y);
	}

	internal static bool CanOffer(Player player, FultonKitProp kit, FultonKitAction action,
		int spare = -1, int side = -1)
	{
		if (kit?.Root == null) return false;
		Vector3 at = Mark(kit, spare, side);
		Vector3 delta = player.Position - at;
		if (!FultonInteractionPolicy.AtStance(delta.x * delta.x + delta.z * delta.z, 0f)) return false;
		Vector3 target = action == FultonKitAction.Fit && kit.HarnessCase != null
			? (spare < 0 ? kit.HarnessCase.Position : kit.HarnessCase.Spare(spare))
			: kit.Position;
		Vector3 look = target - player.Position;
		look.y = 0f;
		Vector3 forward = Quaternion.Euler(0f, player.Rotation.x, 0f) * Vector3.forward;
		if (!FultonInteractionPolicy.FacingTarget(Vector3.Dot(forward, look.normalized))) return false;
		if (!kit.IsAuthored) return Close(player, at);
		return FultonSiteValidator.TryFindGround(at + Vector3.up * .3f, out var ground, out var normal) &&
			Mathf.Abs(ground.y - at.y) <= FultonSuitUpPolicy.MaxSpotStep &&
			Vector3.Angle(normal, Vector3.up) <= FultonSuitUpPolicy.MaxSpotSlope && Close(player, ground);
	}
}
