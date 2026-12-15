using BepInEx.Configuration;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class UplinkBinding
{
	internal static KeyboardShortcut Primary => PluginSettings.OpenUplinkKey?.Value ?? KeyboardShortcut.Empty;
	internal static KeyboardShortcut Radar => PluginSettings.OpenUavRadarKey?.Value ?? KeyboardShortcut.Empty;
	internal static KeyboardShortcut Deploy => PluginSettings.OpenDeployKey?.Value ?? KeyboardShortcut.Empty;
	internal static string AnswerLabel => Label(Primary.MainKey != KeyCode.None ? Primary : Radar);
	internal static string DeployLabel => Label(Deploy.MainKey != KeyCode.None ? Deploy : Primary);

	internal static string Label(KeyboardShortcut binding)
	{
		if (binding.MainKey == KeyCode.None) return "F12";
		string text = binding.ToString().ToUpperInvariant();
		// Unity numbers buttons from zero. Use the mouse manufacturer's numbering on the device.
		for (int i = 0; i <= 6; i++) text = text.Replace("MOUSE" + i, "MOUSE " + (i + 1));
		return text;
	}

	// BepInEx's IsPressed rejects unrelated keys, including movement during a scan.
	internal static bool Pressed(KeyboardShortcut binding, bool down = false)
	{
		var key = binding.MainKey;
		if (key == KeyCode.None || !(down ? Input.GetKeyDown(key) : Input.GetKey(key))) return false;
		foreach (var modifier in binding.Modifiers)
			if (!Input.GetKey(modifier)) return false;
		return true;
	}
}
