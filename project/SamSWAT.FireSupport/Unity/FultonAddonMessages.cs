#nullable enable
namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// The state of the bundled TSC Fulton plugin (Tylevo.TacticalServicesControl.Fulton) on this PC.
/// </summary>
public enum FultonAddonStatus
{
	Ready,
	NotInstalled,
	WrongVersion,
	InitializationFailed
}

/// <summary>
/// Player text for the Fulton Skyhook card when the bundled Fulton plugin is missing or was built for
/// another TSC version. This file has no game references, so the regression tests compile it directly.
/// </summary>
public static class FultonAddonMessages
{
	/// <summary>The add-on's plugin folder (and assembly) name.</summary>
	public const string AddonName = "Tylevo.TacticalServicesControl.Fulton";

	/// <summary>Full sentence for the phone detail panel and the Pilot store.</summary>
	public static string GetStatusRestriction(FultonAddonStatus status)
	{
		return status switch
		{
			FultonAddonStatus.NotInstalled => "Restore the missing Fulton folder from the TSC ZIP.",
			FultonAddonStatus.WrongVersion => "Reinstall the Fulton folder from this TSC build to match the other files.",
			FultonAddonStatus.InitializationFailed => "Fulton could not start. Check BepInEx/LogOutput.log and restore the matching TSC files.",
			_ => string.Empty
		};
	}

	/// <summary>Short upper-case status for list rows and phone cards.</summary>
	public static string GetStatusShort(FultonAddonStatus status)
	{
		return status switch
		{
			FultonAddonStatus.NotInstalled => "FULTON MISSING",
			FultonAddonStatus.WrongVersion => "FULTON MISMATCH",
			FultonAddonStatus.InitializationFailed => "FULTON UNAVAILABLE",
			_ => string.Empty
		};
	}
}
