using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// TSC ships the matching Fulton plugin, art and server items. A damaged or mixed install
/// must still allow other services to run without accepting invalid Fulton purchases.
/// </summary>
internal static class FultonAddonContractTests
{
	private const string CoreRoot = "project/SamSWAT.FireSupport";
	private const string AddonRoot = "project/Tylevo.TacticalServicesControl.Fulton";

	[RegressionTest]
	private static void TscHasNoFultonPickupCode()
	{
		var declaration = new Regex(@"^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|readonly|partial)\s+)*(?:class|struct|enum|interface|record)\s+(Fulton\w*)",
			RegexOptions.Multiline);
		var addonTypes = new HashSet<string>(StringComparer.Ordinal);
		foreach (string file in SourceFiles(AddonRoot))
		{
			foreach (Match match in declaration.Matches(File.ReadAllText(file)))
			{
				addonTypes.Add(match.Groups[1].Value);
			}
		}

		var coreTypes = new HashSet<string>(StringComparer.Ordinal);
		List<string> coreFiles = SourceFiles(CoreRoot).ToList();
		foreach (string file in coreFiles)
		{
			foreach (Match match in declaration.Matches(File.ReadAllText(file)))
			{
				coreTypes.Add(match.Groups[1].Value);
			}
		}

		AssertEx.True(addonTypes.Contains("FultonService") && addonTypes.Contains("FultonSequence") && addonTypes.Contains("FultonSettings"),
			"the pickup, its sequence and its settings are in the add-on");
		foreach (string shared in addonTypes.Intersect(coreTypes))
		{
			AssertEx.True(false, $"{shared} is declared in both TSC and the add-on");
		}

		foreach (string file in coreFiles)
		{
			string code = string.Join("\n", File.ReadAllLines(file).Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
			foreach (string type in addonTypes)
			{
				AssertEx.False(Regex.IsMatch(code, $@"\b{type}\b"), $"{Path.GetFileName(file)} uses the add-on's {type}");
			}
		}
	}

	[RegressionTest]
	private static void TscAsksTheAddonOnlyThroughTheBridge()
	{
		AssertEx.Contains("if (FultonBridge.TryCreateService(out FireSupportService fulton))", Read(CoreRoot + "/Unity/FireSupportController.cs"));
		string availability = Read(CoreRoot + "/Unity/FireSupportServiceAvailability.cs");
		AssertEx.Contains("return FultonBridge.RestrictionReason;", availability, "checked before any purchase or deployment can charge");
		AssertEx.Contains("return FultonBridge.RestrictionStatus;", availability);
		AssertEx.Contains("ESupportType.Fulton => _serverFultonEnabled ?? FultonBridge.ConfiguredEnabled,", availability);
		AssertEx.Contains("ESupportType.Fulton => FultonBridge.ConfiguredCost,", Read(CoreRoot + "/Unity/FireSupportPayment.cs"));
		AssertEx.Contains("GetEnabled(snapshot, key, FultonBridge.ConfiguredEnabled)", Read(CoreRoot + "/Unity/FireSupportServerConfigClient.cs"));
		AssertEx.Contains("FultonBridge.ResetForRaidBoundary(\"raid disposed\");", Read(CoreRoot + "/Patches/GameWorldDisposePatch.cs"));

		string bridge = Read(CoreRoot + "/Integration/FultonBridge.cs");
		AssertEx.Contains("if (!string.Equals(builtForTscVersion, ModMetadata.VERSION, StringComparison.Ordinal))", bridge,
			"an add-on from another TSC build is refused");
		AssertEx.Contains("return FultonAddonMessages.GetStatusRestriction(s_status);", bridge, "no add-on: the card is locked");
		AssertEx.Contains("\"The TSC Fulton plugin did not answer.\"", bridge, "an add-on that fails locks the card too");

		string plugin = Read(CoreRoot + "/FireSupportPlugin.cs");
		AssertEx.False(plugin.Contains("Fulton", StringComparison.Ordinal), "TSC starts nothing of the Fulton");
		string csproj = Read(CoreRoot + "/SamSWAT.FireSupport.Core.csproj");
		AssertEx.Contains("<InternalsVisibleTo Include=\"Tylevo.TacticalServicesControl.Fulton\" />", csproj);
		AssertEx.False(csproj.Contains("ProjectReference", StringComparison.Ordinal), "TSC does not build against the add-on");
	}

	[RegressionTest]
	private static void TheAddonRegistersFirstAndStopsWhenTscRefusesIt()
	{
		string plugin = Read(AddonRoot + "/FultonAddonPlugin.cs");
		AssertEx.Contains("[BepInPlugin(FultonBridge.AddonGuid, \"Tylevo-TacticalServicesControlFulton\", ModMetadata.VERSION)]", plugin);
		AssertEx.Contains("[BepInDependency(ModMetadata.GUID, ModMetadata.VERSION)]", plugin, "loads after the matching TSC core");
		AssertBefore(plugin, "LegacyPluginSettings.Import(this);", "FultonSettings.Initialize(Config);");
		AssertBefore(plugin, "if (!FultonBridge.AcceptBuild(addon, global::SamSWAT.FireSupport.ArysReloaded.ModMetadata.VERSION))",
			"FultonSettings.Initialize(Config);");
		AssertBefore(plugin, "FultonSettings.Initialize(Config);", "manager.EnablePatch(patch);");
		AssertBefore(plugin, "manager.EnablePatch(patch);", "FultonBridge.SetReady(addon);");
		AssertEx.Contains("manager.DisablePatch(applied.Pop());", plugin);
		AssertEx.Contains("new FultonInteractionPatch()", plugin);
		foreach (string file in SourceFiles(AddonRoot + "/Patches"))
		{
			foreach (Match patch in Regex.Matches(File.ReadAllText(file), @"class\s+(\w+)\s*:\s*ModulePatch\b"))
				AssertEx.Contains($"new {patch.Groups[1].Value}()", plugin, "every required patch participates in startup");
		}
		string refused = Between(plugin, "if (!FultonBridge.AcceptBuild(", "FultonSettings.Initialize(Config);");
		AssertEx.Contains("return;", refused, "a refused build starts no settings, patches or tools");

		string csproj = Read(AddonRoot + "/Tylevo.TacticalServicesControl.Fulton.csproj");
		AssertEx.Contains("<AssemblyName>Tylevo.TacticalServicesControl.Fulton</AssemblyName>", csproj);
		AssertEx.Contains("<ProjectReference Include=\"..\\SamSWAT.FireSupport\\SamSWAT.FireSupport.Core.csproj\">", csproj);
		AssertEx.Contains("Tylevo.TacticalServicesControl.Fulton.csproj", Read("SamSWAT.FireSupport.ArysReloaded.sln"),
			"the Workshop builds the add-on with the TSC solution");

		foreach (string file in new[] { "/Fulton/FultonPropLibrary.cs", "/Fulton/FultonKitIcon.cs" })
		{
			string source = Read(AddonRoot + file);
			AssertEx.Contains("FultonAddonPlugin.Directory ?? string.Empty", source, "the props come from the add-on's own folder");
			AssertEx.False(source.Contains("FireSupportPlugin.Directory", StringComparison.Ordinal), file);
		}
	}

	[RegressionTest]
	private static void TheCardIsLockedWithoutTheAddon()
	{
		AssertEx.Equal("Restore the missing Fulton folder from the TSC ZIP.", FultonAddonMessages.GetStatusRestriction(FultonAddonStatus.NotInstalled));
		AssertEx.Contains("this TSC build", FultonAddonMessages.GetStatusRestriction(FultonAddonStatus.WrongVersion));
		AssertEx.Equal(string.Empty, FultonAddonMessages.GetStatusRestriction(FultonAddonStatus.Ready));
		foreach (FultonAddonStatus status in new[] { FultonAddonStatus.NotInstalled, FultonAddonStatus.WrongVersion })
		{
			string text = FultonAddonMessages.GetStatusShort(status);
			AssertEx.True(text.Length is > 0 and <= 20 && text == text.ToUpperInvariant(), $"short status '{text}' fits a store row");
		}

		AssertEx.Equal(string.Empty, FultonAddonMessages.GetStatusShort(FultonAddonStatus.Ready));
		AssertEx.Equal(18, (int)ESupportType.Fulton);
	}

	[RegressionTest]
	private static void StandardPackageContainsTheCompleteFultonPluginBesideCore()
	{
		string root = PilotPolicyTestFixture.RepositoryRoot;
		using JsonDocument list = JsonDocument.Parse(Read(AddonRoot + "/package-files.json"));
		JsonElement mirror = list.RootElement.GetProperty("mirror");
		AssertEx.Equal("BepInEx/plugins/Tylevo.TacticalServicesControl.Fulton", list.RootElement.GetProperty("installRoot").GetString());
		AssertEx.Equal(AddonRoot + "/CopyToOutput", mirror.GetProperty("source").GetString());
		string[] listed = mirror.GetProperty("files").EnumerateArray().Select(file => file.GetString() ?? string.Empty)
			.OrderBy(name => name, StringComparer.Ordinal).ToArray();
		string copy = Path.Combine(root, "project", "Tylevo.TacticalServicesControl.Fulton", "CopyToOutput");
		string[] present = Directory.GetFiles(copy, "*", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(copy, path).Replace('\\', '/'))
			.OrderBy(name => name, StringComparer.Ordinal).ToArray();
		AssertEx.SequenceEqual(present, listed, "every add-on file is listed, and every listed file exists");
		AssertEx.True(listed.Contains("assets/content/fulton/fulton_props.json"), "the props");
		AssertEx.Equal("BepInEx/plugins/Tylevo.TacticalServicesControl.Fulton/Tylevo.TacticalServicesControl.Fulton.dll",
			list.RootElement.GetProperty("buildArtifact").GetProperty("destination").GetString());

		string allowlist = Read("tools/package-layout.allowlist.json");
		using JsonDocument package = JsonDocument.Parse(allowlist);
		string installRoot = list.RootElement.GetProperty("installRoot").GetString()!;
		JsonElement shipped = package.RootElement.GetProperty("mirrors").EnumerateArray()
			.Single(m => m.GetProperty("destination").GetString() == installRoot);
		AssertEx.Equal(mirror.GetProperty("source").GetString(), shipped.GetProperty("source").GetString());
		AssertEx.SequenceEqual(listed, shipped.GetProperty("files").EnumerateArray()
			.Select(f => f.GetString()!).OrderBy(f => f, StringComparer.Ordinal).ToArray(), "all Fulton assets beside the DLL");
		JsonElement artifact = list.RootElement.GetProperty("buildArtifact");
		JsonElement bundled = package.RootElement.GetProperty("buildArtifacts").EnumerateArray()
			.Single(a => a.GetProperty("destination").GetString() == artifact.GetProperty("destination").GetString());
		foreach (string key in new[] { "source", "assemblyName" })
		{
			AssertEx.Equal(artifact.GetProperty(key).GetString(), bundled.GetProperty(key).GetString());
		}
		foreach (string card in new[]
		         {
			         "assets/content/ui/phone/icons/neutral_512/fulton.png", "assets/content/ui/phone/icons/amber_512/fulton.png",
			         "assets/content/ui/phone/icons/mask_512/fulton.png", "assets/content/ui/pilot-services/fulton-detail.png"
		         })
		{
			AssertEx.Contains($"\"{card}\"", allowlist, "the card art stays with the phone");
			AssertEx.True(File.Exists(Path.Combine(root, "project", "SamSWAT.FireSupport", "CopyToOutput", card.Replace('/', Path.DirectorySeparatorChar))), card);
		}

		AssertEx.False(Directory.Exists(Path.Combine(root, "project", "SamSWAT.FireSupport", "CopyToOutput", "assets", "content", "fulton")),
			"TSC's plugin folder gets no Fulton props");
	}

	[RegressionTest]
	private static void WithoutTheAddonNoFultonShows()
	{
		string bridge = Read(CoreRoot + "/Integration/FultonBridge.cs");
		AssertEx.Contains("public static bool IsInstalled => s_status != FultonAddonStatus.NotInstalled;", bridge);
		const string check = "Integration.FultonBridge.IsInstalled";
		string native = Read(CoreRoot + "/Unity/UavPhoneScreenRenderer.Native.cs");
		var rows = PhoneServiceMenu.Rows(ESupportType.Extract, fultonInstalled: false);
		AssertEx.True(rows.SequenceEqual(new[] { ESupportType.Extract, ESupportType.PriorityExfil, ESupportType.Escort }),
			"the base family contains exactly the three helicopter services");
		AssertEx.Contains("PhoneServiceMenu.Rows(current, " + check + ")", native, "the selector shows only installed services");
		AssertEx.Contains("PhoneServiceMenu.Rows(_selectedSupportType, " + check + ")",
			Read(CoreRoot + "/Unity/UavDeviceController.cs"), "the number keys use the same installed services");
		AssertEx.Contains("type == ESupportType.Fulton && !" + check, Read(CoreRoot + "/Unity/FireSupportDeployMenu.cs"), "the deploy list");
		AssertEx.Contains("service.Type != ESupportType.Fulton || " + check, Read(CoreRoot + "/Unity/MainMenuPurchaseController.cs"),
			"the main menu store row");
		AssertEx.Contains("ServiceDescriptor[] services = VisibleServices();", Read(CoreRoot + "/Unity/MainMenuPurchaseController.View.cs"));

		// The dashboard shows Fulton fields only when the add-on's kit file is in TSC's server folder.
		string dashboard = Read("project/SamSWAT.FireSupport.Server/FireSupportServerConfigService.cs");
		AssertEx.Contains("FultonAddonInstalled = File.Exists(IOPath.Combine(pathToMod, \"db\", \"CustomItems\", \"FultonKit.json\"));", dashboard);
		AssertEx.Contains("if (s_hideFultonFields && IsFultonSetting(path))", dashboard);
		AssertEx.Contains("GetDashboardSchema() => BuildDashboardSchema(hideFultonFields: !FultonAddonInstalled);", dashboard,
			"one field list for the page, the built-in presets and both preset checks");
		AssertEx.Contains("FireSupportServerConfigService.IsFultonSetting(setting.Name)", Read("project/SamSWAT.FireSupport.Server/FireSupportPresetStore.cs"),
			"an old preset with Fulton values still loads; the values are left out");
	}

	[RegressionTest]
	private static void WorkshopInstallsTheSameFultonComponent()
	{
		using JsonDocument component = JsonDocument.Parse(Read(AddonRoot + "/package-files.json"));
		// Public CI always compares the component to the shipped installation contract.
		using JsonDocument manifest = JsonDocument.Parse(Read("tools/package-layout.allowlist.json"));
		foreach (string item in new[] { "buildArtifact", "mirror", "serverMirror" })
		{
			JsonElement mapping = component.RootElement.GetProperty(item);
			string section = item == "buildArtifact" ? "buildArtifacts" : "mirrors";
			var published = manifest.RootElement.GetProperty(section).EnumerateArray().Single(x =>
				x.GetProperty("source").GetString() == mapping.GetProperty("source").GetString());
			AssertEx.Equal(mapping.GetProperty("destination").GetString(), published.GetProperty("destination").GetString());
			if (item != "buildArtifact")
				AssertEx.True(mapping.GetProperty("files").EnumerateArray().Select(x => x.GetString()).Order()
					.SequenceEqual(published.GetProperty("files").EnumerateArray().Select(x => x.GetString()).Order()),
					"Every Fulton file must be included in the same release directory.");
		}
		// The Workshop's local installer exists only on development machines.
		if (!File.Exists(Path.Combine(PilotPolicyTestFixture.RepositoryRoot, ".workshop", "mod.json"))) return;
		using JsonDocument workshop = JsonDocument.Parse(Read(".workshop/mod.json"));
		var files = workshop.RootElement.GetProperty("install").EnumerateArray()
			.ToDictionary(entry => entry.GetProperty("dst").GetString()!, entry => entry.GetProperty("src").GetString()!);
		foreach (string item in new[] { "buildArtifact", "mirror", "serverMirror" })
		{
			JsonElement mapping = component.RootElement.GetProperty(item);
			string src = mapping.GetProperty("source").GetString()!;
			string dst = mapping.GetProperty("destination").GetString()!;
			if (item != "serverMirror")
			{
				AssertEx.Equal(src, files[dst]);
				continue;
			}

			foreach (JsonElement file in mapping.GetProperty("files").EnumerateArray())
			{
				AssertEx.Equal(src + "/" + file.GetString(), files[dst + "/" + file.GetString()]);
			}
		}
	}

	private static IEnumerable<string> SourceFiles(string relativeRoot)
	{
		string folder = Path.Combine(PilotPolicyTestFixture.RepositoryRoot, relativeRoot.Replace('/', Path.DirectorySeparatorChar));
		return Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Where(path =>
		{
			string relative = Path.GetRelativePath(folder, path).Replace('\\', '/');
			return !relative.StartsWith("bin/", StringComparison.Ordinal) && !relative.StartsWith("obj/", StringComparison.Ordinal) &&
			       !relative.StartsWith("Build/", StringComparison.Ordinal);
		});
	}

	private static void AssertBefore(string source, string first, string second)
	{
		int a = source.IndexOf(first, StringComparison.Ordinal);
		int b = source.IndexOf(second, StringComparison.Ordinal);
		AssertEx.True(a >= 0, $"Missing: {first}");
		AssertEx.True(b >= 0, $"Missing: {second}");
		AssertEx.True(a < b, $"'{first}' must come before '{second}'");
	}

	private static string Between(string source, string start, string end)
	{
		int a = source.IndexOf(start, StringComparison.Ordinal);
		AssertEx.True(a >= 0, $"Missing: {start}");
		int b = source.IndexOf(end, a, StringComparison.Ordinal);
		AssertEx.True(b > a, $"Missing after it: {end}");
		return source[a..b];
	}

	private static string Read(string relative) =>
		File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot, relative.Replace('/', Path.DirectorySeparatorChar))).Replace("\r\n", "\n");
}
