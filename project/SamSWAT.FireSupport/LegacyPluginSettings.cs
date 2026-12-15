using BepInEx;
using System;
using System.IO;

namespace SamSWAT.FireSupport.ArysReloaded;

internal static class LegacyPluginSettings
{
	internal const string PreviousGuid = "com.tylevo.tacticalservicescontrol";

	// BepInEx opens the new GUID's file before Awake. Reload before the first
	// Bind writes defaults, and leave the previous file available for rollback.
	internal static void Import(BaseUnityPlugin plugin)
	{
		var config = plugin.Config;
		string target = config.ConfigFilePath;
		if (File.Exists(target)) return;

		string suffix = plugin.Info.Metadata.GUID.Substring(ModMetadata.GUID.Length);
		string source = Path.Combine(Path.GetDirectoryName(target), PreviousGuid + suffix + ".cfg");
		if (!File.Exists(source)) return;

		try
		{
			File.Copy(source, target, overwrite: false);
			config.Reload();
			FireSupportPlugin.LogSource.LogInfo($"Imported settings from {Path.GetFileName(source)}.");
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			FireSupportPlugin.LogSource.LogWarning($"Could not import {Path.GetFileName(source)}. The original is unchanged. {ex.Message}");
		}
	}
}
