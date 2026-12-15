using System;
using System.Collections.Generic;
using System.Numerics;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>What the pickup knows when it asks whether the suit-up can start now (<see cref="FultonSuitUpPolicy.WhyNot"/>).</summary>
public readonly struct FultonSuitUpCheck
{
	public FultonSuitUpCheck(float now, float earliest, float braceTime, float distanceToSpot, float slideLength, float riseToSpot, float spotFromBrace,
		float attachRadius, string? playerBusy, string? spotBlocked)
	{
		Now = now;
		Earliest = earliest;
		BraceTime = braceTime;
		DistanceToSpot = distanceToSpot;
		SlideLength = slideLength;
		RiseToSpot = riseToSpot;
		SpotFromBrace = spotFromBrace;
		AttachRadius = attachRadius;
		PlayerBusy = playerBusy;
		SpotBlocked = spotBlocked;
	}

	/// <summary>The pickup's clock now, when the balloon is out of the canister, and when the player is braced (seconds).</summary>
	public float Now { get; }
	public float Earliest { get; }
	public float BraceTime { get; }
	/// <summary>How far the player is from the spot beside the kit (horizontally, and up to it), m.</summary>
	public float DistanceToSpot { get; }
	public float RiseToSpot { get; }
	/// <summary>How long the slide to the spot is, round the kit (<see cref="FultonSuitUpPolicy.SlideLength"/>), m: it sets the lead.</summary>
	public float SlideLength { get; }
	/// <summary>How far the spot is from the brace point (horizontally), m, and how far from it the player may be at the brace.</summary>
	public float SpotFromBrace { get; }
	public float AttachRadius { get; }
	/// <summary>What the player is busy with (the uplink, the inventory, prone, in a vehicle), or null.</summary>
	public string? PlayerBusy { get; }
	/// <summary>Why the spot beside the kit cannot be used (no ground, a slope, something in the way), or null.</summary>
	public string? SpotBlocked { get; }
}

/// <summary>
/// When the suit-up (<see cref="FultonDonning"/>) runs in a pickup, pure so the tests pin it down: it starts once
/// the balloon is out of the canister, with the player standing at the kit, only if it
/// can be over before the brace with time to spare; afterwards the player waits at the kit, still held, when the
/// brace is near, and is handed back otherwise (a go-around), wearing the harness.
/// </summary>
public static class FultonSuitUpPolicy
{
	/// <summary>The player may be this far from the spot (horizontally) and this much below or above it for the suit-up to start, m.</summary>
	public const float MaxStartDistance = 2.5f;
	public const float MaxStartRise = 0.8f;
	/// <summary>The slide to the spot, m/s on average, and its longest (round the kit from its far side is about 4 m).</summary>
	public const float SlideSpeed = 2.2f;
	public const float MaxSlideSeconds = 2.0f;
	/// <summary>The timeline starts at least this long after the player is taken (the weapon is put away meanwhile).</summary>
	public const float MinLeadSeconds = 0.6f;
	/// <summary>The suit-up is over at least this long before the brace.</summary>
	public const float BraceMargin = 0.8f;
	/// <summary>After the suit-up the player is held at the kit when the brace is at most this far off; otherwise handed back.</summary>
	public const float HoldForBraceSeconds = 5f;
	/// <summary>The spot must be this well inside the attach radius (the player waits there for the brace).</summary>
	public const float SpotInsideAttach = 0.2f;
	/// <summary>The spot's ground may be this much above or below the kit's, m, and slope this much, degrees.</summary>
	public const float MaxSpotStep = 0.3f;
	public const float MaxSpotSlope = 25f;
	/// <summary>The room the suit-up needs at the spot: a capsule this wide, from this high to this high above the ground (the harness goes up over the head), m.</summary>
	public const float RoomRadius = 0.38f;
	public const float RoomBottom = 0.6f;
	public const float RoomTop = 1.7f;
	/// <summary>The room's middle is this far in front of the spot (the body leans over the canister).</summary>
	public const float RoomForward = 0.1f;

	/// <summary>How long a slide <paramref name="length"/> m long takes (<see cref="SlideLength"/>).</summary>
	public static float SlideSeconds(float length) => Math.Clamp(Math.Max(0f, length) / SlideSpeed, 0f, MaxSlideSeconds);

	/// <summary>From the player being taken to the timeline starting: the slide, and at least <see cref="MinLeadSeconds"/>.</summary>
	public static float LeadSeconds(float slideLength) => Math.Max(MinLeadSeconds, SlideSeconds(slideLength));

	/// <summary>
	/// Where the slide from <paramref name="from"/> to <paramref name="spot"/> is <paramref name="k"/> of the way
	/// (0 to 1), round the kit at <paramref name="kit"/> rather than through it: the way round its middle
	/// turned the shorter way and the distance from it eased, the height eased on its own (Unity axes, world).
	/// </summary>
	public static Vector3 SlidePoint(Vector3 from, Vector3 spot, Vector3 kit, float k)
	{
		k = Math.Clamp(k, 0f, 1f);
		float y = from.Y + (spot.Y - from.Y) * k;
		var a = new Vector2(from.X - kit.X, from.Z - kit.Z);
		var b = new Vector2(spot.X - kit.X, spot.Z - kit.Z);
		float ra = a.Length();
		float rb = b.Length();
		if (ra < 0.05f || rb < 0.05f)
		{
			Vector3 straight = Vector3.Lerp(from, spot, k);
			return new Vector3(straight.X, y, straight.Z);
		}

		float start = MathF.Atan2(a.X, a.Y);
		float turn = MathF.Atan2(b.X, b.Y) - start;
		// The shorter way round (as Unity's LerpAngle: half a turn goes the positive way).
		turn -= 2f * MathF.PI * MathF.Floor(turn / (2f * MathF.PI));
		if (turn > MathF.PI)
		{
			turn -= 2f * MathF.PI;
		}

		float angle = start + turn * k;
		float radius = ra + (rb - ra) * k;
		return new Vector3(kit.X + MathF.Sin(angle) * radius, y, kit.Z + MathF.Cos(angle) * radius);
	}

	/// <summary>The length of the slide (<see cref="SlidePoint"/>), m.</summary>
	public static float SlideLength(Vector3 from, Vector3 spot, Vector3 kit)
	{
		const int steps = 32;
		float length = 0f;
		Vector3 last = from;
		for (int i = 1; i <= steps; i++)
		{
			Vector3 p = SlidePoint(from, spot, kit, i / (float)steps);
			length += Vector3.Distance(last, p);
			last = p;
		}

		return length;
	}

	/// <summary>The earliest the suit-up may start: the balloon has been fired out of the canister and is clear of its mouth (round 20).</summary>
	public static float EarliestStart(float kitDeploySeconds, float balloonRiseSeconds) =>
		FultonBalloonLaunch.ClearOfKitTime(kitDeploySeconds);

	/// <summary>
	/// Whether the harness is drawn as EFT draws what you wear in first person, its shadow only, this frame
	/// (FultonSequence.DrawLine): in first person, out of the kit, while the rig does not draw your body, before the brace;
	/// and from the brace while the rig is still to draw the body (round 12: it waits for the body, which waits for the view
	/// to leave EFT's camera spot in the neck, rather than crossing the lens for the brace's first frames). Where the rig is
	/// not to draw the body (its setting off, no rig, or the rig failed) it is drawn in full from the brace, as before.
	/// </summary>
	public static bool HarnessShadowOnly(bool firstPerson, bool inKit, bool bodyDrawn, bool braced, bool bodyComing) =>
		firstPerson && !inKit && !bodyDrawn && !(braced && !bodyComing);

	/// <summary>When the packed harness shows in the canister: the balloon packed over it has been fired out of the mouth.</summary>
	public static float HarnessShowsAt(float kitDeploySeconds, float balloonRiseSeconds) =>
		FultonBalloonLaunch.ClearOfKitTime(kitDeploySeconds);

	/// <summary>Whether a suit-up taken now (the timeline <paramref name="lead"/> seconds on) is over <see cref="BraceMargin"/> before the brace.</summary>
	public static bool Fits(float now, float lead, float braceTime) => now + lead + FultonDonning.Duration + BraceMargin <= braceTime;

	/// <summary>The latest the suit-up can start with a slide <paramref name="slideLength"/> m long to the spot.</summary>
	public static float LatestStart(float braceTime, float slideLength) => braceTime - BraceMargin - FultonDonning.Duration - LeadSeconds(slideLength);

	/// <summary>
	/// Why the suit-up cannot start now, or null when it can: the checks in the order a player would fix them (where
	/// they are, what their hands are doing, the spot), the time last, as it follows from where they are.
	/// </summary>
	public static string? WhyNot(in FultonSuitUpCheck check)
	{
		if (check.Now < check.Earliest)
		{
			return "the balloon is still in the canister";
		}

		string? here = WhyNotHere(check);
		if (here != null)
		{
			return here;
		}

		float lead = LeadSeconds(check.SlideLength);
		if (!Fits(check.Now, lead, check.BraceTime))
		{
			return $"too late: it takes {FultonDonning.Duration + lead:0.0} s and must be over {BraceMargin:0.0} s before the brace, " +
			       $"{Math.Max(0f, check.BraceTime - check.Now):0.0} s off";
		}

		return null;
	}

	/// <summary>
	/// Round 23: why the player cannot be taken at the kit now for what is not about the time (the suit-up's and the launch
	/// pull's checks, <see cref="FultonLaunchPullPolicy"/>): where they are, what their hands are doing, the spot; or null.
	/// </summary>
	public static string? WhyNotHere(in FultonSuitUpCheck check)
	{
		if (!(check.DistanceToSpot <= MaxStartDistance) || !(Math.Abs(check.RiseToSpot) <= MaxStartRise))
		{
			return $"you are {check.DistanceToSpot:0.0} m from the kit";
		}

		if (check.PlayerBusy != null)
		{
			return check.PlayerBusy;
		}

		if (check.SpotBlocked != null)
		{
			return check.SpotBlocked;
		}

		if (!(check.SpotFromBrace <= check.AttachRadius - SpotInsideAttach))
		{
			return $"the spot beside the kit is {check.SpotFromBrace:0.0} m from the brace point (limit {check.AttachRadius - SpotInsideAttach:0.0} m)";
		}

		return null;
	}

	/// <summary>After the suit-up: whether the player waits at the kit, still held, for a brace <paramref name="braceTime"/> (else they are handed back).</summary>
	public static bool HoldsForBrace(float now, float braceTime) => braceTime - now <= HoldForBraceSeconds;
}

/// <summary>When the player can pull the handle and still raise the balloon in time.</summary>
public static class FultonLaunchPullPolicy
{
	/// <summary>The balloon is on its station at least this long before the brace (the aircraft's line-up, a steady line).</summary>
	public const float RiseMarginSeconds = 2f;

	/// <summary>When the kit launches after a pull whose timeline starts at <paramref name="timelineStart"/>.</summary>
	public static float LaunchAfter(float timelineStart) => timelineStart + FultonLaunchPull.LaunchAfter;

	/// <summary>The earliest the player is taken for the pull: its launch, the shortest lead on, at the kit's own time.</summary>
	public static float EarliestTake(float kitDeploySeconds) =>
		Math.Max(0f, kitDeploySeconds - FultonLaunchPull.LaunchAfter - FultonSuitUpPolicy.MinLeadSeconds);

	/// <summary>The latest the kit may launch for a brace at <paramref name="braceTime"/>.</summary>
	public static float LatestLaunch(float braceTime, float balloonRiseSeconds) => braceTime - balloonRiseSeconds - RiseMarginSeconds;

	/// <summary>Whether a pull taken now, its timeline <paramref name="lead"/> seconds on, launches in time.</summary>
	public static bool Fits(float now, float lead, float braceTime, float balloonRiseSeconds) =>
		LaunchAfter(now + lead) <= LatestLaunch(braceTime, balloonRiseSeconds);

	/// <summary>When the suit-up can follow the pull straight on: once the balloon is clear of the mouth.</summary>
	public static float SuitUpFrom(float timelineStart) => FultonBalloonLaunch.ClearOfKitTime(LaunchAfter(timelineStart));

	/// <summary>
	/// Why the pull cannot start now (null when it can): the kit not open yet for it, or launched by itself already; where the
	/// player is and what they are doing (<see cref="FultonSuitUpPolicy.WhyNotHere"/>); the time last.
	/// </summary>
	public static string? WhyNot(in FultonSuitUpCheck check, float kitDeploySeconds, float balloonRiseSeconds)
	{
		if (check.Now < EarliestTake(kitDeploySeconds))
		{
			return "the kit is not ready for the pull yet";
		}

		string? here = FultonSuitUpPolicy.WhyNotHere(check);
		if (here != null)
		{
			return here;
		}

		float lead = FultonSuitUpPolicy.LeadSeconds(check.SlideLength);
		if (!Fits(check.Now, lead, check.BraceTime, balloonRiseSeconds))
		{
			return $"too late: the balloon would be up {Math.Max(0f, check.BraceTime - LaunchAfter(check.Now + lead) - balloonRiseSeconds):0.0} s " +
			       $"before the brace, and must be up {RiseMarginSeconds:0.0} s before it";
		}

		return null;
	}
}

/// <summary>
/// Round 23: when the clip-in at the kit (<see cref="FultonClipMotion"/>) runs, pure. It follows the suit-up while the player
/// waits at the kit for the brace, timed to be over <see cref="BraceMargin"/> before it (<see cref="LatestStart"/>): from
/// EFT's pose once the suit-up has handed the body back, or, when there is no time for that, straight on from the suit-up's
/// last moment at full weight (<see cref="StraightOn"/>, <see cref="FultonMotionChain"/>). When there is no time even for
/// that, or the player is handed back after the suit-up (the brace far off), the carabiner clips in at the brace as before
/// (FultonClipIn).
/// </summary>
public static class FultonClipInPolicy
{
	/// <summary>The clip-in is over at least this long before the brace.</summary>
	public const float BraceMargin = 0.15f;

	/// <summary>The suit-up hands straight on to the clip-in here: its last moment at full weight (its hands back on the handles).</summary>
	public const float FromSuitUpAt = FultonDonning.Duration - FultonDonning.OutSeconds;

	/// <summary>The latest the clip-in can start for a brace at <paramref name="braceTime"/>.</summary>
	public static float LatestStart(float braceTime) => braceTime - FultonClipMotion.Seconds - BraceMargin;

	/// <summary>Whether a clip-in coming in at <paramref name="now"/> is over in time for a brace at <paramref name="braceTime"/>.</summary>
	public static bool Fits(float now, float braceTime) => now <= LatestStart(braceTime);

	/// <summary>
	/// At the suit-up's hand-over (<see cref="FromSuitUpAt"/>, <paramref name="now"/>): whether the clip-in must go straight on
	/// from it, its latest start coming before the suit-up would have handed the body back to EFT.
	/// </summary>
	public static bool StraightOn(float now, float braceTime) => LatestStart(braceTime) < now + FultonDonning.OutSeconds;
}


internal enum FultonKitAction { None, Launch, Fit, Clip }

/// <summary>Only a successful interaction advances preparation. The plane keeps flying throughout.</summary>
internal static class FultonInteractionPolicy
{
	// A teammate may wait for the caller to finish before walking to the open case.
	// The planner still has to validate the entire circuit and reservation budget.
	internal const float TeamExtraSeconds = 28f;
	// Extra time is for a second wearer. A shorter route still needs both loads.
	internal static IEnumerable<(float ExtraSeconds, bool RequireCase)> DropOptions(bool suitUp, bool hasTeammates)
	{
		if (suitUp && hasTeammates)
		{
			yield return (TeamExtraSeconds, true);
			yield return (18f, true);
		}
		yield return (0f, suitUp);
	}

	internal static float GuestFitLead => Needed(FultonKitAction.Fit, true, 0f) + .5f;
	internal static float GuestClipLead => Needed(FultonKitAction.Clip, true, 0f) + .05f;

	internal static FultonKitAction After(FultonKitAction action, bool hasCase) => action switch
	{
		FultonKitAction.Launch when hasCase => FultonKitAction.Fit,
		FultonKitAction.Launch or FultonKitAction.Fit => FultonKitAction.Clip,
		_ => FultonKitAction.None
	};

	internal static bool PendingAtDecision(FultonKitAction action, float now, float decision) =>
		action != FultonKitAction.None && now >= decision;

	internal static bool InReach(float distanceSquared, float height) =>
		distanceSquared <= 2.5f * 2.5f && Math.Abs(height) <= 1.6f;

	// The broad radius is for availability and warnings. The prompt and
	// acquisition both require feet within reach of the actual authored pose.
	internal const float StanceRadius = .25f;
	internal const float StanceRise = .16f;
	internal static bool AtStance(float horizontalSquared, float height) =>
		horizontalSquared >= 0f && horizontalSquared <= StanceRadius * StanceRadius &&
		Math.Abs(height) <= StanceRise;

	// Compare only yaw. Looking straight down at the case is valid.
	internal static bool FacingTarget(float forwardDot) => forwardDot >= .16f;

	// Once clipped in, use the same small
	// network tolerance on both peers, including on the last brace sample.
	internal static bool InBoardingRange(float distanceSquared, float height) =>
		distanceSquared >= 0f && distanceSquared <= 2.65f * 2.65f && Math.Abs(height) < 1.7f;

	// Never infer attachment from proximity. The first Riding packet can
	// arrive at the catch. Only join while the line is still taking up slack.
	internal static bool CanStartBoarding(bool towing, bool success, float tau, float lift) =>
		!success && float.IsFinite(tau) && (!towing ||
			(tau >= 0f && tau <= Math.Min(.30f, lift)));

	internal static bool HoldSeatForReturn(bool hooked, bool bracing, bool towing, bool nearby, bool inRange) =>
		hooked && bracing && !towing && nearby && !inRange;

	// The unrotated approach belongs to the caller. Each spare has its own
	// quarter turn. Other unoccupied approaches are available too.
	internal static float ClipApproachCost(int bay, int mine, bool occupied, float distance, float rise)
	{
		if (bay < 0 || bay >= 3 || mine < 0 || mine >= 3 || (occupied && bay != mine) ||
		    !(distance >= 0f && AtStance(distance * distance, rise)))
			return float.PositiveInfinity;
		return distance + (bay == mine ? 0f : .08f);
	}

	// Reserve the full cloth clip, including the hands coming off the straps. Allow the player
	// to get back to the canister and interact again before the pilot's break-off decision.
	internal static float Needed(FultonKitAction action, bool hasCase, float riseSeconds)
	{
		const float move = FultonSuitUpPolicy.MaxSlideSeconds;
		const float clip = move + FultonClipMotion.Seconds + .5f;
		const float fit = move + FultonDressing.Last / FultonDressing.Rate + 1f;
		return action switch
		{
			FultonKitAction.Launch => move + Math.Max(FultonLaunchPull.Seconds + 1f + (hasCase ? fit : 0f) + clip,
				FultonLaunchPull.LaunchAfter + riseSeconds + FultonLaunchPullPolicy.RiseMarginSeconds),
			FultonKitAction.Fit => fit + clip,
			FultonKitAction.Clip => clip,
			_ => 0f
		};
	}

	internal static bool CanFinish(FultonKitAction action, bool hasCase, float now, float decision, float riseSeconds) =>
		action != FultonKitAction.None && now + Needed(action, hasCase, riseSeconds) <= decision;
}
