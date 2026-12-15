using BepInEx.Configuration;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded;

internal enum UavRadarPalette
{
	SourceWhite,
	CyanRecon,
	MintGlass,
	WhiteDrone,
	SoftLime,
	IceBlue
}

internal enum UavRadarDisplayMode
{
	Phone = 0,
	HUD = 1
}

internal enum UavRadarHudPosition
{
	TopLeft = 0,
	TopRight = 1,
	BottomLeft = 2,
	BottomRight = 3
}

internal static class PluginSettings
{
	private sealed class ConfigurationManagerAttributes
	{
		public bool? Browsable;
		public string Category;
		public string DispName;
		public int Order;
		public bool? ReadOnly;
		public bool? HideDefaultButton;
	}

	// Group F12 controls independently of the section and key used in existing .cfg files.
	private static ConfigDescription PlayerOption(string category, string name, int order, string description,
		AcceptableValueBase range = null)
	{
		return new ConfigDescription(description, range,
			new ConfigurationManagerAttributes { Category = category, DispName = name, Order = order });
	}

	// Hide file-only entries without removing their saved values.
	private static ConfigDescription HiddenDescription(string description, AcceptableValueBase acceptableValues = null)
	{
		return new ConfigDescription(
			description,
			acceptableValues,
			new ConfigurationManagerAttributes { Browsable = false });
	}

	internal static ConfigEntry<bool> Enabled { get; private set; }
	internal static ConfigEntry<int> AmountOfStrafeRequests { get; private set; }
	internal static ConfigEntry<int> AmountOfExtractionRequests { get; private set; }
	internal static ConfigEntry<int> AmountOfUavRequests { get; private set; }
	internal static ConfigEntry<bool> UseServerConfigUrl { get; private set; }
	internal static ConfigEntry<string> ServerConfigUrl { get; private set; }
	internal static ConfigEntry<bool> RequireServerConfigInFika { get; private set; }
	internal static ConfigEntry<int> ServerConfigRefreshSeconds { get; private set; }
	internal static ConfigEntry<PaymentCurrency> PaymentCurrency { get; private set; }
	internal static ConfigEntry<int> StrafeRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> DoubleStrafeRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> ExtractionRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> PriorityExfilRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> UavRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> FocusedSweepRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> MortarRequestCostRoubles { get; private set; }
	internal static ConfigEntry<int> EscortRequestCostRoubles { get; private set; }
	internal static ConfigEntry<bool> EnablePriorityExfil { get; private set; }
	internal static ConfigEntry<bool> EnableDoublePass { get; private set; }
	internal static ConfigEntry<bool> EnableFocusedSweep { get; private set; }
	internal static ConfigEntry<bool> EnableMortar { get; private set; }
	internal static ConfigEntry<bool> EnableEscort { get; private set; }
	internal static ConfigEntry<bool> HoistPickup { get; private set; }
	internal static ConfigEntry<bool> HoistHarnessPose { get; private set; }
	internal static ConfigEntry<float> HoistLeanBack { get; private set; }
	internal static ConfigEntry<bool> HoistVersion2 { get; private set; }
	internal static ConfigEntry<bool> HoistDelivery { get; private set; }
	internal static ConfigEntry<bool> HoistGunHold { get; private set; }
	internal static ConfigEntry<float> HoistClipOnReach { get; private set; }
	internal static ConfigEntry<float> HoistClipOnGrab { get; private set; }
	internal static ConfigEntry<float> HoistClipOnPull { get; private set; }
	internal static ConfigEntry<float> HoistClipOnClip { get; private set; }
	internal static ConfigEntry<float> HoistClipOnSettle { get; private set; }
	internal static ConfigEntry<bool> RotorWash { get; private set; }
	internal static ConfigEntry<float> RotorWashStrength { get; private set; }
	internal static ConfigEntry<float> DoubleStrafeSecondPassDelay { get; private set; }
	internal static ConfigEntry<A10HeadlessFikaMode> A10FikaHeadlessMode { get; private set; }
	internal static ConfigEntry<float> A10HeadlessDamageOriginDistance { get; private set; }
	internal static ConfigEntry<float> A10HeadlessDamageOriginAltitude { get; private set; }
	internal static ConfigEntry<A10ProjectileOwnerMode> A10HeadlessProjectileOwnerMode { get; private set; }
	internal static ConfigEntry<bool> EnableA10HeadlessDirectDamageFallback { get; private set; }
	internal static ConfigEntry<bool> A10HeadlessAllowRequesterSelfDamage { get; private set; }
	internal static ConfigEntry<int> UavDurationSeconds { get; private set; }
	internal static ConfigEntry<float> UavScanInterval { get; private set; }
	internal static ConfigEntry<float> UavRangeMeters { get; private set; }
	internal static ConfigEntry<int> FocusedSweepDurationSeconds { get; private set; }
	internal static ConfigEntry<float> FocusedSweepScanInterval { get; private set; }
	internal static ConfigEntry<float> FocusedSweepRangeMeters { get; private set; }
	internal static ConfigEntry<UavRadarPalette> UavRadarPalette { get; private set; }
	internal static ConfigEntry<UavRadarDisplayMode> RadarDisplayMode { get; private set; }
	internal static ConfigEntry<UavRadarHudPosition> RadarHudPosition { get; private set; }
	internal static ConfigEntry<KeyboardShortcut> OpenUplinkKey { get; private set; }
	internal static ConfigEntry<KeyboardShortcut> OpenDeployKey { get; private set; }
	internal static ConfigEntry<KeyboardShortcut> OpenUavRadarKey { get; private set; }
	internal static ConfigEntry<KeyboardShortcut> SpotterConfirmKey { get; private set; }
	internal static ConfigEntry<UplinkModelStyle> UplinkModel { get; private set; }
	internal static ConfigEntry<bool> PhoneMouseEnabled { get; private set; }
	internal static ConfigEntry<bool> WristUplinkPointerHand { get; private set; }
	internal static ConfigEntry<float> PhoneScreenWear { get; private set; }
	internal static ConfigEntry<UplinkScreenStyle> PhoneStyle { get; private set; }
	internal static ConfigEntry<KeyCode> PhoneMouseModifier { get; private set; }
	internal static ConfigEntry<float> PhoneMouseSensitivity { get; private set; }
	internal static ConfigEntry<bool> PhoneAutoDeployAfterPurchase { get; private set; }
	internal static ConfigEntry<bool> PhoneAutoZoomEnabled { get; private set; }
	internal static ConfigEntry<float> PhoneZoomFov { get; private set; }
	internal static ConfigEntry<bool> PhoneDeployZoomEnabled { get; private set; }
	internal static ConfigEntry<float> PhoneDeployZoomFov { get; private set; }
	internal static ConfigEntry<float> WristUplinkZoomFov { get; private set; }
	internal static ConfigEntry<float> PhoneZoomInSeconds { get; private set; }
	internal static ConfigEntry<float> PhoneZoomOutSeconds { get; private set; }
	internal static ConfigEntry<float> PhoneZoomVerticalFraming { get; private set; }
	internal static ConfigEntry<float> PhoneZoomHorizontalFraming { get; private set; }
	internal static ConfigEntry<float> PhoneDeployPoseNormalizedTime { get; private set; }
	internal static ConfigEntry<bool> PhoneDeployHideRightHand { get; private set; }
	internal static ConfigEntry<bool> PhoneForceOpaqueLcdDebug { get; private set; }
	internal static ConfigEntry<float> PhoneConfirmPortraitTextureDelaySeconds { get; private set; }
	internal static ConfigEntry<float> PhoneConfirmSwipeSpeedMultiplier { get; private set; }
	internal static ConfigEntry<float> PhoneConfirmSwipeStartNormalizedTime { get; private set; }
	internal static ConfigEntry<float> PhoneConfirmSwipeCommitNormalizedTime { get; private set; }
	internal static ConfigEntry<float> PhoneConfirmOutroSpeedMultiplier { get; private set; }
	internal static ConfigEntry<bool> UavActivationDeviceAnimation { get; private set; }
	internal static ConfigEntry<bool> UavWristPhoneVisual { get; private set; }
	internal static ConfigEntry<bool> UavWristPhoneArmPose { get; private set; }
	internal static ConfigEntry<bool> UavA10LoiterEnabled { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterRadius { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterAltitude { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterOrbitPeriod { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterIngressDuration { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterIngressDistance { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterEngineVolume { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterModelPitchOffset { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterModelYawOffset { get; private set; }
	internal static ConfigEntry<float> UavA10LoiterModelRollOffset { get; private set; }
	internal static ConfigEntry<int> HelicopterWaitTime { get; private set; }
	internal static ConfigEntry<int> PriorityExfilHelicopterWaitTime { get; private set; }
	internal static ConfigEntry<float> HelicopterDispatchDelay { get; private set; }
	internal static ConfigEntry<float> PriorityExfilDispatchDelay { get; private set; }
	internal static ConfigEntry<float> HelicopterExtractTime { get; private set; }
	internal static ConfigEntry<float> HelicopterSpeedMultiplier { get; private set; }
	internal static ConfigEntry<float> PriorityExfilHelicopterSpeedMultiplier { get; private set; }
	internal static ConfigEntry<bool> EnableHelicopterItemTransfer { get; private set; }
	internal static ConfigEntry<string> Uh60TransferFeeRecoveryJournal { get; private set; }
	internal static ConfigEntry<string> Uh60TransferFeeRecoveryQuarantine { get; private set; }
	internal static ConfigEntry<int> RequestCooldown { get; private set; }
	internal static ConfigEntry<int> VoiceoverVolume { get; private set; }
	internal static ConfigEntry<bool> VerbosePhoneLogs { get; private set; }
	internal static ConfigEntry<bool> VerboseLcdLogs { get; private set; }
	internal static ConfigEntry<bool> VerboseFikaLogs { get; private set; }
	internal static ConfigEntry<bool> VerboseDashboardLogs { get; private set; }
	internal static ConfigEntry<bool> VerbosePaymentLogs { get; private set; }
	private static ConfigEntry<string> DashboardConfigInfo { get; set; }

	internal static void Initialize(ConfigFile config)
	{
		Enabled = config.Bind(
			"",
			"Plugin state",
			true,
			HiddenDescription("Enables/disables plugin"));

		AmountOfStrafeRequests = config.Bind(
			"Main Settings",
			"Amount of autocannon strafe requests",
			2,
			HiddenDescription("",
				new AcceptableValueRange<int>(0, 10)));
		AmountOfExtractionRequests = config.Bind(
			"Main Settings",
			"Amount of helicopter extraction requests",
			1,
			HiddenDescription("",
				new AcceptableValueRange<int>(0, 10)));
		AmountOfUavRequests = config.Bind(
			"Main Settings",
			"Amount of UAV recon requests",
			1,
			HiddenDescription("",
				new AcceptableValueRange<int>(0, 10)));
		UseServerConfigUrl = config.Bind(
			"TSC Server Config",
			"Use server config URL",
			true,
			HiddenDescription("Load TSC prices, payment source, stash balance, and service settings from the local TSC server config URL at runtime."));
		ServerConfigUrl = config.Bind(
			"TSC Server Config",
			"Server config URL",
			"https://127.0.0.1:6969/tsc",
			HiddenDescription("Base HTTP or HTTPS URL for the TSC server config endpoint. Only use trusted local/LAN/VPN hosts; do not expose the dashboard to the public internet."));
		RequireServerConfigInFika = config.Bind(
			"TSC Server Config",
			"Require server config in Fika",
			true,
			HiddenDescription("Blocks TerraGroup phone purchases when server config URL is enabled but unavailable."));
		ServerConfigRefreshSeconds = config.Bind(
			"TSC Server Config",
			"Server config refresh seconds",
			60,
			HiddenDescription("Seconds between TSC server config refresh attempts while in a raid. Higher values reduce server request logging.",
				new AcceptableValueRange<int>(0, 3600)));
		RemoveLegacyPaymentSource(config);
		PaymentCurrency = config.Bind(
			"TerraGroup Payment",
			"Payment currency",
			global::SamSWAT.FireSupport.ArysReloaded.Unity.PaymentCurrency.RUB,
			HiddenDescription("Local fallback currency used only when no server or Fika host currency is available. Server service currencies can override it. GP and BTC are whole item counts paid only from the stash."));
		RequestCooldown = config.Bind(
			"Main Settings",
			"Cooldown between support requests",
			ServiceDefaults.RequestCooldownSeconds,
			HiddenDescription("Seconds",
				new AcceptableValueRange<int>(60, 3600)));
		StrafeRequestCostRoubles = config.Bind(
			"Main Settings",
			"Autocannon strafe cost",
			ServiceDefaults.A10Price,
			HiddenDescription("Selected currency units required to request an A-10 autocannon strafe",
				new AcceptableValueRange<int>(0, 10000000)));
		DoubleStrafeRequestCostRoubles = config.Bind(
			"Main Settings",
			"A-10 double pass cost",
			ServiceDefaults.DoublePassPrice,
			HiddenDescription("Selected currency units required to request two A-10 autocannon passes on the same target",
				new AcceptableValueRange<int>(0, 10000000)));
		ExtractionRequestCostRoubles = config.Bind(
			"Main Settings",
			"Helicopter extraction cost",
			ServiceDefaults.ExtractionPrice,
			HiddenDescription("Selected currency units required to request a UH-60 extraction",
				new AcceptableValueRange<int>(0, 10000000)));
		PriorityExfilRequestCostRoubles = config.Bind(
			"Main Settings",
			// Legacy config key retained so existing operator values continue
			// to price the replacement Cargo Transfer authorization.
			"Priority exfil cost",
			ServiceDefaults.PriorityExfilPrice,
			HiddenDescription("Selected currency units required to dispatch the UH-60 Cargo Transfer service",
				new AcceptableValueRange<int>(0, 10000000)));
		UavRequestCostRoubles = config.Bind(
			"Main Settings",
			"UAV recon cost",
			ServiceDefaults.UavPrice,
			HiddenDescription("Selected currency units required to request a timed UAV recon scan",
				new AcceptableValueRange<int>(0, 10000000)));
		FocusedSweepRequestCostRoubles = config.Bind(
			"Main Settings",
			"Focused sweep cost",
			ServiceDefaults.FocusedSweepPrice,
			HiddenDescription("Selected currency units required to request a shorter, narrower, faster-refresh UAV sweep",
				new AcceptableValueRange<int>(0, 10000000)));
		MortarRequestCostRoubles = config.Bind(
			"Main Settings",
			"Mortar strike cost",
			ServiceDefaults.MortarPrice,
			HiddenDescription("Selected currency units required to request a mortar strike (needs the Mortar Strikes mod)",
				new AcceptableValueRange<int>(0, 10000000)));
		EscortRequestCostRoubles = config.Bind(
			"Main Settings",
			"Helicopter escort cost",
			ServiceDefaults.EscortPrice,
			HiddenDescription("Price of a Covered pickup with the Icebreaker HH-60 and crew",
				new AcceptableValueRange<int>(0, 10000000)));
		EnablePriorityExfil = config.Bind(
			"Main Settings",
			// Legacy config key retained for released configurations.
			"Enable Priority Exfil",
			true,
			HiddenDescription("Allows TerraGroup phone purchases for the UH-60 Cargo Transfer authorization"));
		EnableDoublePass = config.Bind(
			"Main Settings",
			"Enable A-10 Double Pass",
			true,
			HiddenDescription("Allows TerraGroup phone purchases for the two-pass A-10 authorization"));
		EnableFocusedSweep = config.Bind(
			"Main Settings",
			"Enable Focused Sweep",
			true,
			HiddenDescription("Allows TerraGroup phone purchases for the short-range fast-refresh UAV sweep authorization"));
		EnableMortar = config.Bind(
			"Main Settings",
			"Enable Mortar Strike",
			true,
			HiddenDescription("Allows TerraGroup phone purchases for the mortar strike authorization (needs the Mortar Strikes mod)"));
		EnableEscort = config.Bind(
			"Main Settings",
			"Enable Helicopter Escort",
			true,
			HiddenDescription("Allow players to buy Covered pickup on the Uplink"));
		HoistPickup = config.Bind(
			"Main Settings",
			"Hoist pickup",
			true,
			HiddenDescription(
				"The extraction helicopter lowers a hoist cable from its right cabin door at the hover. " +
				"Go to the hook and use your interact key to clip on; the crew winches you up and the extraction " +
				"completes at the door. Off: stand in the landing zone under the helicopter, as before. " +
				"Applies from the next pickup."));
		HoistHarnessPose = config.Bind(
			"Main Settings",
			"Hoist harness pose",
			true,
			HiddenDescription(
				"On the hoist you hang in a rescue harness (a chest harness and a sit harness with leg loops, fitted over your gear) " +
				"from the hook, the body lying back a little, the legs forward, the right hand on the hook and the left on a chest strap, " +
				"and in first person you see your own body. Off: you hang standing up, as before. Applies from the next clip-on."));
		HoistLeanBack = config.Bind(
			"Main Settings",
			"Hoist lean back (degrees)",
			HoistBodyPose.DefaultLean,
			HiddenDescription(
				"How far your body lies back in the hoist harness pose. Applies from the next clip-on.",
				new AcceptableValueRange<float>(0f, HoistBodyPose.MaxLean)));
		HoistVersion2 = config.Bind(
			"Main Settings",
			"Hoist harness and motion v2",
			true,
			HiddenDescription(
				"On: the v2 rescue harness (X-back chest harness with a sternal lift point, padded sit harness with cobra buckles) " +
				"and the v2 hanging motion: the body balances under the hook, sways and turns a little on the cable, and the legs " +
				"and the free arm hang with weight. The lean back setting is not used (the balance sets the lean). " +
				"Off: the original harness and pose. Needs \"Hoist harness pose\" on. Applies from the next clip-on."));
		HoistDelivery = config.Bind(
			"Main Settings",
			"Hoist harness delivery",
			true,
			HiddenDescription(
				"The crew lowers the harness with the hook. Use the clip-on prompt to put it on with both hands. " +
				"Move or jump before the final click to cancel. Requires the v2 harness and pose. " +
				"This sequence uses its own timing and keeps both hands free for the ride. Turn off for the previous clip-on. Applies on the next pickup."));
		HoistGunHold = config.Bind(
			"Main Settings",
			"Hoist gun hold",
			true,
			HiddenDescription(
				"On: the gun in your hands when you clip on stays in your right hand, held by the pistol grip with the muzzle down " +
				"at your side; your left hand takes the hook and clips it in, then holds your vest. You cannot fire from the rope. With no gun in " +
				"your hands, the hands are as when this is off. Off: the gun is put away and the right hand takes the hook. " +
				"Needs \"Hoist harness and motion v2\" on. Applies from the next clip-on."));
		HoistClipOnReach = BindClipOnBeat(config, "Clip-on 1: reach (seconds)", HoistClipOn.ReachSeconds,
			"The right hand (the left with the hoist gun hold) reaches for the hook; the crew swings the hook in to your hand.");
		HoistClipOnGrab = BindClipOnBeat(config, "Clip-on 2: grab (seconds)", HoistClipOn.GrabSeconds,
			"The fingers close round the hook.");
		HoistClipOnPull = BindClipOnBeat(config, "Clip-on 3: pull to chest (seconds)", HoistClipOn.PullSeconds,
			"The hand pulls the hook in to the chest; the left hand comes up to the harness's link (with the gun hold, the right keeps the gun).");
		HoistClipOnClip = BindClipOnBeat(config, "Clip-on 4: clip in (seconds)", HoistClipOn.ClipSeconds,
			"The hook goes into the link and clicks.");
		HoistClipOnSettle = BindClipOnBeat(config, "Clip-on 5: settle (seconds)", HoistClipOn.SettleSeconds,
			"The cable takes your weight and the body goes into the harness pose.");
		RotorWash = config.Bind(
			"Main Settings",
			"Helicopter rotor wash",
			true,
			PlayerOption("Display", "Helicopter rotor wash", 20, "Turn off dust and debris from low helicopters on this PC."));
		RotorWashStrength = config.Bind(
			"Main Settings",
			"Helicopter rotor wash strength",
			1f,
			HiddenDescription(
				"How much dust the rotor wash makes. 1 is normal; lower it if the dust costs too many frames.",
				new AcceptableValueRange<float>(0f, 2f)));
		DoubleStrafeSecondPassDelay = config.Bind(
			"Main Settings",
			"A-10 double pass second pass delay",
			ServiceDefaults.MinReturnSeconds,
			HiddenDescription("Seconds between the first and second A-10 passes",
				new AcceptableValueRange<float>(ServiceDefaults.MinReturnSeconds, ServiceDefaults.MaxReturnSeconds)));
		A10FikaHeadlessMode = config.Bind(
			"A-10 Headless Authority",
			"A-10 Fika headless mode",
			A10HeadlessFikaMode.ExperimentalDamageOnly,
			HiddenDescription("Experimental Fika headless A-10 authority mode. Disabled rejects/refunds headless A-10 damage requests instead of attempting unsupported damage."));
		A10HeadlessDamageOriginDistance = config.Bind(
			"A-10 Headless Authority",
			"A-10 headless damage origin distance",
			425f,
			HiddenDescription("Meters from the marked target used for experimental headless authoritative GAU-8 projectile origin.",
				new AcceptableValueRange<float>(350f, 500f)));
		A10HeadlessDamageOriginAltitude = config.Bind(
			"A-10 Headless Authority",
			"A-10 headless damage origin altitude",
			150f,
			HiddenDescription("Meters above the marked target used for experimental headless authoritative GAU-8 projectile origin.",
				new AcceptableValueRange<float>(120f, 180f)));
		A10HeadlessProjectileOwnerMode = config.Bind(
			"A-10 Headless Authority",
			"A-10 headless projectile owner mode",
			A10ProjectileOwnerMode.RequesterProfile,
			HiddenDescription("Experimental. Separates requester/attribution from the projectile owner used by the headless damage executor."));
		EnableA10HeadlessDirectDamageFallback = config.Bind(
			"A-10 Headless Authority",
			"Enable A-10 headless direct damage fallback",
			true,
			HiddenDescription("Allows the Fika headless authority path to use a safe direct damage fallback if EFT exposes a supported API."));
		A10HeadlessAllowRequesterSelfDamage = config.Bind(
			"A-10 Headless Authority",
			"A-10 headless allow requester self damage",
			true,
			HiddenDescription("Allows the Fika-headless hit accounting/fallback path to include the requester as a damage candidate. Defaults to true to match original Arys/non-headless behavior where callers can die to their own strike."));

		UavDurationSeconds = config.Bind(
			"UAV Recon Settings",
			"UAV duration",
			480,
			HiddenDescription("How long the UAV recon link stays active (seconds)",
				new AcceptableValueRange<int>(5, 1800)));
		UavScanInterval = config.Bind(
			"UAV Recon Settings",
			"UAV scan interval",
			5f,
			HiddenDescription("How often the UAV refreshes target positions (seconds)",
				new AcceptableValueRange<float>(0.1f, 10f)));
		UavRangeMeters = config.Bind(
			"UAV Recon Settings",
			"UAV range",
			200f,
			HiddenDescription("Maximum radar display range in meters",
				new AcceptableValueRange<float>(25f, 1000f)));
		FocusedSweepDurationSeconds = config.Bind(
			"UAV Recon Settings",
			"Focused sweep duration",
			ServiceDefaults.FocusedSweepSeconds,
			HiddenDescription("How long the focused UAV recon link stays active (seconds)",
				new AcceptableValueRange<int>(5, 1800)));
		FocusedSweepScanInterval = config.Bind(
			"UAV Recon Settings",
			"Focused sweep scan interval",
			0.75f,
			HiddenDescription("How often the focused sweep refreshes target positions (seconds)",
				new AcceptableValueRange<float>(0.1f, 10f)));
		FocusedSweepRangeMeters = config.Bind(
			"UAV Recon Settings",
			"Focused sweep range",
			100f,
			HiddenDescription("Maximum focused sweep display range in meters",
				new AcceptableValueRange<float>(25f, 1000f)));
		UavRadarPalette = config.Bind(
			"UAV Recon Settings",
			"UAV radar palette",
			global::SamSWAT.FireSupport.ArysReloaded.UavRadarPalette.MintGlass,
			HiddenDescription("Color palette used by the UAV radar overlay"));
		RadarDisplayMode = config.Bind(
			"UAV Radar Display",
			"Display mode",
			global::SamSWAT.FireSupport.ArysReloaded.UavRadarDisplayMode.Phone,
			PlayerOption("Display", "UAV radar", 40, "Choose the Uplink or an on-screen HUD for active scans."));
		RadarHudPosition = config.Bind(
			"UAV Radar Display",
			"HUD position",
			global::SamSWAT.FireSupport.ArysReloaded.UavRadarHudPosition.BottomRight,
			PlayerOption("Display", "HUD corner", 30, "Position the radar when HUD mode is on."));
		EnableHelicopterItemTransfer = config.Bind(
			"Helicopter Cargo",
			"Enable mid-raid item transfer",
			true,
			HiddenDescription(
				"Enables UH-60 Cargo Transfer. Only the caller can load the crate. Available solo, to a human raid host, and experimentally on a matching dedicated Fika host. Delivery uses EFT mail. Turning this off blocks purchase and dispatch. Standard Extraction helicopters never offer cargo."));
		EnableHelicopterItemTransfer.SettingChanged +=
			OnHelicopterItemTransferSettingChanged;
		Uh60TransferFeeRecoveryJournal = config.Bind(
			"Internal",
			"UH-60 transfer fee recovery journal",
			"[]",
			HiddenDescription(
				"Internal durable recovery journal for UH-60 stash-fee commit/refund intents."));
		Uh60TransferFeeRecoveryQuarantine = config.Bind(
			"Internal",
			"UH-60 transfer fee recovery quarantine",
			string.Empty,
			HiddenDescription(
				"Internal fail-safe backup of a corrupt UH-60 transfer-fee recovery journal."));

		OpenUplinkKey = config.Bind(
			"TerraGroup Phone", "Open uplink key", new KeyboardShortcut(KeyCode.Mouse3),
			PlayerOption("Keybinds", "Open Uplink", 60, "Tap to open, close or answer a call. Hold to check a live scan. Mouse3 is Mouse 4, the first side button."));
		OpenDeployKey = config.Bind(
			"TerraGroup Phone", "Open deploy key", KeyboardShortcut.Empty,
			PlayerOption("Keybinds", "Deploy shortcut (optional)", 50, "Open your saved services directly."));
		OpenUavRadarKey = config.Bind(
			"TerraGroup Phone", "Hold UAV radar key", KeyboardShortcut.Empty,
			PlayerOption("Keybinds", "Radar shortcut (optional)", 40, "Hold to check a live scan. You can also hold the Uplink button."));
		SpotterConfirmKey = config.Bind(
			"TerraGroup Phone",
			"Spotter confirm key",
			new KeyboardShortcut(KeyCode.Mouse2),
			PlayerOption("Keybinds", "Confirm selection", 20, "Confirm a position or direction. Enter also works."));
		UplinkModel = config.Bind(
			"TerraGroup Phone",
			"Uplink model",
			UplinkModelStyle.Tablet,
			PlayerOption("Uplink", "Handheld model", 60, "Choose the tablet or original phone. The Wrist Uplink stays the same."));
		// Give the palette its own key so the former "Uplink display" default
		// saved by the preview build does not override Graphite on upgrade.
		PhoneStyle = config.Bind(
			"TerraGroup Phone",
			"Uplink palette",
			UplinkScreenStyle.Graphite,
			PlayerOption("Uplink", "Uplink palette", 50, "Reopen the Uplink after changing colors."));
		PhoneScreenWear = config.Bind(
			"TerraGroup Phone",
			"Screen dust and smudges",
			UavPhoneScreenRenderer.DefaultScreenWear,
			HiddenDescription(
				"How much dust, finger smudges and fine scratches show on the Uplink's screen (the phone and the wrist tablet). " +
				"0 is a clean screen. Changes show at once.",
				new AcceptableValueRange<float>(0f, 1f)));
		PhoneMouseEnabled = config.Bind(
			"TerraGroup Phone",
			"Phone mouse selection",
			true,
			PlayerOption("Uplink", "Mouse selection", 40, "Use the cursor to select services. Keyboard controls stay available."));
		WristUplinkPointerHand = config.Bind(
			"TerraGroup Phone",
			"Wrist Uplink right hand follows cursor",
			false,
			PlayerOption("Uplink", "Finger follows cursor", 20, "Show your finger following the cursor and tapping the wrist screen."));
		PhoneMouseModifier = config.Bind(
			"TerraGroup Phone",
			"Phone mouse key",
			KeyCode.None,
			PlayerOption("Keybinds", "Cursor modifier (optional)", 30, "None gives you the cursor automatically. Assign a key if you prefer holding it."));
		PhoneMouseSensitivity = config.Bind(
			"TerraGroup Phone",
			"Phone mouse sensitivity",
			20f,
			PlayerOption("Uplink", "Cursor sensitivity", 30, "Adjust the cursor speed on the Uplink.",
				new AcceptableValueRange<float>(1f, 80f)));
		PhoneAutoDeployAfterPurchase = config.Bind(
			"TerraGroup Phone",
			"Deploy after phone purchase",
			false,
			PlayerOption("Uplink", "Enter deploys after purchase", 10, "Choose what Enter does on the review screen. The two on-screen buttons always follow your choice."));
		PhoneAutoZoomEnabled = config.Bind(
			"TerraGroup Phone",
			"Automatic phone zoom",
			true,
			PlayerOption("Zoom", "Auto zoom on purchase", 50, "Zoom in when buying a service."));
		PhoneZoomFov = config.Bind(
			"TerraGroup Phone",
			"Phone zoom FOV",
			45f,
			PlayerOption("Zoom", "Purchase FOV", 40, "Handheld Uplink only. Lower values zoom in further.",
				new AcceptableValueRange<float>(20f, 75f)));
		PhoneDeployZoomEnabled = config.Bind(
			"TerraGroup Phone",
			"Automatic deploy phone zoom",
			true,
			PlayerOption("Zoom", "Auto zoom on deploy", 30, "Zoom in when opening the deployment menu."));
		PhoneDeployZoomFov = config.Bind(
			"TerraGroup Phone",
			"Deploy phone zoom FOV",
			45f,
			PlayerOption("Zoom", "Deploy FOV", 20, "Handheld Uplink only. Lower values zoom in further.",
				new AcceptableValueRange<float>(20f, 75f)));
		WristUplinkZoomFov = config.Bind(
			"TerraGroup Phone",
			"Wrist Uplink zoom FOV",
			75f,
			PlayerOption("Zoom", "Wrist Uplink FOV", 10, "Used for both purchases and deployment on the wrist. Lower values zoom in further.",
				new AcceptableValueRange<float>(20f, 75f)));
		PhoneZoomVerticalFraming = config.Bind(
			"TerraGroup Phone",
			"Phone vertical framing",
			0.09f,
			HiddenDescription(
				"Raises or lowers the first-person phone while purchase or deployment zoom is active. Positive values raise the phone toward screen center; negative values lower it.",
				new AcceptableValueRange<float>(-0.25f, 0.25f)));
		PhoneZoomInSeconds = config.Bind(
			"TerraGroup Phone",
			"Phone zoom in seconds",
			0.75f,
			HiddenDescription(
				"Time for purchase or deployment phone zoom and framing to ease into place as the phone is raised. Sprinting out of zoom and returning to it use this same duration. Higher values give a slower, smoother approach. Held UAV radar retains the raid FOV.",
				new AcceptableValueRange<float>(0.25f, 1.5f)));
		PhoneZoomOutSeconds = config.Bind(
			"TerraGroup Phone",
			"Phone zoom out seconds",
			0.35f,
			HiddenDescription(
				"Camera transition time when restoring your original FOV after closing the purchase or deployment phone.",
				new AcceptableValueRange<float>(0.15f, 0.8f)));
		PhoneZoomHorizontalFraming = config.Bind(
			"TerraGroup Phone",
			"Phone horizontal framing",
			-0.004f,
			HiddenDescription(
				"Moves the first-person phone horizontally while purchase or deployment zoom is active. Positive values move the phone right; negative values move it left.",
				new AcceptableValueRange<float>(-0.15f, 0.15f)));
		PhoneDeployPoseNormalizedTime = config.Bind(
			"TerraGroup Phone Animation",
			"Deploy pose normalized time",
			0.24f,
			HiddenDescription(
				"Outro animation normalizedTime where the deploy phone freezes. Lower values freeze earlier (hand lower on the screen); the payment swipe pose is at 0.36.",
				new AcceptableValueRange<float>(0.05f, 0.8f)));
		PhoneDeployHideRightHand = config.Bind(
			"TerraGroup Phone Animation",
			"Deploy hide right hand",
			true,
			HiddenDescription(
				"Hides the free right hand while the deploy selector is held. The swipe animation has no natural resting pose for it, so it otherwise hovers next to the phone."));
		PhoneForceOpaqueLcdDebug = config.Bind(
			"TerraGroup Phone",
			"Force Opaque LCD Debug",
			false,
			HiddenDescription("Forces the TerraGroup phone screen to use a flat opaque LCD material with no glass/reflection effects"));
		PhoneConfirmPortraitTextureDelaySeconds = config.Bind(
			"TerraGroup Phone Animation",
			"Confirm portrait texture delay seconds",
			0.45f,
			HiddenDescription("Seconds after Enter before the portrait confirm texture can replace the review screen",
				new AcceptableValueRange<float>(0f, 3f)));
		PhoneConfirmSwipeSpeedMultiplier = config.Bind(
			"TerraGroup Phone Animation",
			"Confirm swipe speed multiplier",
			1.4f,
			HiddenDescription("Animator speed applied only during the vertical confirmation hand swipe",
				new AcceptableValueRange<float>(0.25f, 4f)));
		PhoneConfirmSwipeStartNormalizedTime = config.Bind(
			"TerraGroup Phone Animation",
			"Confirm swipe start normalized time",
			0.36f,
			HiddenDescription("Outro animation normalizedTime where the accelerated swipe section begins",
				new AcceptableValueRange<float>(0f, 1f)));
		PhoneConfirmSwipeCommitNormalizedTime = config.Bind(
			"TerraGroup Phone Animation",
			"Confirm swipe commit normalized time",
			0.78f,
			HiddenDescription("Outro animation normalizedTime where payment is attempted and the authorizing screen appears",
				new AcceptableValueRange<float>(0f, 1f)));
		PhoneConfirmOutroSpeedMultiplier = config.Bind(
			"TerraGroup Phone Animation",
			"Confirm outro speed multiplier",
			1.6f,
			HiddenDescription("Animator speed used after the payment swipe commits while the phone continues stowing",
				new AcceptableValueRange<float>(0.25f, 4f)));

		UavActivationDeviceAnimation = config.Bind(
			"UAV Recon Settings",
			"UAV activation device animation",
			true,
			HiddenDescription("Briefly equips the TerraGroup TSC Uplink and taps it before the radar appears"));
		UavWristPhoneVisual = config.Bind(
			"UAV Recon Settings",
			"UAV wrist phone visual",
			true,
			HiddenDescription("Shows a local native Tarkov phone with fake tap animation when UAV recon starts"));
		UavWristPhoneArmPose = config.Bind(
			"UAV Recon Settings",
			"UAV wrist phone arm pose",
			true,
			HiddenDescription("Temporarily blends the left forearm/hand toward a watch-check pose while the UAV phone visual plays"));
		// Keep the old hidden key names so existing recon preferences survive the model change.
		UavA10LoiterEnabled = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 loiter visual",
			true,
			HiddenDescription("Shows the recon UAV above the scan area"));
		UavA10LoiterRadius = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 loiter radius",
			420f,
			HiddenDescription("UAV orbit radius in meters",
				new AcceptableValueRange<float>(100f, 2000f)));
		UavA10LoiterAltitude = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 loiter altitude",
			360f,
			HiddenDescription("UAV height above the scan center in meters",
				new AcceptableValueRange<float>(100f, 1500f)));
		UavA10LoiterOrbitPeriod = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 orbit period",
			34f,
			HiddenDescription("Seconds for one full UAV orbit",
				new AcceptableValueRange<float>(10f, 180f)));
		UavA10LoiterIngressDuration = config.Bind(
			"UAV Recon Settings",
			"UAV aircraft ingress duration",
			7f,
			HiddenDescription("Seconds the UAV aircraft spends flying into the orbit before circling",
				new AcceptableValueRange<float>(0f, 30f)));
		UavA10LoiterIngressDistance = config.Bind(
			"UAV Recon Settings",
			"UAV aircraft ingress distance",
			900f,
			HiddenDescription("Meters behind the orbit entry point where the UAV aircraft spawns",
				new AcceptableValueRange<float>(0f, 3000f)));
		UavA10LoiterEngineVolume = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 engine volume",
			0.45f,
			HiddenDescription("Local UAV propeller audio volume",
				new AcceptableValueRange<float>(0f, 1f)));
		UavA10LoiterModelPitchOffset = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 model pitch offset",
			0f,
			HiddenDescription("Additional cosmetic UAV model pitch offset in degrees",
				new AcceptableValueRange<float>(-180f, 180f)));
		UavA10LoiterModelYawOffset = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 model yaw offset",
			0f,
			HiddenDescription("Additional cosmetic UAV model yaw offset in degrees",
				new AcceptableValueRange<float>(-180f, 180f)));
		UavA10LoiterModelRollOffset = config.Bind(
			"UAV Recon Settings",
			"UAV A-10 model roll offset",
			0f,
			HiddenDescription("Additional cosmetic UAV model roll offset in degrees",
				new AcceptableValueRange<float>(-180f, 180f)));

		HelicopterWaitTime = config.Bind(
			"Helicopter Extraction Settings",
			"Helicopter wait time",
			30,
			HiddenDescription("Helicopter wait time on extraction location (seconds)",
				new AcceptableValueRange<int>(10, 300)));
		PriorityExfilHelicopterWaitTime = config.Bind(
			"Helicopter Extraction Settings",
			// The legacy key now controls the Cargo Transfer landing window.
			"Priority exfil helicopter wait time",
			20,
			HiddenDescription("UH-60 Cargo Transfer wait time at the marked loading zone (seconds)",
				new AcceptableValueRange<int>(5, 300)));
		HelicopterDispatchDelay = config.Bind(
			"Helicopter Extraction Settings",
			"Helicopter dispatch delay",
			8f,
			HiddenDescription("Seconds before the standard extraction helicopter is dispatched after target confirmation",
				new AcceptableValueRange<float>(0f, 120f)));
		PriorityExfilDispatchDelay = config.Bind(
			"Helicopter Extraction Settings",
			"Priority exfil dispatch delay",
			3f,
			HiddenDescription("Seconds before the UH-60 Cargo Transfer helicopter is dispatched after target confirmation",
				new AcceptableValueRange<float>(0f, 30f)));
		HelicopterExtractTime = config.Bind(
			"Helicopter Extraction Settings",
			"Extraction time",
			10f,
			HiddenDescription("How long you will need to stay in the standard exfil zone before extraction (seconds)",
				new AcceptableValueRange<float>(1f, 30f)));
		HelicopterSpeedMultiplier = config.Bind(
			"Helicopter Extraction Settings",
			"Helicopter speed multiplier",
			1f,
			HiddenDescription("How fast the helicopter arrival animation will be played",
				new AcceptableValueRange<float>(0.8f, 1.5f)));
		PriorityExfilHelicopterSpeedMultiplier = config.Bind(
			"Helicopter Extraction Settings",
			"Priority exfil helicopter speed multiplier",
			1.35f,
			HiddenDescription("How fast the UH-60 Cargo Transfer arrival animation will be played",
				new AcceptableValueRange<float>(0.8f, 2f)));

		VoiceoverVolume = config.Bind(
			"Sound Settings",
			"Voiceover volume",
			90,
			HiddenDescription("",
				new AcceptableValueRange<int>(0, 100)));

		VerbosePhoneLogs = config.Bind(
			"Diagnostics",
			"Verbose phone logs",
			false,
			HiddenDescription("Enables detailed TSC Uplink phone session and animation diagnostics."));
		VerboseLcdLogs = config.Bind(
			"Diagnostics",
			"Verbose LCD logs",
			false,
			HiddenDescription("Enables detailed TSC Uplink LCD renderer, alpha, and asset diagnostics."));
		VerboseFikaLogs = config.Bind(
			"Diagnostics",
			"Verbose Fika logs",
			false,
			HiddenDescription("Enables detailed TSC Fika packet and host-authority diagnostics."));
		VerboseDashboardLogs = config.Bind(
			"Diagnostics",
			"Verbose dashboard logs",
			false,
			HiddenDescription("Enables detailed TSC dashboard/server-config diagnostics."));
		VerbosePaymentLogs = config.Bind(
			"Diagnostics",
			"Verbose payment logs",
			false,
			HiddenDescription("Enables detailed TSC payment/source/balance diagnostics."));

		DashboardConfigInfo = config.Bind(
			"TSC Dashboard",
			"Configure TSC at",
			GetDashboardUrl(),
			new ConfigDescription("Open this address on the server PC to change prices, services and timing.", null,
				new ConfigurationManagerAttributes { ReadOnly = true, HideDefaultButton = true }));
		DashboardConfigInfo.Value = GetDashboardUrl();

		SubscribeEffectiveSettingChanges();
	}

	private static string GetDashboardUrl()
	{
		string host = SPT.Common.Http.RequestHandler.Host;
		if (!string.IsNullOrWhiteSpace(host) &&
		    Uri.TryCreate(host, UriKind.Absolute, out Uri hostUri) &&
		    (hostUri.Scheme == Uri.UriSchemeHttp || hostUri.Scheme == Uri.UriSchemeHttps))
		{
			return new UriBuilder(hostUri)
			{
				Path = "/tsc/admin",
				Query = string.Empty,
				Fragment = string.Empty
			}.Uri.AbsoluteUri;
		}

		return "https://127.0.0.1:6969/tsc/admin";
	}

	private static void RemoveLegacyPaymentSource(ConfigFile config)
	{
		// Binding the old key as text consumes BepInEx's orphaned value without
		// treating any historic wallet name as a current selectable setting.
		ConfigEntry<string> legacySource = config.Bind("TerraGroup Payment", "Payment source",
			string.Empty, HiddenDescription("Removed setting: service payments use the stash."));
		config.Remove(legacySource.Definition);
		config.Save();
	}

	private static void SubscribeEffectiveSettingChanges()
	{
		TrackEffectiveSetting(UseServerConfigUrl);
		TrackEffectiveSetting(ServerConfigUrl);
		TrackEffectiveSetting(RequireServerConfigInFika);
		TrackEffectiveSetting(ServerConfigRefreshSeconds);
		TrackEffectiveSetting(PaymentCurrency);
		TrackEffectiveSetting(StrafeRequestCostRoubles);
		TrackEffectiveSetting(DoubleStrafeRequestCostRoubles);
		TrackEffectiveSetting(ExtractionRequestCostRoubles);
		TrackEffectiveSetting(PriorityExfilRequestCostRoubles);
		TrackEffectiveSetting(UavRequestCostRoubles);
		TrackEffectiveSetting(FocusedSweepRequestCostRoubles);
		TrackEffectiveSetting(MortarRequestCostRoubles);
		TrackEffectiveSetting(EscortRequestCostRoubles);
		TrackEffectiveSetting(EnablePriorityExfil);
		TrackEffectiveSetting(EnableDoublePass);
		TrackEffectiveSetting(EnableFocusedSweep);
		TrackEffectiveSetting(EnableMortar);
		TrackEffectiveSetting(EnableEscort);
		TrackEffectiveSetting(DoubleStrafeSecondPassDelay);
		TrackEffectiveSetting(A10FikaHeadlessMode);
		TrackEffectiveSetting(A10HeadlessDamageOriginDistance);
		TrackEffectiveSetting(A10HeadlessDamageOriginAltitude);
		TrackEffectiveSetting(A10HeadlessProjectileOwnerMode);
		TrackEffectiveSetting(A10HeadlessAllowRequesterSelfDamage);
		TrackEffectiveSetting(EnableA10HeadlessDirectDamageFallback);
		TrackEffectiveSetting(UavDurationSeconds);
		TrackEffectiveSetting(UavScanInterval);
		TrackEffectiveSetting(UavRangeMeters);
		TrackEffectiveSetting(FocusedSweepDurationSeconds);
		TrackEffectiveSetting(FocusedSweepScanInterval);
		TrackEffectiveSetting(FocusedSweepRangeMeters);
		TrackEffectiveSetting(HelicopterWaitTime);
		TrackEffectiveSetting(PriorityExfilHelicopterWaitTime);
		TrackEffectiveSetting(HelicopterDispatchDelay);
		TrackEffectiveSetting(PriorityExfilDispatchDelay);
		TrackEffectiveSetting(HelicopterExtractTime);
		TrackEffectiveSetting(HelicopterSpeedMultiplier);
		TrackEffectiveSetting(PriorityExfilHelicopterSpeedMultiplier);
		TrackEffectiveSetting(RequestCooldown);
	}

	private static void TrackEffectiveSetting<T>(ConfigEntry<T> entry)
	{
		if (entry != null)
		{
			entry.SettingChanged += OnEffectiveSettingChanged;
		}
	}

	private static void OnEffectiveSettingChanged(object sender, System.EventArgs args)
	{
		FireSupportPayment.NotifySettingsChanged(sender);
	}

	private static void OnHelicopterItemTransferSettingChanged(
		object sender,
		System.EventArgs args)
	{
		FireSupportItemTransfer.RefreshInteractionAvailability();
		FireSupportPayment.NotifySettingsChanged(sender);
	}

	private static ConfigEntry<float> BindClipOnBeat(ConfigFile config, string key, float seconds, string what)
	{
		return config.Bind(
			"Hoist clip-on timing",
			key,
			seconds,
			HiddenDescription(
				what + " Before the click you can let go with a move key or jump. Applies from the next clip-on.",
				new AcceptableValueRange<float>(HoistClipOn.MinBeatSeconds, HoistClipOn.MaxBeatSeconds)));
	}
}
