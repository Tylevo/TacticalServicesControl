using System;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Only presentation timing travels here. Fika already sends the rider's
// position and stance. A cue must never start an extraction or move a peer.
public readonly struct HoistRideCue
{
	public readonly string RequestId, ProfileId;
	public readonly HoistPhase Phase;
	public readonly float Value;
	public readonly bool Cabin;

	public HoistRideCue(string requestId, string profileId, HoistPhase phase, float value, bool cabin)
	{
		RequestId = requestId;
		ProfileId = profileId;
		Phase = phase;
		Value = value;
		Cabin = cabin;
	}

	public bool Valid => !string.IsNullOrWhiteSpace(RequestId) && !string.IsNullOrWhiteSpace(ProfileId)
		&& RequestId.Length <= 96 && ProfileId.Length <= 128 && (Phase switch
		{
			HoistPhase.Lowering => Value >= .3f && Value <= HoistPolicy.MaxCable,
			HoistPhase.Lifting => Value >= 0f && Value <= HoistPolicy.MaxDepartureHoldSeconds,
			HoistPhase.Ready or HoistPhase.TakingUp or HoistPhase.Aboard or HoistPhase.Closed => Value == 0f,
			_ => false
		});

	public bool CanFollow(HoistPhase? last)
	{
		if (!Valid || last == HoistPhase.Closed || last == HoistPhase.Aboard || Phase == last) return false;
		if (last == null) return Phase != HoistPhase.Aboard;
		return Phase switch
		{
			HoistPhase.Ready => last == HoistPhase.Lowering || last == HoistPhase.TakingUp,
			HoistPhase.TakingUp => last == HoistPhase.Ready,
			HoistPhase.Lifting => last == HoistPhase.TakingUp,
			HoistPhase.Aboard => last == HoistPhase.Lifting,
			HoistPhase.Closed => true,
			_ => false
		};
	}
}

// One clock per watching helicopter. Lost cues must never leave it hovering
// forever. A cancelled clip returns to Ready so another attempt can start.
internal sealed class HoistWatch
{
	private readonly string _request;
	private float _held;
	internal HoistRideCue Cue { get; private set; }
	internal HoistPhase? Phase { get; private set; }
	internal float Elapsed { get; private set; }
	internal float Depth { get; private set; }
	internal float AtTop => Elapsed - Cue.Value;
	internal bool TimedOut => _held >= HoistPolicy.MaxDepartureHoldSeconds || (Phase switch
	{
		HoistPhase.Lowering => Elapsed > HoistPolicy.LowerSeconds(Depth) + 3f,
		HoistPhase.TakingUp => Elapsed > 30f,
		HoistPhase.Lifting => AtTop > HoistBoarding.Duration + 3f,
		_ => false
	});
	internal bool Holds => !TimedOut && (Phase == HoistPhase.Lowering ||
		Phase == HoistPhase.TakingUp || Phase == HoistPhase.Lifting);
	internal bool Complete => Phase == HoistPhase.Aboard;

	internal HoistWatch(string request) => _request = request;

	internal void Apply(HoistRideCue cue)
	{
		if (cue.RequestId != _request || !cue.CanFollow(Phase) ||
		    (Phase.HasValue && cue.ProfileId != Cue.ProfileId)) return;
		if (cue.Phase == HoistPhase.Lowering) Depth = cue.Value;
		Cue = cue;
		Phase = cue.Phase;
		Elapsed = 0f;
	}

	internal void Advance(float dt)
	{
		if (!Phase.HasValue || dt <= 0f || !float.IsFinite(dt)) return;
		if (Holds) _held += dt;
		Elapsed += dt;
	}
}

public static class HoistRideSync
{
	public static event Action<HoistRideCue>? Publishing;
	internal static event Action<HoistRideCue>? Received;

	internal static void Publish(HoistRideCue cue)
	{
		if (cue.Valid) Publishing?.Invoke(cue);
	}

	public static void Receive(HoistRideCue cue)
	{
		if (cue.Valid) Received?.Invoke(cue);
	}
}
