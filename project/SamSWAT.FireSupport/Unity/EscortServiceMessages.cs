#nullable enable
namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// Local readiness of the Covered pickup assets.
/// </summary>
public enum EscortAddonStatus
{
	Ready,
	NotInstalled,
	TooOld
}

/// <summary>
/// Reason codes and player text for the covered extraction (the Escort service
/// key). This file has no game references, so the regression tests compile it
/// directly.
/// </summary>
public static class EscortServiceMessages
{
	public const string NotInstalled = "EscortAddonNotInstalled";
	public const string TooOld = "EscortAddonTooOld";
	public const string HostOnly = "EscortHostOnly";
	public const string Refused = "EscortRefused";
	public const string Failed = "EscortFailed";
	public const string ServiceDisabled = "ServiceDisabled";

	public static string GetStatusReasonCode(EscortAddonStatus status)
	{
		return status switch
		{
			EscortAddonStatus.NotInstalled => NotInstalled,
			EscortAddonStatus.TooOld => TooOld,
			_ => string.Empty
		};
	}

	/// <summary>Full sentence for the phone detail panel and the Pilot store.</summary>
	public static string GetStatusRestriction(EscortAddonStatus status)
	{
		return status switch
		{
			EscortAddonStatus.NotInstalled => "Covered pickup is missing the HH-60 files. Reinstall the full TSC ZIP.",
			EscortAddonStatus.TooOld => "Covered pickup needs matching TSC files. Update TSC with the full ZIP.",
			_ => string.Empty
		};
	}

	/// <summary>Short upper-case status for list rows.</summary>
	public static string GetStatusShort(EscortAddonStatus status)
	{
		return status switch
		{
			EscortAddonStatus.NotInstalled => "REPAIR TSC",
			EscortAddonStatus.TooOld => "UPDATE TSC",
			_ => string.Empty
		};
	}

	/// <summary>
	/// Player text for a covered extraction that did not start. The detail is
	/// the reason from the local raid check.
	/// </summary>
	public static string DescribeFailure(string? reason, string? detail = null)
	{
		string text = reason switch
		{
			NotInstalled => GetStatusRestriction(EscortAddonStatus.NotInstalled),
			TooOld => GetStatusRestriction(EscortAddonStatus.TooOld),
			HostOnly => "Covered pickup requires a compatible headless server or a raid that you host.",
			Refused => "The door gunners cannot cover a pickup here now.",
			ServiceDisabled => "The covered extraction service is off.",
			_ => "The covered extraction helicopter did not start."
		};
		return string.IsNullOrWhiteSpace(detail) ? text : $"{text} {detail.Trim()}";
	}
}
