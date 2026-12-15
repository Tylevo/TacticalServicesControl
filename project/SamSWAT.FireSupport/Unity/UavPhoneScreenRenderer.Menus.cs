using System;
using UnityEngine;
using UnityEngine.UI;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public sealed partial class UavPhoneScreenRenderer
{
	private static string StationStatus()
	{
		if (!string.IsNullOrEmpty(FireSupportProgression.RestrictionReason))
			return FireSupportProgression.RestrictionReason;
		var station = FireSupportController.Instance;
		if (station == null || station.IsSupportAvailable()) return "Station ready";
		int seconds = station.CooldownSecondsRemaining;
		return seconds > 0 ? $"Station busy   {seconds / 60:00}:{seconds % 60:00}" : "Station busy";
	}

	private void BuildDeploySelectScreen()
	{
		bool wrist = UseWristMenuLayout || HasNavigation;
		var layout = NativeScreen("TerraGroup Deploy Select Screen", TerraGroupPhoneState.DeploySelect,
			out _deployGroup, portrait: !wrist);
		NativeChrome(layout, !wrist, HasNavigation ? "" : "Deploy", wallet: false);
		if (HasNavigation) Navigation(layout);
		float right = wrist ? 992 : 544;
		float footerY = wrist ? 493 : 938;
		var entries = FireSupportDeployMenu.GetOwnedEntries();
		if (entries.Count == 0)
		{
			float centre = wrist ? 512 : 288;
			float row = wrist ? 155 : 335;

			NativeIcon(layout, "stock", centre - 40, row, 80, true);
			NativeText(layout, "No authorizations held", 34, NativeInk, 32, row + 96, right - 32, 64, true,
				TextAnchor.MiddleCenter);
			NativeText(layout, "", 22, NativeMuted, 40, row + 162, right - 48, 76, false, TextAnchor.MiddleCenter,
				() => string.IsNullOrEmpty(FireSupportProgression.RestrictionReason)
					? (HasNavigation ? "Choose Buy to get a service." : $"Open Buy with [{UplinkBinding.AnswerLabel}]")
					: FireSupportProgression.RestrictionReason);
			NativeButton(layout, "Close", 32, footerY, right - 32, 60, new PhonePointerAction(PhonePointerActionKind.Close));
			return;
		}

		NativeText(layout, "", 21, NativeAccent, 32, 79, right - 32, wrist ? 52 : 68, true, live: StationStatus);
		int selected = Mathf.Clamp(_deploySelectionIndex, 0, entries.Count - 1);
		for (int i = 0; i < entries.Count; i++)
		{
			var type = entries[i];
			var (x, y, w, h) = PhoneMenuLayout.Entry(wrist, entries.Count, i);
			bool active = i == selected;
			float size = Mathf.Min(h - 12, 86);
			float left = x + 56 + size;
			NativeCell(layout, x, y, w, h, active);
			NativeText(layout, (i + 1).ToString(), 20, active ? NativeAccent : NativeMuted,
				x + 6, y, 32, h, true, TextAnchor.MiddleCenter);
			NativeIcon(layout, NativeServiceIcon(type), x + 43, y + (h - size) / 2, size, active);
			NativeText(layout, GetServiceTitle(type), h > 104 ? 24 : 20,
				active ? NativeAccent : NativeInk, left, y + 4, x + w - left - 99, h - 8, true);
			NativeText(layout, "", 17, NativeMuted, x + w - 96, y, 84, h, true, TextAnchor.MiddleRight,
				() => NativeAvailable(type) ? NativeHeld(type) : "LOCKED");
			AddPointerRegion(layout.State, layout.Root, layout.R(x, y, w, h),
				new PhonePointerAction(PhonePointerActionKind.SelectDeployment, type, i),
				() => NativeAvailable(type) && FireSupportAuthorizations.Get(type) > 0);
		}

		var chosen = entries[selected];
		NativeButton(layout, "Cancel", 32, footerY, 155, 60, new PhonePointerAction(PhonePointerActionKind.Close));
		if (wrist) NativeText(layout, "", 18, NativeMuted, 211, footerY, 407, 60, live: NativeInputHint);
		NativeButton(layout, "", right - 284, footerY, 284, 60,
			new PhonePointerAction(PhonePointerActionKind.DeploySelected, chosen, selected), true,
			() => NativeAvailable(chosen) && FireSupportAuthorizations.Get(chosen) > 0 &&
				(FireSupportController.Instance == null || FireSupportController.Instance.IsSupportAvailable()),
			() => NativeAvailable(chosen) ? "Deploy   [Enter]" : "LOCKED");
	}

	private void BuildDeployBootScreen()
	{
		var layout = NativeScreen("TerraGroup Deploy Boot Screen", TerraGroupPhoneState.DeployBoot, out _deployBootGroup);
		NativeGlyph(layout, "tsc", 382, 213, 260, 100, NativeAccent);
		NativeText(layout, "Connecting", 21, NativeMuted, 0, 362, 1024, 38, false, TextAnchor.MiddleCenter);
	}

	private void BuildPhoneRadarScreen(bool wrist)
	{
		var layout = NativeScreen("Uplink UAV", TerraGroupPhoneState.UavRadarLive, out _uavRadarGroup, portrait: !wrist);
		NativeChrome(layout, !wrist, HasNavigation ? "" : "UAV recon", wallet: false);
		if (HasNavigation) Navigation(layout);
		_uavRadarStatusText = NativeText(layout, "ACTIVE", 23, NativeSignal,
			wrist ? 718 : 270, wrist ? 0 : 82, 274, wrist ? 74 : 54, true, TextAnchor.MiddleRight);

		const float size = PhoneMenuLayout.RadarSize;
		var square = wrist ? layout.R(32, 100, size, size) : layout.R(32, 146, 512, 512);
		BuildRadarPlot(layout.Root, square, square.width / RadarHudPlotSize,
			NativePanel, NativeLine, NativeSignal, NativeMuted);
		if (wrist) NativeBrackets(layout, 32, 100, size, size);
		else NativeBrackets(layout, 32, 146, 512, 512);

		// Place the same live values alongside the plot on the wrist, below it on the handset.
		float x = wrist ? 524 : 32;
		float width = wrist ? 468 : 512;
		float scanY = wrist ? 386 : 829;
		if (wrist)
		{
			NativeText(layout, "TIME LEFT", 20, NativeMuted, x, 103, width, 35, true);
			_uavRadarRemainingText = NativeText(layout, "--:--", 74, NativeInk, x - 4, 139, 464, 90, true);
			AddLine(layout.Root, layout.R(x, 242, width, 2), NativeLine);
		}
		else
		{
			NativeText(layout, "TIME LEFT", 18, NativeMuted, x, 698, 168, 32, true);
			_uavRadarRemainingText = NativeText(layout, "--:--", 37, NativeInk, x, 732, 168, 57, true);
		}
		float row = wrist ? 266 : 698;
		float valueWidth = wrist ? 225 : 158;
		float rangeX = wrist ? x : 215;
		float contactsX = wrist ? 762 : 389;
		NativeText(layout, "RANGE", 18, NativeMuted, rangeX, row, valueWidth, 32, true);
		NativeText(layout, "CONTACTS", 18, NativeMuted, contactsX, row, valueWidth, 32, true);
		_uavRadarRangeText = NativeText(layout, "--- M", 37, NativeInk, rangeX, row + 34, valueWidth, 57, true);
		_uavRadarContactsText = NativeText(layout, "0", 37, NativeAccent, contactsX, row + 34, valueWidth, 57, true);
		_uavRadarNextScanText = NativeText(layout, "NEXT SWEEP --.-s", 20, NativeMuted, x, scanY, width, 34, true);
		NativeRectangle(layout.Root, layout.R(x, scanY + 48, width, 7), NativeLine);
		_uavRadarScanProgressImage = NativeRectangle(layout.Root, layout.R(x, scanY + 48, width, 7),
			NativeSignal).GetComponent<Image>();
		_uavRadarScanProgressImage.type = Image.Type.Filled;
		_uavRadarScanProgressImage.fillMethod = Image.FillMethod.Horizontal;
		_uavRadarScanProgressImage.fillOrigin = 0;
		_uavRadarScanProgressImage.fillAmount = 0f;
		if (HasNavigation)
		{
			NativeButton(layout, "Back", x, scanY + 103, 152, 60, new PhonePointerAction(PhonePointerActionKind.Back));
			NativeText(layout, "", 19, NativeMuted, x + 166, scanY + 103, width - 166, 60, false, TextAnchor.MiddleRight,
				() => UavReconOverlay.IsReconActive ? "Live scan" : "Deploy a UAV to start");
		}
		else NativeText(layout, "Release to close", 23, NativeMuted, x, scanY + 103, width, 60);
		_uavRadarNextTextRefreshAt = 0f;
	}
}
