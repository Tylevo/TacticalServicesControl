using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public sealed partial class UavPhoneScreenRenderer
{
	// A screen can be rebuilt during a purchase. Keep its colors and layout
	// fixed until the device is put away, including while a pointer is down.
	private UplinkColors _colors = UplinkColors.For(UplinkScreenStyle.Graphite);
	private bool _monochrome;
	private static Color Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f);
	private static Color Tone(int hex) => Rgb((hex >> 16) & 255, (hex >> 8) & 255, hex & 255);
	private Color NativeInk => Tone(_colors.Ink);
	private Color NativeMuted => Tone(_colors.Muted);
	private Color NativeAccent => Tone(_colors.Accent);
	private Color NativeSignal => Tone(_colors.Signal);
	private Color NativePanel => Tone(_colors.Panel);
	private Color NativeLine => Tone(_colors.Divider);
	private Color NativeDark => Tone(_colors.Background);
	private Color NativeSelected => Tone(_colors.Selection);
	private readonly Dictionary<TerraGroupPhoneState, List<Action>> _nativeBindings = new();
	private RectTransform _nativeSwipeArrow;
	private CanvasGroup _nativeSwipeVisual;
	private RectTransform _nativeSwipeFill;
	private NativeLayout _nativeSwipeLayout;
	private RectTransform _nativePendingMarker;
	private NativeLayout _nativePendingLayout;
	private float _nativeNextRefreshAt;

	// A shared design grid is fitted to both dimensions, rather than assuming a
	// particular mesh aspect ratio. Hit rectangles use these exact same transforms.
	private readonly struct NativeLayout
	{
		internal readonly RectTransform Root;
		internal readonly TerraGroupPhoneState State;
		internal readonly float Scale;
		private readonly Vector2 _offset;
		internal NativeLayout(RectTransform root, TerraGroupPhoneState state, bool portrait)
		{
			Root = root;
			State = state;
			Vector2 basis = portrait ? new Vector2(576f, 1024f) : new Vector2(1024f, 576f);
			Scale = Mathf.Min(root.sizeDelta.x / basis.x, root.sizeDelta.y / basis.y);
			_offset = (root.sizeDelta - basis * Scale) * 0.5f;
		}
		internal Rect R(float x, float y, float width, float height) =>
			new(_offset.x + x * Scale, _offset.y + y * Scale, width * Scale, height * Scale);
		internal int F(int size) => Mathf.Max(8, Mathf.RoundToInt(size * Scale));
	}

	private NativeLayout NativeScreen(string name, TerraGroupPhoneState state, out CanvasGroup group, bool portrait = false)
	{
		RectTransform root = CreateScreenRoot(name, portrait);
		root.GetComponent<Image>().color = NativeDark;
		group = root.gameObject.AddComponent<CanvasGroup>();
		_nativeBindings[state] = new List<Action>();
		RegisterPointerRoot(state, root, portrait);
		return new NativeLayout(root, state, portrait);
	}

	private Text NativeText(NativeLayout layout, string value, int size, Color color,
		float x, float y, float width, float height, bool bold = false,
		TextAnchor alignment = TextAnchor.MiddleLeft, Func<string> live = null)
	{
		Text text = AddText(layout.Root, value, layout.F(size), bold ? FontStyle.Bold : FontStyle.Normal,
			color, layout.R(x, y, width, height), alignment);
		if (live != null)
		{
			Action update = () => { if (text != null) SetTextIfChanged(text, live()); };
			_nativeBindings[layout.State].Add(update);
			update();
		}
		// Fit long service names, barter prices and custom shortcut names
		// without hiding the last line on a narrow screen.
		text.resizeTextForBestFit = true;
		text.resizeTextMinSize = layout.F(Math.Min(size, Math.Max(13, size * 2 / 3)));
		text.resizeTextMaxSize = layout.F(size);
		return text;
	}

	private RectTransform NativeBox(NativeLayout layout, float x, float y, float width, float height,
		Color? fill = null, Color? border = null)
	{
		RectTransform box = NativeRectangle(layout.Root, layout.R(x, y, width, height), fill ?? NativePanel);
		Color edge = border ?? NativeLine;
		float thickness = Mathf.Max(1f, 2f * layout.Scale);
		AddLine(box, new Rect(0, 0, box.sizeDelta.x, thickness), edge);
		AddLine(box, new Rect(0, box.sizeDelta.y - thickness, box.sizeDelta.x, thickness), edge);
		AddLine(box, new Rect(0, 0, thickness, box.sizeDelta.y), edge);
		AddLine(box, new Rect(box.sizeDelta.x - thickness, 0, thickness, box.sizeDelta.y), edge);
		return box;
	}

	private static RectTransform NativeRectangle(RectTransform parent, Rect rect, Color color)
	{
		GameObject node = new("Native phone panel");
		node.layer = RenderLayer;
		node.transform.SetParent(parent, false);
		RectTransform transform = node.AddComponent<RectTransform>();
		transform.anchorMin = transform.anchorMax = transform.pivot = new Vector2(0f, 1f);
		transform.anchoredPosition = new Vector2(rect.x, -rect.y);
		transform.sizeDelta = new Vector2(rect.width, rect.height);
		Image image = node.AddComponent<Image>();
		image.sprite = WhiteSprite;
		image.color = color;
		image.raycastTarget = false;
		return transform;
	}

	private static Image NativeArt(NativeLayout layout, Sprite sprite, float x, float y, float w, float h,
		Color tint, bool preserve = true)
	{
		if (sprite == null) return null;
		var image = NativeRectangle(layout.Root, layout.R(x, y, w, h), tint).GetComponent<Image>();
		image.sprite = sprite;
		image.preserveAspect = preserve;
		return image;
	}

	private static Image NativeGlyph(NativeLayout layout, string key, float x, float y, float w, float h, Color tint)
		=> NativeArt(layout, LoadOverlaySprite($"{ClientContent.UiPrefix}{key}.png"), x, y, w, h, tint, false);

	private void NativeIcon(NativeLayout layout, string key, float x, float y, float size, bool amber = false)
		=> NativeGlyph(layout, key, x, y, size, size, amber ? NativeAccent : NativeInk);

	private void NativeBrackets(NativeLayout layout, float x, float y, float w, float h)
	{
		Color ink = NativeSignal;
		for (int i = 0; i < 4; i++)
		{
			bool right = (i & 1) != 0, bottom = i >= 2;
			AddLine(layout.Root, layout.R(right ? x+w-18 : x, bottom ? y+h-2 : y, 18, 2), ink);
			AddLine(layout.Root, layout.R(right ? x+w-2 : x, bottom ? y+h-18 : y, 2, 18), ink);
		}
	}

	private void NativeVehicle(NativeLayout layout, ESupportType type, float x, float y, float w, float h, Color? ink = null)
	{
		string asset = type switch
		{
			ESupportType.Extract or ESupportType.PriorityExfil or ESupportType.Escort => "uh60-detail",
			ESupportType.Fulton => "fulton-detail",
			ESupportType.Strafe or ESupportType.DoubleStrafe => "flight",
			_ => null
		};
		var sprite = asset == null ? null : LoadOverlaySprite($"{ClientContent.UiPrefix}{asset}.png");
		if (sprite != null)
			NativeArt(layout, sprite, x, y, w, h, Color.white);
		else
			NativeGlyph(layout, NativeServiceIcon(type), x + (w - h) / 2, y, h, h, ink ?? NativeAccent);
	}

	private void NativeButton(NativeLayout layout, string label, float x, float y, float width, float height,
		PhonePointerAction action, bool primary = false, Func<bool> enabled = null, Func<string> live = null)
	{
		bool back = !primary && action.Kind is PhonePointerActionKind.Back or PhonePointerActionKind.Close;
		bool reverse = primary && _monochrome && layout.State == TerraGroupPhoneState.ServiceCategory;
		Color face = reverse ? NativeDark : NativeAccent;
		Color ink = reverse ? NativeInk : NativeDark;
		Image fill = NativeRectangle(layout.Root, layout.R(x, y, width, height),
			primary ? face : Color.clear).GetComponent<Image>();
		bool arrow = primary && live == null && width >= 200;
		if (back) NativeGlyph(layout, "back", x + 8, y + (height - 30) / 2, 30, 30, NativeInk);
		Text text = NativeText(layout, label, arrow ? 24 : 22, primary ? ink : NativeInk,
			x + (back ? 54 : arrow ? 28 : 10), y + 4, width - (back ? 56 : arrow ? 104 : 20), height - 8, true,
			arrow || back ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, live);
		Image nextIcon = arrow ? NativeGlyph(layout, "next", x + width - 65, y + (height - 34) / 2, 34, 34, ink) : null;
		if (enabled != null)
		{
			void Refresh()
			{
				bool available = enabled();
				fill.color = available && primary ? face : NativePanel;
				text.color = available ? (primary ? ink : NativeInk) : NativeMuted;
				if (nextIcon != null) nextIcon.color = text.color;
			}
			_nativeBindings[layout.State].Add(Refresh);
			Refresh();
		}
		AddPointerRegion(layout.State, layout.Root, layout.R(x, y, width, height), action, enabled);
	}

	private void NativeNav(NativeLayout layout, string title, Color ink, float x, float width, float height)
	{
		var label = NativeText(layout, title.ToUpperInvariant(), 27, ink, x, 0, width, height, true);
		if (label is UplinkText phone) phone.SetFace(UplinkFace.Navigation, .032f);
	}

	private void NativeChrome(NativeLayout layout, bool portrait = false, string section = "Uplink",
		bool wallet = true)
	{
		float width = portrait ? 576 : 1024;
		NativeGlyph(layout, "tsc", 28, 17, 104, 40, NativeAccent);
		AddLine(layout.Root, layout.R(32, 73, width - 64, 1), NativeLine);
		if (!string.IsNullOrEmpty(section)) NativeNav(layout, section, NativeInk, 166, portrait ? 256 : 405, 74);
		if (portrait)
			NativeText(layout, "", 21, NativeMuted, 439, 0, 105, 74, true, TextAnchor.MiddleRight,
				() => DateTime.Now.ToString("HH:mm"));
		else if (wallet)
			NativeWallet(layout, 992, 37);
	}

	private void NativeWallet(NativeLayout layout, float right, float mid)
	{
		NativeGlyph(layout, "wallet", right - 206, mid - 16, 31, 31, NativeMuted);
		NativeText(layout, "", 24, NativeInk, right - 167, mid - 32, 167, 64, true,
			TextAnchor.MiddleRight, NativeBalance);
	}

	private string NativeMoney(int amount) => FormatCurrency(amount, FireSupportPayment.GetActivePaymentCurrency(_context.SupportType));
	private string NativeBalance() => NativeMoney(FireSupportPayment.GetEffectiveBalance(_context.SupportType));
	private static string NativeSelectorHint()
	{
		string cursor = NativeInputHint();
		return string.IsNullOrEmpty(cursor) ? "Up / Down for pages" : cursor;
	}

	private static string NativeInputHint()
	{
		if (!(PluginSettings.PhoneMouseEnabled?.Value ?? true)) return "";
		KeyCode key = PluginSettings.PhoneMouseModifier?.Value ?? KeyCode.None;
		string label = key == KeyCode.LeftAlt || key == KeyCode.RightAlt ? "ALT" : key.ToString().ToUpperInvariant();
		return key == KeyCode.None ? "Right-click to go back" : $"Hold {label} for cursor";
	}
	private static string NativePrice(ESupportType type) => FormatCurrency(FireSupportPayment.GetActiveCost(type), FireSupportPayment.GetActivePaymentCurrency(type));
	private static string NativeServiceIcon(ESupportType type) => type switch
	{
		ESupportType.Extract => "extraction",
		ESupportType.PriorityExfil => "priority_exfil",
		ESupportType.Strafe => "a10_strafe",
		ESupportType.DoubleStrafe => "double_pass",
		ESupportType.FocusedSweep => "focused_sweep",
		ESupportType.Mortar => "mortar_strike",
		ESupportType.Escort => "helicopter_escort",
		ESupportType.Fulton => "fulton",
		_ => "uav_recon"
	};
	private static bool NativeAvailable(ESupportType type) => FireSupportServiceAvailability.IsServiceEnabled(type);
	private static string NativeHeld(ESupportType type) => $"{FireSupportAuthorizations.Get(type)} held";
	private static string ReconDetails(ESupportType type)
	{
		int seconds = UavReconSettings.GetDurationSeconds(type);
		string time = seconds % 60 == 0 ? $"{seconds / 60} min" : $"{seconds / 60}:{seconds % 60:00}";
		return $"{time}   /   {UavReconSettings.GetRangeMeters(type):0.#} m radius   /   {UavReconSettings.GetScanInterval(type):0.##} s refresh";
	}

	private string NativeParameters() => _context.SupportType switch
	{
		ESupportType.Uav or ESupportType.FocusedSweep =>
			ReconDetails(_context.SupportType),
		ESupportType.Strafe => "ONE AUTOCANNON PASS",
		ESupportType.DoubleStrafe => "TWO AUTOCANNON PASSES",
		ESupportType.PriorityExfil => "CARGO PICKUP ONLY",
		ESupportType.Mortar => "INDIRECT FIRE ON MARKED POINT",
		ESupportType.Escort => "EXTRACTION / HH-60 DOOR GUN COVER",
		ESupportType.Fulton => "BALLOON LINE  /  SKYHOOK TOW  /  4 RIDERS",
		_ => "HELICOPTER EXTRACTION"
	};
	private static string NativeRestriction(ESupportType type)
	{
		string reason = FireSupportServiceAvailability.GetLocalRestrictionReason(type);
		if (!string.IsNullOrEmpty(reason)) return reason;
		// This PC has Mortar, so the switch or the raid host blocks the service.
		return type switch
		{
			ESupportType.Mortar => "Mortar strike is off in the TSC settings, or the raid host has no Mortar Strikes or Mortar Fika addon.",
			ESupportType.Escort => "Covered extraction is off in the TSC settings.",
			_ => "Disabled by service settings"
		};
	}
	private string NativePurchaseNote() => !NativeAvailable(_context.SupportType)
		? NativeRestriction(_context.SupportType)
		: _context.SupportType == ESupportType.PriorityExfil
			? "Includes dispatch and sending your items home. No extra charge when loading cargo."
			: _context.SupportType == ESupportType.Fulton
				? "Spent when the aircraft catches your line. Refunded if the pickup misses or is cancelled."
				: HasNavigation && PhonePurchaseDeploymentTransition.UsesPrepaidAuthorization(FireSupportPayment.GetActivePaymentMode())
					? "Both options charge the price shown. Save to use this service later."
					: "Adds one authorization.";
	private bool NativeCanConfirm() => NativeAvailable(_context.SupportType) && FireSupportPayment.CanAfford(_context.SupportType);
	private string NativeConfirmLabel()
	{
		if (!NativeAvailable(_context.SupportType)) return "SERVICE LOCKED";
		if (FireSupportPayment.GetEffectiveBalance(_context.SupportType) < 0 && FireSupportPayment.GetActiveCost(_context.SupportType) > 0) return "BALANCE SYNCING";
		return NativeCanConfirm() ? "CONFIRM PURCHASE" : "INSUFFICIENT FUNDS";
	}

	private static string ShortService(ESupportType type) => type switch
	{
		ESupportType.Extract => "Heli pickup",
		ESupportType.PriorityExfil => "Cargo transfer",
		ESupportType.Escort => "Covered pickup",
		ESupportType.Fulton => "Fulton Skyhook",
		ESupportType.Strafe => "A-10",
		ESupportType.DoubleStrafe => "Double pass",
		ESupportType.Mortar => "Mortar",
		ESupportType.Uav => "UAV recon",
		_ => "Focused sweep"
	};

	private static string ShortDetail(ESupportType type) => type switch
	{
		ESupportType.Extract => "Helicopter extraction",
		ESupportType.PriorityExfil => "Send items home and stay in raid",
		ESupportType.Escort => "Helicopter pickup with escort coverage",
		ESupportType.Fulton => "Balloon pickup under open sky",
		ESupportType.Strafe => "One pass",
		ESupportType.DoubleStrafe => "Two passes",
		ESupportType.Mortar => "Indirect support",
		ESupportType.Uav => "Area reconnaissance",
		_ => "Smaller area with faster updates"
	};

	private static readonly string[] FamilyNames = { "Extraction", "Fire support", "Recon" };
	private static string DisplayModel(ESupportType type) => type switch
	{
		ESupportType.Extract or ESupportType.PriorityExfil or ESupportType.Escort => "UH-60",
		ESupportType.Fulton => "Fulton",
		ESupportType.Strafe or ESupportType.DoubleStrafe => "A-10",
		ESupportType.Mortar => "Mortar",
		ESupportType.Uav => "UAV",
		_ => "Focused sweep"
	};

	private void Navigation(NativeLayout layout, bool light = false)
	{
		float left = light ? 418 : 209;
		void Tab(string title, int index, TerraGroupPhoneState page, PhonePointerActionKind action)
		{
			float x = left + 166 * index;
			bool current = layout.State == page;
			Color color = current ? (light ? NativeDark : NativeAccent) : (light ? Rgb(85, 89, 95) : NativeMuted);
			NativeNav(layout, title, color, x, 137, 74);
			if (current) AddLine(layout.Root, layout.R(x, 70, index == 0 ? 46 : index == 1 ? 82 : 74, 4), color);
			else AddPointerRegion(layout.State, layout.Root, layout.R(x - 12, 0, 152, 74), new PhonePointerAction(action));
		}
		Tab("Buy", 0, TerraGroupPhoneState.ServiceCategory, PhonePointerActionKind.BuyTab);
		Tab("Deploy", 1, TerraGroupPhoneState.DeploySelect, PhonePointerActionKind.DeployTab);
		Tab("Radar", 2, TerraGroupPhoneState.UavRadarLive, PhonePointerActionKind.RadarTab);
	}

	private void BuildServiceCategoryScreen()
	{
		NativeLayout layout = NativeScreen("Uplink selector", TerraGroupPhoneState.ServiceCategory, out _serviceCategoryGroup);
		var current = _context.SupportType;
		var types = PhoneServiceMenu.Rows(current, Integration.FultonBridge.IsInstalled);
		bool mono = _monochrome;
		Color ink = mono ? NativeDark : NativeInk;
		Color faint = mono ? Rgb(82, 87, 90) : NativeMuted;
		if (mono)
		{
			NativeGlyph(layout, "silver", 378, 0, 646, 576, Color.white);
			NativeText(layout, "", 24, NativeInk, 148, 12, 203, 60, true, TextAnchor.MiddleRight, NativeBalance);
			AddLine(layout.Root, layout.R(28, 85, 322, 1), NativeLine);
			AddLine(layout.Root, layout.R(28, 491, 322, 1), NativeLine);
			NativeGlyph(layout, "tick", 415, 410, 19, 19, ink);
			NativeGlyph(layout, "tick", 963, 410, 19, 19, ink);
		}
		else
		{
			NativeGlyph(layout, _colors.Backdrop, 0, 0, 1024, 576, Color.white);
			NativeWallet(layout, 992, 42);
			AddLine(layout.Root, layout.R(32, 484, 960, 1), NativeLine);
		}
		NativeGlyph(layout, "tsc", 27, 22, 104, 40, NativeAccent);
		AddLine(layout.Root, layout.R(mono ? 418 : 32, 73, mono ? 565 : 960, 1), mono ? Rgb(175, 180, 184) : NativeLine);
		Navigation(layout, mono);
		float start = mono ? 418 : 36;
		for (int i = 0; i < PhoneServiceMenu.Tabs.Count; i++)
		{
			var family = PhoneServiceMenu.Tabs[i];
			bool active = FireSupportDeploymentSelection.GetServiceFamily(current) == family;
			float x = start + i * 171;
			Color tint = active ? (mono ? ink : NativeAccent) : faint;
			var label = NativeText(layout, FamilyNames[i].ToUpperInvariant(), 21, tint, x, 86, 158, 48, true);
			if (label is UplinkText text) text.SetFace(UplinkFace.Navigation, .032f);
			if (active) AddLine(layout.Root, layout.R(x, 131, i == 2 ? 57 : 108, 2), tint);
			AddPointerRegion(layout.State, layout.Root, layout.R(x - 6, 80, 169, 58),
				new PhonePointerAction(PhonePointerActionKind.OpenCategory, family));
		}

		NativeText(layout, DisplayModel(current), current == ESupportType.FocusedSweep ? 40 : 59, ink,
			start - 2, 143, mono ? 424 : 480, 66, true);
		if (current is ESupportType.Uav or ESupportType.FocusedSweep)
			NativeText(layout, "", 22, ink, start, 207, 520, 39, live: () => ReconDetails(current));
		else
			NativeText(layout, ShortDetail(current), 23, ink, start, 207, 520, 39);
		NativeVehicle(layout, current, mono ? 397 : 4, 247, mono ? 615 : 555, 166, ink);

		if (NativeAvailable(current))
		{
			NativeGlyph(layout, "stock", mono ? 852 : 36, mono ? 161 : 426, 30, 30, mono ? ink : NativeSignal);
			NativeText(layout, "", 22, mono ? ink : NativeSignal, mono ? 895 : 77, mono ? 153 : 417, mono ? 100 : 230, 46, true,
				live: () => NativeHeld(current));
		}
		else
		{
			float y = mono ? 412 : 410;
			NativeRectangle(layout.Root, layout.R(start - 6, y, 505, 65), mono ? Rgb(221, 224, 226) : NativeDark);
			NativeText(layout, "", 18, mono ? ink : NativeAccent, start, y, 495, 65, true,
				live: () => NativeRestriction(current));
		}

		for (int i = 0; i < types.Count; i++)
		{
			var type = types[i];
			bool selected = type == current;
			float y = (mono ? 95 : 101) + (i + (4 - types.Count) * .5f) * (mono ? 96 : 94);
			float mid = y + (mono ? 48 : 45);
			float x = mono ? 0 : 601 - Mathf.Pow((mid - 287) / 148, 2f) * 24;
			var tint = selected ? NativeAccent : NativeMuted;
			if (selected)
			{
				if (mono)
				{
					NativeRectangle(layout.Root, layout.R(0, y, 378, 96), NativeSelected);
					NativeRectangle(layout.Root, layout.R(0, y, 5, 96), NativeInk);
					NativeGlyph(layout, "chevron", 330, y + 35, 21, 26, NativeInk);
				}
				else
				{
					NativeGlyph(layout, "selection", x - 45, y, 1069 - x, 91, NativeSelected);
					NativeGlyph(layout, "edge", x - 45, y, 1069 - x, 91, NativeAccent);
				}
			}
			else if (!mono && i + 1 < types.Count && types[i + 1] != current)
				AddLine(layout.Root, layout.R(727, y + 92, 263, 1), NativeLine);
			NativeText(layout, (i + 1).ToString(mono ? "0" : "00"), 17, tint,
				x + (mono ? 17 : -5), mid - 25, 35, 50, !mono, TextAnchor.MiddleCenter);
			NativeGlyph(layout, NativeServiceIcon(type), x + (mono ? 59 : 47), mid - 29, 58, 58,
				selected ? NativeAccent : (mono ? NativeMuted : NativeInk));
			float left = x + (mono ? 138 : 126);
			float width = mono ? 188 : 255;
			NativeText(layout, ShortService(type), 24, NativeInk, left, mid - 38, width, 40, true);
			NativeText(layout, "", 20, tint, left, mid + 2, width, 34, live:
				() => NativeAvailable(type) ? NativePrice(type) : "Locked");
			float hitLeft = mono ? 0 : x - 27;
			AddPointerRegion(layout.State, layout.Root, layout.R(hitLeft, y, mono ? 378 : 1024 - hitLeft, mono ? 96 : 91),
				new PhonePointerAction(PhonePointerActionKind.SelectService, type));
		}

		NativeButton(layout, "Close", 21, 502, 133, 62, new PhonePointerAction(PhonePointerActionKind.Close));
		NativeText(layout, "", 17, NativeMuted, mono ? 163 : 212, 502, mono ? 190 : 255, 62, false,
			mono ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, NativeSelectorHint);
		NativeText(layout, "", mono ? 32 : 28, ink, mono ? 418 : 478, mono ? 478 : 493, 236, mono ? 72 : 76,
			true, mono ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, () => NativePrice(current));
		NativeButton(layout, "Review", mono ? 709 : 748, mono ? 478 : 502, mono ? 275 : 244, mono ? 72 : 58,
			new PhonePointerAction(PhonePointerActionKind.ReviewService, current), true, () => NativeAvailable(current));
	}

	private void NativeCell(NativeLayout layout, float x, float y, float w, float h, bool selected)
	{
		if (selected) NativeBox(layout, x, y, w, h, NativeSelected, NativeAccent);
		else NativeRectangle(layout.Root, layout.R(x, y, w, h), NativePanel);
	}

	private void BuildRequestScreen() => _requestGroup = BuildNativeReview(TerraGroupPhoneState.ServiceReview);
	private void BuildRotateToConfirmScreen() => _rotateGroup = BuildNativeReview(TerraGroupPhoneState.RotateToConfirm);

	private CanvasGroup BuildNativeReview(TerraGroupPhoneState state)
	{
		NativeLayout layout = NativeScreen($"Native phone {state}", state, out CanvasGroup group);
		NativeChrome(layout, section: "Confirm purchase");
		var type = _context.SupportType;
		NativeRectangle(layout.Root, layout.R(0, 74, 1024, 245), NativePanel);
		NativeBrackets(layout, 32, 116, 416, 161);
		NativeVehicle(layout, type, 14, 117, 446, 159);
		NativeText(layout, GetServiceTitle(type), 32, NativeInk, 481, 99, 511, 57, true);
		NativeText(layout, "", 19, NativeMuted, 482, 164, 504, 55, live: NativeParameters);
		NativeText(layout, "", 22, NativeSignal, 482, 234, 504, 44, true, live: () => NativeHeld(type));
		NativeText(layout, type == ESupportType.PriorityExfil ? "DISPATCH COST" : "COST", 17, NativeMuted,
			32, 348, 363, 28, true);
		NativeText(layout, "", 41, NativeAccent, 32, 378, 375, 63, true, live: () => NativePrice(type));
		NativeText(layout, "", 21, NativeInk, 431, 342, 561, 102, live: NativePurchaseNote);
		AddLine(layout.Root, layout.R(32, 465, 960, 2), NativeLine);
		NativeButton(layout, "Back", 32, 493, 143, 60, new PhonePointerAction(PhonePointerActionKind.Back));
		if (HasNavigation && PhonePurchaseDeploymentTransition.UsesPrepaidAuthorization(FireSupportPayment.GetActivePaymentMode()))
		{
			bool deployDefault = PluginSettings.PhoneAutoDeployAfterPurchase?.Value == true;
			bool Ready() => NativeCanConfirm() && FireSupportController.Instance?.IsSupportAvailable() == true;
			NativeText(layout, "", 17, NativeMuted, 185, 493, 214, 60, live: () =>
				NativeCanConfirm() ? (deployDefault ? "Enter to deploy" : "Enter to save") : NativeConfirmLabel());
			NativeBox(layout, 412, 493, 265, 60);
			NativeButton(layout, "Save for later", 412, 493, 265, 60,
				new PhonePointerAction(PhonePointerActionKind.ConfirmPurchase, type), false, NativeCanConfirm);
			NativeButton(layout, "", 700, 493, 292, 60,
				new PhonePointerAction(PhonePointerActionKind.BuyAndDeploy, type), true, Ready,
				() => FireSupportController.Instance?.IsSupportAvailable() == true ? "Deploy now" : "Station busy");
		}
		else
		{
			NativeButton(layout, "", 658, 493, 334, 60, new PhonePointerAction(PhonePointerActionKind.ConfirmPurchase, type),
				true, NativeCanConfirm, NativeConfirmLabel);
		}
		return group;
	}

	private NativeLayout NativePortraitInvoice(TerraGroupPhoneState state, string title, string subtitle,
		string icon, Color accent, out CanvasGroup group, bool showWallet = true)
	{
		NativeLayout layout = NativeScreen($"Native phone {state}", state, out group, true);
		NativeChrome(layout, true);
		NativeText(layout, title, 32, NativeInk, 32, 112, 512, 56, true, TextAnchor.MiddleCenter);
		NativeText(layout, subtitle, 17, accent, 40, 173, 496, 36, true, TextAnchor.MiddleCenter);
		NativeGlyph(layout, icon, 223, 225, 130, 130, accent);
		NativeText(layout, GetServiceTitle(_context.SupportType), 27, NativeInk, 42, 373, 492, 68, true, TextAnchor.MiddleCenter);
		NativeText(layout, _context.SupportType == ESupportType.PriorityExfil ? "DISPATCH AUTHORIZATION" : "AUTHORIZATION COST", 14, NativeMuted, 42, 457, 492, 27, true, TextAnchor.MiddleCenter);
		NativeText(layout, "", 42, NativeAccent, 42, 491, 492, 60, true, TextAnchor.MiddleCenter, () => NativePrice(_context.SupportType));
		if (showWallet)
		{
			NativeBox(layout, 42, 581, 492, 95);
			NativeText(layout, "", 13, NativeMuted, 60, 592, 456, 26, true, live: () => FireSupportPayment.GetEffectiveBalanceLabel(_context.SupportType).ToUpperInvariant());
			NativeText(layout, "", 24, NativeInk, 60, 624, 296, 35, true, live: NativeBalance);
			NativeText(layout, "", 14, NativeSignal, 358, 624, 158, 35, true, TextAnchor.MiddleRight, () => NativeHeld(_context.SupportType));
		}
		return layout;
	}

	private void BuildConfirmPaymentPortraitScreen()
	{
		// Reserve the lower half for the hand's swipe. The review screen already
		// shows the wallet; keep the service and cost clear above the moving arrow.
		NativeLayout layout = NativePortraitInvoice(TerraGroupPhoneState.ConfirmPaymentPortrait, "CONFIRMING PURCHASE", "SECURE AUTHORIZATION", NativeServiceIcon(_context.SupportType), NativeAccent, out _confirmPaymentGroup, showWallet: false);
		NativeBox(layout, 42, 568, 492, 356);
		_nativeSwipeLayout = layout;
		RectTransform visual = NativeRectangle(layout.Root, layout.R(0, 0, 576, 1024), Color.clear);
		_nativeSwipeVisual = visual.gameObject.AddComponent<CanvasGroup>();
		_nativeSwipeVisual.alpha = 0;
		_nativeSwipeVisual.blocksRaycasts = false;
		_nativeSwipeVisual.interactable = false;
		_nativeSwipeArrow = NativeRectangle(visual, new Rect(0, 0, 72 * layout.Scale, 108 * layout.Scale), NativeAccent);
		Image arrow = _nativeSwipeArrow.GetComponent<Image>();
		arrow.sprite = LoadOverlaySprite(SwipeArrowRelativePath);
		arrow.preserveAspect = true;
		if (arrow.sprite == null)
		{
			arrow.color = Color.clear;
			AddText(_nativeSwipeArrow, "↑", layout.F(72), FontStyle.Bold, NativeAccent,
				new Rect(0, 0, 72 * layout.Scale, 108 * layout.Scale), TextAnchor.MiddleCenter);
		}
		_nativeSwipeFill = NativeRectangle(visual, new Rect(64 * layout.Scale, 920 * layout.Scale, 0, 4 * layout.Scale), NativeAccent);
		SetNativeSwipeProgress(0f);
		NativeText(layout, "", 14, NativeMuted, 42, 957, 492, 42, false, TextAnchor.MiddleCenter, NativePurchaseNote);
	}

	private void BuildAuthorizingScreen()
	{
		if (UseWristPurchaseLayout)
		{
			BuildWristPurchaseStatus(TerraGroupPhoneState.Authorizing, "AUTHORIZING", "lock", NativeAccent, out _authorizingGroup);
			return;
		}

		NativeLayout layout = NativePortraitInvoice(TerraGroupPhoneState.Authorizing, "AUTHORIZING", "AWAITING PAYMENT APPROVAL", "lock", NativeAccent, out _authorizingGroup);
		NativeBox(layout, 42, 718, 492, 181);
		NativeText(layout, "PROCESSING REQUEST", 21, NativeAccent, 62, 744, 452, 34, true, TextAnchor.MiddleCenter);
		NativeText(layout, "The service will be available once\nthe transaction is confirmed.", 19, NativeMuted, 62, 800, 452, 68, false, TextAnchor.MiddleCenter);
		NativeRectangle(layout.Root, layout.R(64, 920, 448, 4), NativeLine);
		_nativePendingLayout = layout;
		_nativePendingMarker = NativeRectangle(layout.Root, layout.R(64, 920, 112, 4), NativeAccent);
	}

	private void BuildAuthorizedScreen()
	{
		if (UseWristPurchaseLayout)
		{
			BuildWristPurchaseStatus(TerraGroupPhoneState.Authorized, "AUTHORIZED", "success", NativeSignal, out _authorizedGroup);
			return;
		}

		NativeLayout layout = NativePortraitInvoice(TerraGroupPhoneState.Authorized, "AUTHORIZED", "PURCHASE APPROVED", "success", NativeSignal, out _authorizedGroup);
		NativeBox(layout, 42, 718, 492, 181, border: NativeSignal);
		NativeText(layout, "READY TO DEPLOY", 24, NativeSignal, 62, 742, 452, 36, true, TextAnchor.MiddleCenter);
		NativeText(layout, "", 20, NativeInk, 62, 793, 452, 69, false, TextAnchor.MiddleCenter, () =>
			$"{FireSupportAuthorizations.Get(_context.SupportType)} authorization(s) held.\nDeploy from your Uplink menu.");
		NativeText(layout, "Payment confirmed. Closing secure terminal.", 16, NativeMuted, 42, 932, 492, 46, false, TextAnchor.MiddleCenter);
	}

	private void BuildDeniedScreen()
	{
		if (UseWristPurchaseLayout)
		{
			BuildWristPurchaseStatus(TerraGroupPhoneState.Denied, "REQUEST DENIED", "warning", NativeAccent, out _deniedGroup);
			return;
		}

		NativeLayout layout = NativePortraitInvoice(TerraGroupPhoneState.Denied, "REQUEST DENIED", "AUTHORIZATION UNAVAILABLE", "warning", NativeAccent, out _deniedGroup);
		NativeBox(layout, 42, 708, 492, 220, border: NativeAccent);
		_deniedReasonText = NativeText(layout, "", 22, NativeAccent, 62, 727, 452, 57, true, TextAnchor.MiddleCenter,
			() => FireSupportPayment.GetLastPurchaseDenialTitle(_context.SupportType));
		_deniedDetailText = NativeText(layout, "", 18, NativeMuted, 62, 797, 452, 108, false, TextAnchor.MiddleCenter,
			() => FireSupportPayment.GetLastPurchaseDenialDetail(_context.SupportType));
		NativeText(layout, "Review the result before trying again.", 16, NativeMuted, 42, 953, 492, 42, false, TextAnchor.MiddleCenter);
	}

	private void BuildWristPurchaseStatus(TerraGroupPhoneState state, string title, string icon, Color accent, out CanvasGroup group)
	{
		NativeLayout layout = NativeScreen($"Wrist Uplink {state}", state, out group);
		NativeChrome(layout);
		NativeRectangle(layout.Root, layout.R(0, 74, 1024, 306), NativePanel);
		NativeBrackets(layout, 62, 124, 206, 206);
		NativeGlyph(layout, icon, 93, 155, 144, 144, accent);
		NativeText(layout, title, 43, accent, 324, 130, 664, 69, true);
		NativeText(layout, GetServiceTitle(_context.SupportType), 28, NativeInk, 325, 204, 667, 52, true);
		NativeText(layout, "", 25, NativeInk, 325, 266, 667, 42, live: () => NativePrice(_context.SupportType));
		switch (state)
		{
			case TerraGroupPhoneState.Authorized:
				NativeText(layout, "READY TO DEPLOY", 24, NativeSignal, 62, 425, 591, 80, true);
				NativeText(layout, "", 24, NativeInk, 673, 425, 276, 80, true, TextAnchor.MiddleRight,
					() => NativeHeld(_context.SupportType));
				break;
			case TerraGroupPhoneState.Denied:
				_deniedReasonText = NativeText(layout, "", 23, NativeAccent, 62, 399, 900, 51, true,
					live: () => FireSupportPayment.GetLastPurchaseDenialTitle(_context.SupportType));
				_deniedDetailText = NativeText(layout, "", 20, NativeMuted, 62, 460, 900, 85,
					live: () => FireSupportPayment.GetLastPurchaseDenialDetail(_context.SupportType));
				break;
			default:
				NativeText(layout, "Awaiting payment approval", 23, NativeMuted, 62, 425, 898, 80);
				break;
		}
	}

	private void RefreshNativeState(TerraGroupPhoneState state)
	{
		if (_nativeBindings.TryGetValue(state, out List<Action> bindings))
			foreach (Action update in bindings) update();
		_nativeNextRefreshAt = Time.unscaledTime + 0.25f;
	}

	private void UpdateNativeScreen()
	{
		if (_shutdown || _radarHudMode) return;
		if (Time.unscaledTime >= _nativeNextRefreshAt) RefreshNativeState(_currentState);
		if (_currentState == TerraGroupPhoneState.Authorizing && _nativePendingMarker != null)
		{
			Rect rect = _nativePendingLayout.R(64 + Mathf.PingPong(Time.unscaledTime * 170f, 336f), 920, 112, 4);
			_nativePendingMarker.anchoredPosition = new Vector2(rect.x, -rect.y);
		}
		UpdatePointerVisual();
	}

	private void SetNativeSwipeProgress(float progress)
	{
		if (_nativeSwipeArrow == null || _nativeSwipeVisual == null) return;
		progress = Mathf.Clamp01(progress);
		_nativeSwipeVisual.alpha = ComputeSwipeArrowAlpha(progress);
		// Follow the controller's authored swipe progress, including animation-speed
		// changes. Local coordinates stay inside the lane at every render aspect.
		float y = Mathf.Lerp(806f, 614f, progress);
		_nativeSwipeArrow.anchoredPosition = new Vector2(252f * _nativeSwipeLayout.Scale, -y * _nativeSwipeLayout.Scale);
		_nativeSwipeFill.sizeDelta = new Vector2(448f * _nativeSwipeLayout.Scale * progress, 4f * _nativeSwipeLayout.Scale);
	}

	private void ResetNativeScreens()
	{
		ResetPhonePointer(clearRegions: true);
		_nativeBindings.Clear();
		_nativeSwipeArrow = null;
		_nativeSwipeVisual = null;
		_nativeSwipeFill = null;
		_nativePendingMarker = null;
		_deniedReasonText = null;
		_deniedDetailText = null;
	}
}
