#nullable enable
using System;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public enum ExtractionRoute { Unavailable, Solo, Fika }

internal static class ExtractionRouting
{
	// Absence of an interop callback can mean Fika failed to load. Only an
	// explicitly standalone session is allowed to stop the entire game.
	internal static ExtractionRoute Resolve(bool fikaPresent, Func<bool>? handoff, Action<Exception>? reportFailure = null)
	{
		if (handoff == null)
			return fikaPresent ? ExtractionRoute.Unavailable : ExtractionRoute.Solo;
		try
		{
			return handoff() ? ExtractionRoute.Fika : ExtractionRoute.Unavailable;
		}
		catch (Exception ex)
		{
			reportFailure?.Invoke(ex);
			return ExtractionRoute.Unavailable;
		}
	}
}
