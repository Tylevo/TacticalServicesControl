using System;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// All coordinates are in the same top-left design space as the hit regions.
// Leave room for the status line and the cancel and deploy controls even
// when every service is present, including the optional ninth one.
internal static class PhoneMenuLayout
{
	internal static TerraGroupPhoneState AdjacentPage(TerraGroupPhoneState page, bool forward) => page switch
	{
		TerraGroupPhoneState.ServiceCategory => forward ? TerraGroupPhoneState.DeploySelect : TerraGroupPhoneState.UavRadarLive,
		TerraGroupPhoneState.DeploySelect => forward ? TerraGroupPhoneState.UavRadarLive : TerraGroupPhoneState.ServiceCategory,
		_ => forward ? TerraGroupPhoneState.ServiceCategory : TerraGroupPhoneState.DeploySelect
	};

	internal const int MaxEntries = 9;
	internal const float RadarSize = 450f;

	internal static (float X, float Y, float Width, float Height) Entry(bool wrist, int count, int index)
	{
		if (count < 1 || count > MaxEntries || index < 0 || index >= count)
			throw new ArgumentOutOfRangeException(nameof(index));
		int columns = wrist && count > 1 ? 2 : 1;
		int rows = (count + columns - 1) / columns;
		const float gap = 8;
		float width = ((wrist ? 960f : 512f) - (columns - 1) * gap) / columns;
		float available = wrist ? 330f : 765f;
		float height = Math.Min(wrist ? 154f : 120f, (available - (rows - 1) * gap) / rows);
		float top = (wrist ? 139f : 152f) + (available - rows * height - (rows - 1) * gap) * .5f;
		return (32 + index % columns * (width + gap), top + index / columns * (height + gap), width, height);
	}
}
