#nullable enable
using System;
using System.Globalization;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Threading;
using System.Threading.Tasks;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

// The optional interop installs these callbacks only after a dedicated host
// advertises support. A regular Fika client still joins its human host's pickup.
public static class DedicatedServices
{
	// Advertised separately from the base settings. An old host cannot opt in by accident.
	public const int CoveredPickupFlag = 4;
	public static int? EscortCost { get; private set; }
	public static PaymentCurrency? EscortCurrency { get; private set; }
	public static bool CoveredPickup => EscortCost.HasValue && EscortCurrency.HasValue;

	public static string EncodeCoveredPickup(int cost, PaymentCurrency currency) =>
		cost.ToString(CultureInfo.InvariantCulture) + "/" + currency;

	public static void ApplyCoveredPickup(int flags, string? value)
	{
		EscortCost = null;
		EscortCurrency = null;
		if ((flags & CoveredPickupFlag) == 0 || string.IsNullOrEmpty(value) || value!.Length > 24) return;
		string[] fields = value.Split('/');
		if (fields.Length != 2 ||
		    !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int cost) ||
		    !PaymentCurrencyInfo.TryParse(fields[1], out var currency) || currency.ToString() != fields[1]) return;
		EscortCost = cost;
		EscortCurrency = currency;
	}

	public static bool CanAcceptCoveredPickup(bool headlessServer, bool registeredPeer, bool activeCaller,
		bool enabled, bool addonReady) => headlessServer && registeredPeer && activeCaller && enabled && addonReady;

	public static bool Cargo { get; set; }
	public static Func<string, CancellationToken, Task<int>>? Reserve { get; set; }
	public static Action<int>? Release { get; set; }
	public static int Stream { get; set; }
	public static bool CanOrder => Reserve != null;
	public static bool IsCaller => CanOrder && Stream > 0;

	public static void Reset()
	{
		ApplyCoveredPickup(0, null);
		Cargo = false;
		Reserve = null;
		Release = null;
		Stream = 0;
	}
}
