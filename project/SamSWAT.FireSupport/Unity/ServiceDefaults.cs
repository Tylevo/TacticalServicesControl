namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Shared by the server's Balanced preset and the offline client defaults.
internal static class ServiceDefaults
{
	internal const int RequestCooldownSeconds = 180;

	internal const int A10Price = 400_000;
	internal const int DoublePassPrice = 700_000;
	internal const int ExtractionPrice = 325_000;
	internal const int PriorityExfilPrice = 225_000;
	internal const int UavPrice = 150_000;
	internal const int FocusedSweepSeconds = 180;
	internal const int FocusedSweepPrice = 60_000;
	internal const int MortarPrice = 275_000;
	internal const int EscortPrice = 750_000;
	internal const int FultonPrice = 500_000;

	internal const float MinReturnSeconds = 35f;
	internal const float MaxReturnSeconds = 45f;
}
