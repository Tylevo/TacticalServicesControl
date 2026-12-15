using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class PhoneMenuLayoutTests
{
	[RegressionTest]
	private static void PurchaseOpensOnExtractionAndAllVisibleRowsCanChangeTabs()
	{
		AssertEx.Equal(ESupportType.Extract, PhoneServiceMenu.FirstService);
		foreach (bool fulton in new[] { false, true })
		{
			var selected = PhoneServiceMenu.FirstService;
			var seen = new HashSet<ESupportType>();
			foreach (var tab in new[] { ESupportType.Extract, ESupportType.Strafe, ESupportType.Uav })
			{
				AssertEx.Equal(tab, selected);
				var rows = PhoneServiceMenu.Rows(selected, fulton);
				AssertEx.Equal(tab, rows[0]);
				foreach (var row in rows)
				{
					AssertEx.True(seen.Add(row), "each shortcut selects a distinct service");
					AssertEx.True(PhoneServiceMenu.Rows(row, fulton).SequenceEqual(rows), "same rows after inspection");
					var previous = PhoneServiceMenu.AdjacentTab(row, next: false);
					AssertEx.Equal(tab, PhoneServiceMenu.AdjacentTab(previous, next: true));
				}
				selected = PhoneServiceMenu.AdjacentTab(rows[rows.Count - 1], next: true);
			}
			AssertEx.Equal(PhoneServiceMenu.FirstService, selected);
			AssertEx.Equal(fulton ? 9 : 8, seen.Count);
			AssertEx.Equal(fulton, seen.Contains(ESupportType.Fulton));
		}
		AssertEx.Equal(ESupportType.Fulton, PhoneServiceMenu.Rows(ESupportType.Extract, true)[3]);
		AssertEx.Equal(ESupportType.Mortar, PhoneServiceMenu.Rows(ESupportType.Strafe, true)[2]);
		AssertEx.Equal(ESupportType.FocusedSweep, PhoneServiceMenu.Rows(ESupportType.Uav, true)[1]);
	}

	[RegressionTest]
	private static void PurchasePhoneUsesEquipAsBootAndSkipsIntermediateScreens()
	{
		string folder = Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "project", "SamSWAT.FireSupport", "Unity");
		string controller = File.ReadAllText(Path.Combine(folder, "UavDeviceController.cs"));
		string native = File.ReadAllText(Path.Combine(folder, "UavPhoneScreenRenderer.Native.cs"));
		AssertEx.Contains("_selectedSupportType = PhoneServiceMenu.FirstService;", controller);
		AssertEx.Contains("StartPhoneScreen(weaponPrefab, TerraGroupPhoneState.DeployBoot, \"ManualAuthorizationBoot\")", controller);
		AssertEx.Contains("StartPhoneScreen(weaponPrefab, TerraGroupPhoneState.ServiceCategory, \"ManualAuthorization\")", controller);
		AssertEx.False(controller.Contains("TerraGroupPhoneState.Home") || controller.Contains("TerraGroupPhoneState.TacticalServices"),
			"neither boot nor back can lead to a retired screen");
		AssertEx.Contains("NativeButton(layout, \"Close\"", native);
		AssertEx.Contains("PhonePointerActionKind.Close", native);
	}

	[RegressionTest]
	private static void PhoneTypeFitsNavigationCurrencyAndLiveLabels()
	{
		var art = ClientContentTests.Content.Ui;
		var metrics = new UplinkTypeMetrics(art.Open("type.bin"));
		byte[] texture = art.Bytes("type.png");
		AssertEx.Equal(metrics.Width, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(texture.AsSpan(16, 4)));
		AssertEx.Equal(metrics.Height, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(texture.AsSpan(20, 4)));
		var lines = new List<UplinkTypeMetrics.Line>();
		foreach (string title in new[] { "EXTRACTION", "FIRE SUPPORT", "RECON" })
		{
			AssertEx.True(metrics.Supports(UplinkFace.Navigation, title), title);
			float scale = metrics.Fit(title, UplinkFace.Navigation, 27, title == "RECON" ? 130 : 166, 84, .032f, lines);
			AssertEx.Equal(1, lines.Count, "each navigation tab stays on one line");
			AssertEx.Near(27f, scale * metrics.Em, .01f, title);
		}
		foreach (var face in new[] { UplinkFace.Regular, UplinkFace.Bold })
		{
			AssertEx.True(metrics.Supports(face, "₽1,240,000 $10 €20 01:42 [ALT]"), "live currency and keys");
			AssertEx.True(metrics.Get(face, '₽').Width > 0, "rouble sign has visible ink");
			AssertEx.False(metrics.Supports(face, "\u4E00"), "unsupported labels use the Unity font");
			metrics.Fit("UH-60 CARGO TRANSFER", face, 24, 235, 140, -.022f, lines);
			AssertEx.Equal(2, lines.Count, "wrap without losing the first or last word");
			AssertEx.Equal(0, lines[0].Start);
			AssertEx.Equal("UH-60 CARGO TRANSFER".Length, lines[1].End);
			float scale = metrics.Fit("₽1,240,000", face, 24, 167, 64, -.022f, lines);
			AssertEx.Near(24f, scale * metrics.Em, .01f, "wallet price");
		}
	}

	[RegressionTest]
	private static void GraphiteIsTheDefaultOnNewAndExistingInstalls()
	{
		var palette = UplinkColors.For(default);
		AssertEx.Equal("graphite", palette.Backdrop);
		AssertEx.Equal(0xE3E6E8, palette.Accent);
		AssertEx.Equal(palette, UplinkColors.For((UplinkScreenStyle)999));
		string settings = File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project", "SamSWAT.FireSupport", "PluginSettings.cs"));
		AssertEx.True(System.Text.RegularExpressions.Regex.IsMatch(settings,
			"\"Uplink palette\",\\s*UplinkScreenStyle.Graphite,"), "separate from the v9 display preference");
	}

	[RegressionTest]
	private static void EachPhonePaletteHasArtworkAndLegibleActionLabels()
	{
		static double Channel(int value)
		{
			double x = (value & 255) / 255d;
			return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
		}
		static double Luminance(int rgb) =>
			.2126 * Channel(rgb >> 16) + .7152 * Channel(rgb >> 8) + .0722 * Channel(rgb);
		static double Contrast(int light, int dark) => (Luminance(light) + .05) / (Luminance(dark) + .05);

		var art = ClientContentTests.Content.Ui;
		foreach (string component in new[] { "tsc", "selection", "edge", "up" })
			AssertEx.True(art.Contains(component + ".png"), component);
		foreach (var style in Enum.GetValues<UplinkScreenStyle>())
		{
			var palette = UplinkColors.For(style);
			AssertEx.True(art.Contains(palette.Backdrop + ".png"), style + " dial");
			AssertEx.True(Contrast(palette.Accent, palette.Background) >= 4.5, style + " action button");
			AssertEx.True(Contrast(palette.Accent, palette.Selection) >= 4.5, style + " selected service price");
			AssertEx.True(Contrast(palette.Muted, palette.Panel) >= 4.5, style + " secondary labels");
		}
	}

	[RegressionTest]
	private static void EveryOwnedServiceHasADistinctReachableCell()
	{
		AssertEx.Equal(9, PhoneMenuLayout.MaxEntries, "all services including the optional ninth one");
		foreach (bool wrist in new[] { false, true })
		for (int count = 1; count <= PhoneMenuLayout.MaxEntries; count++)
		for (int i = 0; i < count; i++)
		{
			var cell = PhoneMenuLayout.Entry(wrist, count, i);
			AssertEx.True(cell.X >= 32 && cell.X + cell.Width <= (wrist ? 992 : 544), "phone side margins");
			AssertEx.True(cell.Y >= (wrist ? 139 : 152) - 0.01f &&
				cell.Y + cell.Height <= (wrist ? 469 : 917) + 0.01f, "no overlap with status or footer controls");
			AssertEx.True(cell.Height >= 59 && cell.Width >= 476, "minimum target size");
			for (int j = 0; j < i; j++)
			{
				var previous = PhoneMenuLayout.Entry(wrist, count, j);
				AssertEx.True(previous.Y + previous.Height < cell.Y ||
					(previous.Y == cell.Y && previous.X + previous.Width < cell.X), "row-major numbering with a gap");
			}
		}
	}

	[RegressionTest]
	private static void WristMenusShareBuyOrientationButKeepTheStandaloneHudCrop()
	{
		string Read(string name) => File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project", "SamSWAT.FireSupport", "Unity", name + ".cs"));
		string controller = Read("UavDeviceController");
		string menus = Read("UavPhoneScreenRenderer.Menus");
		string renderer = Read("UavPhoneScreenRenderer");
		AssertEx.Contains("_phoneScreen.UseWristMenuLayout = UsesWristMenu;", controller);
		AssertEx.Contains("i < PhoneMenuLayout.MaxEntries", controller);
		AssertEx.Contains("out _deployGroup, portrait: !wrist", menus);
		AssertEx.Contains("PhoneMenuLayout.Entry(wrist, entries.Count, i)", menus);
		AssertEx.Contains("AddPointerRegion(layout.State, layout.Root, layout.R(x, y, w, h)", menus);
		AssertEx.Contains("RegisterPointerRoot(state, root, portrait);", Read("UavPhoneScreenRenderer.Native"));
		AssertEx.Contains("layout.R(32, 100, size, size)", menus);
		AssertEx.True(32 + PhoneMenuLayout.RadarSize < 524 && 100 + PhoneMenuLayout.RadarSize < 576, "square fits beside telemetry");
		AssertEx.Contains("RadarHudPlotX, RadarHudPlotTop, RadarHudPlotSize, RadarHudPlotSize", renderer);
	}
}
