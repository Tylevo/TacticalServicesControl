using System.Runtime.CompilerServices;

namespace SamSWAT.FireSupport.ArysReloaded;

/// <summary>Retry only a failed save. Never send the same mail again to retry a profile write.</summary>
internal sealed class DeliverySaveRetry
{
	// Unloaded profiles must not keep a live callback, or complete a receipt on
	// behalf of a new profile loaded from an older on-disk snapshot.
	private readonly ConditionalWeakTable<object, Pending> _pending = new();
	private sealed record Pending(Action? Complete);

	internal bool HasPending(object profile) => _pending.TryGetValue(profile, out _);

	internal async Task<bool> SaveAsync(object profile, Func<Task<bool>> save, Action? completeOnRetry = null)
	{
		if (await save()) return true;
		_pending.Add(profile, new Pending(completeOnRetry));
		return false;
	}

	internal async Task<bool> FlushAsync(object profile, Func<Task<bool>> save)
	{
		if (!_pending.TryGetValue(profile, out var pending)) return true;
		if (!await save()) return false;
		if (_pending.Remove(profile)) pending.Complete?.Invoke();
		return true;
	}
}
