using SamSWAT.FireSupport.ArysReloaded.Unity;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequiresWristPackAttribute : Attribute { }

internal static class WristPackTests
{
	private static readonly Lazy<WristDevicePack> Loaded = new(() =>
		WristDevicePack.OpenFile(Environment.GetEnvironmentVariable("TSC_WRIST_PACK")!, out string problem)
		?? throw new InvalidDataException(problem));
	internal static WristDevicePack Pack => Loaded.Value;

	[RegressionTest]
	private static void AbsentTruncatedAndUntrustedPacksReturnPhoneFallback()
	{
		string root = Path.Combine(Path.GetTempPath(), "tsc-wrist-" + Guid.NewGuid().ToString("N"));
		string path = WristDevicePack.Location(root);
		AssertEx.True(WristDevicePack.Open(root, out _) == null);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		try
		{
			using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
			file.SetLength(12);
			file.Close();
			AssertEx.True(WristDevicePack.Open(root, out var reason) == null && reason.Contains("length"));
			using (var broken = File.OpenWrite(path)) broken.SetLength(WristDevicePack.Length);
			AssertEx.True(WristDevicePack.Open(root, out reason) == null && reason.Contains("checksum"));
		}
		finally
		{
			// Only the temporary fixture owned by this test.
			File.Delete(path);
			foreach (string subdirectory in new[] { "assets/content/ui", "assets/content", "assets", "" })
				Directory.Delete(Path.Combine(root, subdirectory));
		}
	}

	[RegressionTest, RequiresWristPack]
	private static void BothShaderSetsContainThreeBakedRgbaMaps()
	{
		foreach (bool straps in new[] { false, true })
		{
			byte[] color = Pack.Map(straps, 0);
			byte[] normal = Pack.Map(straps, 1);
			byte[] specular = Pack.Map(straps, 2);
			AssertEx.Equal(1024 * 1024 * 4, color.Length);
			AssertEx.Equal(color.Length, normal.Length);
			AssertEx.Equal(color.Length, specular.Length);
			bool glossVaries = false, hasDetail = false;
			for (int i = 0; i < color.Length; i += 4)
			{
				if (normal[i] != 255 || normal[i + 1] != normal[i + 2] || specular[i + 3] != 255)
					throw new InvalidDataException("Wrong packed material channels.");
				glossVaries |= color[i + 3] != color[3];
				hasDetail |= color[i] != color[0];
			}
			AssertEx.True(glossVaries && hasDetail);
		}
	}
}
