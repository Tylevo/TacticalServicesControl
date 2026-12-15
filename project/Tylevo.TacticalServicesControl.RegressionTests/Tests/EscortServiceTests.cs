using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded;
using SamSWAT.FireSupport.ArysReloaded.Fika;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Text.Json;

/// <summary>
/// The covered extraction (the Escort service key and card): a normal UH-60
/// extraction with the request type Escort. The integrated HH-60 controller
/// (local.tsc.hh60visual) reads that type and its door gunners cover the
/// pickup. Dedicated Fika pickup requires a negotiated service offer.
/// The game-side code builds only on the PC, so its wiring is
/// checked in the source text.
/// </summary>
internal static class EscortServiceTests
{
	private static readonly JsonSerializerOptions s_json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

	[RegressionTest]
	private static void EscortHasItsOwnWireValueKeyAndHelicopterFamily()
	{
		AssertEx.Equal(16, (int)ESupportType.Escort);
		AssertEx.Equal(14, (int)ESupportType.Mortar);
		AssertEx.Equal("Escort", ServicePaymentPolicy.GetServiceKey(ESupportType.Escort));
		AssertEx.True(FireSupportPurchaseHistory.IsKnownService("Escort"));
		AssertEx.Equal(ESupportType.Extract, FireSupportDeploymentSelection.GetServiceFamily(ESupportType.Escort));
		AssertEx.Equal(ESupportType.Extract, FireSupportDeploymentSelection.GetServiceFamily(ESupportType.PriorityExfil));
		AssertEx.Equal(ESupportType.Strafe, FireSupportDeploymentSelection.GetServiceFamily(ESupportType.Mortar));
	}

	[RegressionTest]
	private static void EscortRequiresMatchingDedicatedCapabilityAndCurrentSemantics()
	{
		foreach (int version in new[] { FireSupportServiceSemantics.LegacyVersion, FireSupportServiceSemantics.CurrentVersion, 99 })
		{
			AssertEx.False(FireSupportServiceSemantics.CanExecute(ESupportType.Escort, version));
			AssertEx.Equal(version == FireSupportServiceSemantics.CurrentVersion,
				FireSupportServiceSemantics.CanExecute(ESupportType.Escort, version, true));
		}
		AssertEx.True(FireSupportServiceSemantics.CanExecute(ESupportType.Mortar, FireSupportServiceSemantics.CurrentVersion));
		string fika = ReadSource("SamSWAT.FireSupport.Fika.Interop/FikaIntegration.cs");
		AssertEx.Contains("supportType == ESupportType.Extract || supportType == ESupportType.Escort", fika);
		AssertEx.Contains("DedicatedServices.CanAcceptCoveredPickup", fika);
		AssertEx.Contains("s_dedicatedPeers.Contains(entry.OriginPeer)", fika);
		AssertEx.Contains("IsStandardExtraction(_supportType)", fika);
		string service = ReadSource("SamSWAT.FireSupport/Unity/Vehicles/HelicopterEscortService.cs");
		AssertEx.Contains("!DedicatedServices.CoveredPickup", service);
		string confirm = Member(ReadSource("SamSWAT.FireSupport/Unity/Vehicles/HelicopterDispatchService.cs"),
			"private async UniTaskVoid ConfirmRequest(");
		int guard = confirm.IndexOf("SendOverFikaNetwork", StringComparison.Ordinal);
		AssertEx.True(guard >= 0 && guard < confirm.IndexOf("FireSupportNetworking.TryHandleSupportRequestAsync", StringComparison.Ordinal),
			"A local-only service skips the Fika request.");
		AssertEx.Contains(": FireSupportNetworkRequestResult.NotHandled(\"LocalOnlyService\")", confirm);
	}

	[RegressionTest]
	private static void CoveredExtractionFliesTheNormalUh60AndKeepsItsRequestType()
	{
		string runtime = ReadSource("SamSWAT.FireSupport/Unity/FireSupportRuntime.cs");
		AssertEx.False(runtime.Contains("if (supportType == ESupportType.Escort)", StringComparison.Ordinal),
			"The runtime starts the UH-60 for the covered extraction.");
		AssertEx.Contains("ESupportType.Escort => ESupportType.Extract,", Member(runtime, "private static ESupportType GetPooledSupportType("));
		string heli = ReadSource("SamSWAT.FireSupport/Unity/Vehicles/UH60Behaviour.cs");
		string timing = Member(heli, "public void SetRequestTiming(");
		AssertEx.Contains("ESupportType.Escort => ESupportType.Escort,", timing);
		AssertEx.Contains("_ => ESupportType.Extract", timing);
		// Only cargo gets the cargo point: a covered extraction gets the standard extraction point.
		string landing = Member(heli, "private GameObject CreateLandingPoint(");
		AssertEx.Contains("if (requestSupportType == ESupportType.PriorityExfil)", landing);
		AssertEx.Contains("return CreateExtractionPoint(", landing);
		AssertEx.False(heli.Contains("== ESupportType.Extract)", StringComparison.Ordinal) ||
		               heli.Contains("!= ESupportType.Extract)", StringComparison.Ordinal),
			"No UH-60 rule may treat only the plain Extract type as an extraction.");
		foreach (string member in new[] { "Hh60Controller.Attach(this)", "Hh60Controller.BeginRequest(this, _requestSupportType == ESupportType.Escort",
			         "_allowLocalServicePoint, visualOnly, _cancellationToken, _timingSnapshot.SpeedMultiplier",
			         "Hh60Controller.Arrive(this, extractionPoint, cancellationToken)", "Hh60Controller.Depart(landingPoint)", "Hh60Controller.Cancel(this)" })
			AssertEx.Contains(member, heli);
	}

	[RegressionTest]
	private static void FreshServerConfigPricesTheEscortAt300kAndTurnsItOn()
	{
		using var rig = new ServerConfigTestRig();
		foreach (RaidOpsFireSupportServerConfig config in new[] { rig.Service.GetConfigSnapshot(), rig.ReadDisk() })
		{
			AssertEx.Equal(750000, config.Prices["Escort"]);
			AssertEx.True(config.Enabled["Escort"]);
			AssertEx.Equal("Inherit", config.ServiceCurrencies["Escort"]);
		}
	}

	[RegressionTest]
	private static void OlderConfigFilesGainTheEscortDefaultsAndKeepTheirOwnValues()
	{
		using var rig = new ServerConfigTestRig();
		RaidOpsFireSupportServerConfig existing = ReadSchemaThree();
		AssertEx.False(existing.Prices.ContainsKey("Escort"));
		existing.Prices["A10"] = 123456;
		existing.Enabled["DoublePass"] = false;
		rig.WriteDisk(existing);
		rig.Service.Initialize(Directory.GetParent(Path.GetDirectoryName(rig.ConfigPath)!)!.FullName);
		AssertEx.True(rig.Service.TryReloadConfig(out RaidOpsFireSupportServerConfig loaded, out string error), error);
		foreach (RaidOpsFireSupportServerConfig config in new[] { loaded, rig.ReadDisk() })
		{
			AssertEx.Equal(750000, config.Prices["Escort"]);
			AssertEx.True(config.Enabled["Escort"]);
			AssertEx.Equal("Inherit", config.ServiceCurrencies["Escort"]);
			AssertEx.Equal(275000, config.Prices["Mortar"]);
			AssertEx.Equal(123456, config.Prices["A10"]);
			AssertEx.False(config.Enabled["DoublePass"]);
		}
	}

	[RegressionTest]
	private static void EveryBuiltInPresetPricesTheEscort()
	{
		using var rig = new ServerConfigTestRig();
		var expected = new Dictionary<string, (int Price, string Currency)>
		{
			["balanced"] = (750000, "Inherit"),
			["casual"] = (150000, "Inherit"),
			["hardcore"] = (900000, "Inherit"),
			["barter"] = (3, "GP"),
			["classic"] = (300000, "Inherit")
		};
		foreach (FireSupportPreset preset in rig.Service.GetPresets().Presets)
		{
			(int price, string currency) = expected[preset.Id];
			AssertEx.Equal(JsonSerializer.Serialize(price, s_json), JsonSerializer.Serialize(preset.Settings["prices.Escort"], s_json), preset.Id);
			AssertEx.Equal(currency, (string)preset.Settings["serviceCurrencies.Escort"], preset.Id);
			AssertEx.True((bool)preset.Settings["enabled.Escort"], preset.Id);
		}
	}

	[RegressionTest]
	private static void EscortMessagesNameTheAddonAndTheHostRule()
	{
		AssertEx.Equal(string.Empty, EscortServiceMessages.GetStatusShort(EscortAddonStatus.Ready));
		AssertEx.Equal(string.Empty, EscortServiceMessages.GetStatusRestriction(EscortAddonStatus.Ready));
		AssertEx.Equal("REPAIR TSC", EscortServiceMessages.GetStatusShort(EscortAddonStatus.NotInstalled));
		AssertEx.Equal("UPDATE TSC", EscortServiceMessages.GetStatusShort(EscortAddonStatus.TooOld));
		AssertEx.Contains("Reinstall the full TSC ZIP", EscortServiceMessages.GetStatusRestriction(EscortAddonStatus.NotInstalled));
		AssertEx.Contains("Covered pickup", EscortServiceMessages.GetStatusRestriction(EscortAddonStatus.NotInstalled));
		AssertEx.Contains("Update TSC", EscortServiceMessages.GetStatusRestriction(EscortAddonStatus.TooOld));
		AssertEx.Equal(EscortServiceMessages.NotInstalled, EscortServiceMessages.GetStatusReasonCode(EscortAddonStatus.NotInstalled));
		AssertEx.Equal(EscortServiceMessages.TooOld, EscortServiceMessages.GetStatusReasonCode(EscortAddonStatus.TooOld));
		AssertEx.Equal(string.Empty, EscortServiceMessages.GetStatusReasonCode(EscortAddonStatus.Ready));
		AssertEx.Contains("raid that you host", EscortServiceMessages.DescribeFailure(EscortServiceMessages.HostOnly));
		AssertEx.Equal("The door gunners cannot cover a pickup here now. Door gun cover is off.",
			EscortServiceMessages.DescribeFailure(EscortServiceMessages.Refused, "  Door gun cover is off.  "));
		AssertEx.Equal("The covered extraction helicopter did not start.", EscortServiceMessages.DescribeFailure("SomethingNew", null));
		AssertEx.Equal("The covered extraction helicopter did not start.", EscortServiceMessages.DescribeFailure(EscortServiceMessages.Failed));
	}

	[RegressionTest]
	private static void CoveredExtractionChecksTheHostAndTheAddonBeforeMarkAndPayment()
	{
		string service = ReadSource("SamSWAT.FireSupport/Unity/Vehicles/HelicopterEscortService.cs");
		AssertEx.Contains("public sealed class HelicopterEscortService(", service);
		AssertEx.Contains(": HelicopterDispatchService(spotter, maxRequests)", service);
		AssertEx.Contains("public override ESupportType SupportType => ESupportType.Escort;", service);
		string check = Member(service, "protected override bool CanStartPlanning(");
		int host = check.IndexOf("IsFikaClientHostAuthorityActive", StringComparison.Ordinal);
		int addon = check.IndexOf("EscortBridge.TryCheckReady", StringComparison.Ordinal);
		AssertEx.True(host >= 0 && addon > host, "The host rule is checked first, then the controller.");
		AssertEx.False(service.Contains("PlanRequest(", StringComparison.Ordinal),
			"The covered extraction uses the shared UH-60 mark, payment and refund flow.");
		string dispatch = ReadSource("SamSWAT.FireSupport/Unity/Vehicles/HelicopterDispatchService.cs");
		string plan = Member(dispatch, "public override async UniTaskVoid PlanRequest(");
		int firstCheck = plan.IndexOf("CanStartPlanning()", StringComparison.Ordinal);
		int mark = plan.IndexOf("_spotter.SetLocation", StringComparison.Ordinal);
		int secondCheck = plan.IndexOf("CanStartPlanning()", mark, StringComparison.Ordinal);
		int pay = plan.IndexOf("TryPayForDeploymentAsync", StringComparison.Ordinal);
		AssertEx.True(firstCheck >= 0 && firstCheck < mark, "The service is asked before the player marks.");
		AssertEx.True(secondCheck > mark && secondCheck < pay, "The service is asked again before payment.");
		string confirm = Member(dispatch, "private async UniTaskVoid ConfirmRequest(");
		AssertEx.True(confirm.IndexOf("CommitConsumedAuthorization", StringComparison.Ordinal) <
		              confirm.IndexOf("NotifyDispatchAccepted()", StringComparison.Ordinal),
			"The confirmation notice follows the kept payment.");
		AssertEx.Contains("NotifyDispatchFailed(result);", Member(dispatch, "private async UniTask RestoreFailedDispatch("));
		AssertEx.Contains("result.State == FireSupportNetworkRequestState.Cancelled",
			Member(service, "protected override void OnDispatchFailed("));
		// The plain extraction keeps its own unchanged flow.
		string extraction = ReadSource("SamSWAT.FireSupport/Unity/Vehicles/HeliExfiltrationService.cs");
		AssertEx.False(extraction.Contains("SendOverFikaNetwork", StringComparison.Ordinal));
		AssertEx.False(extraction.Contains("CanStartPlanning", StringComparison.Ordinal));
	}

	[RegressionTest]
	private static void CoveredPickupLoadsInTheCore()
	{
		string bridge = ReadSource("SamSWAT.FireSupport/Integration/EscortBridge.cs");
		AssertEx.Contains("Hh60Controller.IsReady", bridge);
		AssertEx.Contains("Hh60Controller.DedicatedPickupAvailable(true", bridge);
		AssertEx.Contains("Hh60Controller.DedicatedPickupAvailable(false", bridge);
		AssertEx.Contains("Hh60Controller.TryGetLocalRaid", bridge);
		AssertEx.False(bridge.Contains("Chainloader", StringComparison.Ordinal));
		string plugin = ReadSource("SamSWAT.FireSupport/FireSupportPlugin.cs");
		AssertEx.Contains("AddComponent<TscHh60Visual.Hh60Controller>().Initialize(Directory, Logger)", plugin);
		string csproj = ReadSource("SamSWAT.FireSupport/SamSWAT.FireSupport.Core.csproj");
		AssertEx.Contains("extras/hh60-visual/src/*.cs", csproj);
	}

	[RegressionTest]
	private static void PhoneAndStoreShowTheCoveredExtractionAsAHelicopterService()
	{
		AssertEx.Contains("new HelicopterEscortService(", ReadSource("SamSWAT.FireSupport/Unity/FireSupportController.cs"));
		string native = ReadSource("SamSWAT.FireSupport/Unity/UavPhoneScreenRenderer.Native.cs");
		AssertEx.True(PhoneServiceMenu.Rows(ESupportType.Extract, true).SequenceEqual(
			new[] { ESupportType.Extract, ESupportType.PriorityExfil, ESupportType.Escort, ESupportType.Fulton }));
		AssertEx.Contains("PhoneServiceMenu.Rows(current, Integration.FultonBridge.IsInstalled)", native);
		AssertEx.Contains("ESupportType.Escort => \"helicopter_escort\"", native);
		AssertEx.Contains("ESupportType.Escort => \"EXTRACTION / HH-60 DOOR GUN COVER\"", native);
		string phone = ReadSource("SamSWAT.FireSupport/Unity/UavPhoneScreenRenderer.cs");
		AssertEx.Contains("ESupportType.Escort => \"COVERED EXTRACTION\"", phone);
		AssertEx.Contains("ESupportType.Escort => \"Authorize a covered pickup. Aim to mark the LZ.\"", phone);
		string device = ReadSource("SamSWAT.FireSupport/Unity/UavDeviceController.cs");
		AssertEx.Equal(ESupportType.Escort, PhoneServiceMenu.Rows(ESupportType.Extract, false)[2]);
		AssertEx.Contains("PhoneServiceMenu.Rows(_selectedSupportType, Integration.FultonBridge.IsInstalled)", device);
		AssertEx.Contains("ESupportType.Escort,", Member(ReadSource("SamSWAT.FireSupport/Unity/FireSupportDeployMenu.cs"),
			"private static readonly ESupportType[] s_displayOrder ="));
		AssertEx.Contains("ESupportType.Escort => \"helicopter_escort\"", ReadSource("SamSWAT.FireSupport/Unity/MainMenuPurchaseController.View.cs"));
		AssertEx.Contains("ESupportType.Escort => \"uh60-detail.png\"".Replace("ESupportType.Escort => ", "ESupportType.Extract or ESupportType.PriorityExfil or ESupportType.Escort => "),
			ReadSource("SamSWAT.FireSupport/Unity/MainMenuPurchaseController.Art.cs"));
		string availability = ReadSource("SamSWAT.FireSupport/Unity/FireSupportServiceAvailability.cs");
		AssertEx.Contains("EscortBridge.Status", availability);
		AssertEx.Contains("ESupportType.Escort => DedicatedServices.CoveredPickup || (_serverEscortEnabled ?? GetConfiguredEscortEnabled())", availability);
		foreach (string variant in new[] { "neutral_512", "amber_512", "mask_512" })
		{
			byte[] png = File.ReadAllBytes(Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project", "SamSWAT.FireSupport",
				"CopyToOutput", "assets", "content", "ui", "phone", "icons", variant, "helicopter_escort.png"));
			AssertEx.True(png.Length > 24 && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G', variant);
			int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
			int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
			AssertEx.Equal(512, width, variant);
			AssertEx.Equal(512, height, variant);
		}

		AssertEx.Contains("[\"Escort\", \"extraction\"]", ReadSource("SamSWAT.FireSupport.Server/CopyToOutput/web/presets.mjs"));
		string app = ReadSource("SamSWAT.FireSupport.Server/CopyToOutput/web/app.mjs");
		AssertEx.Contains("pattern: /escort/i", app);
		AssertEx.True(app.IndexOf("key: \"escort\"", StringComparison.Ordinal) < app.IndexOf("key: \"extraction\"", StringComparison.Ordinal),
			"The escort rule must match before the generic extraction rule.");
		AssertEx.Contains("title: \"Covered Pickup\"", app);
		AssertEx.Contains("ESupportType.Escort => \"Escort\",", ReadSource("SamSWAT.FireSupport.Server/FireSupportAuthorizationLedger.cs"));
	}

	private static RaidOpsFireSupportServerConfig ReadSchemaThree()
	{
		string path = Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project", "SamSWAT.FireSupport.Server", "ConfigSources", "tsc-config.schema3.json");
		RaidOpsFireSupportServerConfig config = JsonSerializer.Deserialize<RaidOpsFireSupportServerConfig>(File.ReadAllText(path), s_json)!;
		foreach (string service in config.Prices.Keys) config.ServiceCurrencies.TryAdd(service, "Inherit");
		return config;
	}

	private static string ReadSource(string relative) =>
		File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project", relative));

	private static string Member(string source, string marker)
	{
		int start = source.IndexOf(marker, StringComparison.Ordinal);
		AssertEx.True(start >= 0, $"Missing member {marker}");
		int brace = source.IndexOf('{', start);
		int depth = 1;
		for (int index = brace + 1; index < source.Length; index++)
		{
			if (source[index] == '{') depth++;
			if (source[index] == '}' && --depth == 0) return source[start..(index + 1)];
		}

		throw new RegressionAssertionException($"Unterminated member {marker}");
	}
}
