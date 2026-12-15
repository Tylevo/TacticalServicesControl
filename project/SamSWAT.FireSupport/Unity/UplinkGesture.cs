namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal enum UplinkAction { None, Toggle, Peek }

// Only a live scan needs a tap/hold decision. The normal open and close
// actions can run on the key-down frame without a timeout.
internal sealed class UplinkGesture
{
	internal const float HoldSeconds = 0.25f;
	private bool _pending;
	private bool _peeking;
	private float _started;

	internal void Reset() => _pending = _peeking = false;

	internal UplinkAction Read(bool allowed, bool down, bool pressed, bool canPeek, float time)
	{
		if (!allowed)
		{
			Reset();
			return UplinkAction.None;
		}
		if (down && !_pending)
		{
			if (!canPeek || !pressed) return UplinkAction.Toggle;
			_pending = true;
			_started = time;
		}
		if (!_pending) return UplinkAction.None;
		if (!pressed)
		{
			// A stalled frame can skip the point where the hold would have raised Radar.
			bool tap = !_peeking && time - _started < HoldSeconds;
			Reset();
			return tap ? UplinkAction.Toggle : UplinkAction.None;
		}
		if (!_peeking && time - _started >= HoldSeconds) _peeking = true;
		return _peeking ? UplinkAction.Peek : UplinkAction.None;
	}
}
