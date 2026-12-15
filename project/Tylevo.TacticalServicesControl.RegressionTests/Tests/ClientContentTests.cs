using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class ClientContentTests
{
	private static readonly string Root = Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
		"project", "SamSWAT.FireSupport", "CopyToOutput");
	internal static readonly ClientContent Content = new(Root);

	[RegressionTest]
	private static void PackedUiIncludesLocalAndObservedArt()
	{
		foreach (string asset in new[] { "tsc", "uh60-detail", "fulton-detail", "flight", "up",
			"a10_strafe", "double_pass", "extraction", "focused_sweep", "fulton", "helicopter_escort",
			"mortar_strike", "priority_exfil", "uav_recon", "wallet", "warning", "back", "stock" })
		{
			using var image = Content.Ui.Open(asset + ".png");
			AssertEx.Equal(137, image.ReadByte(), asset);
		}
		AssertEx.Throws<FileNotFoundException>(() => Content.Ui.Open("../type.bin"));
		AssertEx.Throws<FileNotFoundException>(() => Content.Ui.Open("TYPE.bin"));
	}

	[RegressionTest]
	private static void ReconStreamsAreReadOnlyIndependentAndSeekable()
	{
		var bytes = Content.Recon.Bytes("recon.bin");
		bytes[0] = 0;
		using var first = new BinaryReader(Content.Recon.Open("recon.bin"));
		using var second = Content.Recon.Open("recon.bin");
		AssertEx.Equal(0x31435352u, first.ReadUInt32());
		AssertEx.Equal(0L, second.Position);
		AssertEx.False(second.CanWrite);
		AssertEx.True(second.CanSeek);
		AssertEx.Equal((int)'R', second.ReadByte());
	}

	[RegressionTest]
	private static void ClientPacksAreLazyAndRejectForeignContent()
	{
		string missing = Path.Combine(Root, "no-such-pack");
		var empty = new ClientContent(missing);
		AssertEx.Throws<DirectoryNotFoundException>(() => empty.Harness.Open("Grip.wav"));
		var stale = new ClientAssetPack(Path.Combine(Root, "assets", "content", "ui", "tsc_ui.tscdata"),
			new string('0', 64));
		AssertEx.Contains("checksum", AssertEx.Throws<InvalidDataException>(() => stale.Open("type.bin")).Message);
		AssertEx.True(Content.Ui.Contains("type.bin"));
	}
}
