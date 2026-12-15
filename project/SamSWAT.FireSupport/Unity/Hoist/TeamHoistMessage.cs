using System;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public enum TeamHoistAction { Offer, Claim, Grant, Ride, Depart }

// The caller identifies the original accepted request. The cue identifies the
// current rider. A new turn invalidates all claims left over from the last drop.
public readonly struct TeamHoistMessage
{
	public const int MaxTeam = 64;
	public readonly TeamHoistAction Action;
	public readonly string Caller;
	public readonly int Turn;
	public readonly HoistRideCue Cue;
	public readonly string[] Eligible;

	public TeamHoistMessage(TeamHoistAction action, string caller, int turn, HoistRideCue cue, string[]? eligible = null)
	{
		Action = action;
		Caller = caller;
		Turn = turn;
		Cue = cue;
		Eligible = eligible ?? Array.Empty<string>();
	}

	public bool Valid => Turn > 0 && Cue.Valid && !string.IsNullOrWhiteSpace(Caller) && Caller.Length <= 128
		&& Eligible.Length <= MaxTeam && (Action switch
		{
			TeamHoistAction.Offer => Cue.Phase == HoistPhase.Lowering && Cue.ProfileId == Caller && Eligible.Length > 0,
			TeamHoistAction.Depart => Cue.Phase == HoistPhase.Closed && Cue.ProfileId == Caller,
			TeamHoistAction.Claim or TeamHoistAction.Grant => Cue.Phase == HoistPhase.Ready && Cue.ProfileId != Caller,
			TeamHoistAction.Ride => Cue.Phase != HoistPhase.Lowering && Cue.ProfileId != Caller,
			_ => false
		});
}

public static class TeamHoistSync
{
	public static event Action<TeamHoistMessage>? Sending;
	internal static event Action<TeamHoistMessage>? Received;

	internal static void Send(TeamHoistMessage message)
	{
		if (message.Valid) Sending?.Invoke(message);
	}

	public static void Receive(TeamHoistMessage message)
	{
		if (message.Valid) Received?.Invoke(message);
	}
}
