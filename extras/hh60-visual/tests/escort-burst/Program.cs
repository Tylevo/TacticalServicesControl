using System;
using TscHh60Visual;

internal static class Program
{
    private static int _passed;
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        _passed++;
    }

    private static void Accepted(EscortBurstController gun, float now, string target = "hostile-A")
    {
        Check(gun.Tick(now, target, out var expected) && expected == target, "request preserves the settled target");
        gun.RecordResult(now, expected, true);
    }

    private static void SettleCadenceAndCooldown()
    {
        var gun = new EscortBurstController();
        Check(!gun.Tick(0f, "hostile-A", out _), "a newly acquired target cannot fire immediately");
        Check(!gun.Tick(0.59f, "hostile-A", out _), "same target must settle continuously");
        Accepted(gun, 0.6f);
        Check(gun.AcceptedRounds == 1, "accepted round increments exactly once");
        Check(!gun.Tick(0.6f, "hostile-A", out _), "same frame cannot produce a second round");
        Check(!gun.Tick(0.71f, "hostile-A", out _), "second round respects interval");
        Accepted(gun, 0.73f);
        Accepted(gun, 0.86f);
        Check(gun.AcceptedRounds == 3, "one burst contains three accepted rounds");
        Check(!gun.Tick(3.35f, "hostile-A", out _), "cooldown starts after the last accepted round");
        Check(!gun.Tick(3.37f, "hostile-A", out _), "next burst starts a fresh aim settle after cooldown");
        Accepted(gun, 3.98f);
    }

    private static void NoCatchUpOrUnacknowledgedRounds()
    {
        var gun = new EscortBurstController();
        gun.Tick(0f, "hostile-A", out _);
        Check(gun.Tick(20f, "hostile-A", out var target), "a long frame can request one round");
        Check(!gun.Tick(20f, "hostile-A", out _), "unacknowledged request cannot be repeated in the same frame");
        Check(!gun.Tick(21f, "hostile-A", out _), "unacknowledged request cannot produce another round later");
        gun.RecordResult(21f, target, true);
        Check(!gun.Tick(21f, "hostile-A", out _), "overdue cadence does not burst after delayed acknowledgement");
        Check(!gun.Tick(21.11f, "hostile-A", out _), "interval is measured from actual acceptance");
        Accepted(gun, 40f);
        Check(!gun.Tick(40f, "hostile-A", out _), "another long frame still produces only one attempt");
        Check(gun.AcceptedRounds == 2, "missed simulation time never creates extra ammunition");
    }

    private static void TargetChangesAndLoss()
    {
        var gun = new EscortBurstController();
        gun.Tick(0f, "hostile-A", out _);
        Check(!gun.Tick(0.5f, "hostile-B", out _), "switching targets resets settling");
        Check(!gun.Tick(1f, "hostile-B", out _), "new target cannot inherit old target settle time");
        Accepted(gun, 1.11f, "hostile-B");
        Check(!gun.Tick(1.12f, "hostile-C", out _), "switching during a burst stops it immediately");
        Check(!gun.Tick(1.8f, "hostile-C", out _), "retargeting cannot bypass partial-burst cooldown");
        Check(!gun.Tick(3.63f, "hostile-C", out _), "changed target starts its settle after aborted burst cooldown");
        Accepted(gun, 4.24f, "hostile-C");
        Check(!gun.Tick(4.25f, null, out _), "loss of eligibility stops the burst");
        Check(!gun.Tick(7f, "hostile-C", out _), "reacquisition after cooldown still needs a fresh settle");
        Check(!gun.Tick(7.59f, "hostile-C", out _), "lost target's old settle time cannot carry forward");
        Accepted(gun, 7.61f, "hostile-C");
    }

    private static void SuspensionAndFailure()
    {
        foreach (var reason in new[] { "permission off", "pause", "UI open", "transit", "departure", "obstructed flight" })
        {
            var gun = new EscortBurstController();
            gun.Tick(0f, "hostile-A", out _);
            Accepted(gun, 0.6f);
            gun.Suspend(0.61f);
            gun.Suspend(0.61f); // A paused scaled clock is valid.
            Check(!gun.Tick(10f, "hostile-A", out _), reason + " clears settle state despite elapsed cooldown");
            Accepted(gun, 10.61f);
            Check(gun.AcceptedRounds == 2, reason + " preserves session accounting");
        }
        var failed = new EscortBurstController();
        failed.Tick(0f, "hostile-A", out _);
        Check(failed.Tick(0.6f, "hostile-A", out var target), "first round reaches fresh safety check");
        failed.RecordResult(0.6f, target, false);
        Check(failed.AcceptedRounds == 0, "failed safety/emission consumes no round allowance");
        Check(!failed.Tick(0.61f, "hostile-A", out _), "failed burst cannot immediately retry");
        Check(!failed.Tick(3.09f, "hostile-A", out _), "failed attempt imposes full cooldown");
        Check(!failed.Tick(3.11f, "hostile-A", out _), "failed burst gets a fresh aim after cooldown");
        Accepted(failed, 3.72f);
        Check(failed.Tick(3.85f, "hostile-A", out target), "second burst round reaches safety check");
        failed.RecordResult(3.85f, target, false);
        Check(failed.AcceptedRounds == 1, "a failed later burst round does not advance allowance");
        Check(!failed.Tick(4f, "hostile-A", out _), "failure aborts the incomplete burst");
    }

    private static void ExactTargetResultsAndInvalidTime()
    {
        var wrong = new EscortBurstController();
        wrong.Tick(0f, "hostile-A", out _);
        wrong.Tick(0.6f, "hostile-A", out _);
        wrong.RecordResult(0.6f, "hostile-B", false);
        Check(!wrong.Tick(100f, "hostile-A", out _), "mismatched target acknowledgement permanently fails closed");
        Check(wrong.AcceptedRounds == 0, "refused mismatched result does not consume allowance");
        var stale = new EscortBurstController();
        stale.Tick(0f, "hostile-A", out _);
        stale.Tick(0.6f, "hostile-A", out var oldTarget);
        stale.Suspend(0.6f);
        stale.RecordResult(0.6f, oldTarget, false);
        Check(!stale.Tick(50f, "hostile-A", out _), "late result cannot resurrect a suspended pending burst");
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f })
        {
            var gun = new EscortBurstController();
            Check(!gun.Tick(invalid, "hostile-A", out _), "invalid time never requests a shot");
            Check(!gun.Tick(10f, "hostile-A", out _), "invalid clock cannot resume a live burst");
        }
        var reversed = new EscortBurstController();
        reversed.Tick(5f, "hostile-A", out _);
        Check(!reversed.Tick(4f, "hostile-A", out _), "backward scaled time resets eligibility without firing");
        Check(!reversed.Tick(6f, "hostile-A", out _), "reversed time requires a new settle instead of catch-up fire");
        Accepted(reversed, 6.61f);
        var empty = new EscortBurstController();
        foreach (var target in new[] { null, "", "  " })
            Check(!empty.Tick(0f, target, out _), "absent target never starts a burst");
        var changedPending = new EscortBurstController();
        changedPending.Tick(0f, "hostile-A", out _);
        changedPending.Tick(0.6f, "hostile-A", out _);
        Check(!changedPending.Tick(0.61f, "hostile-B", out _), "target change cancels an outstanding request");
        Check(!changedPending.Tick(1.3f, "hostile-B", out _), "canceled request enforces cooldown");
    }

    private static void AimGenerationAndClockRebase()
    {
        var gun = new EscortBurstController();
        Check(gun.AimGeneration == 0 && gun.TargetId == null, "idle gun has no invented aim generation or target");
        Check(!gun.Tick(100f, "hostile-A", out _), "first generation cannot fire even at a large initial timestamp");
        Check(gun.AimGeneration == 1 && gun.TargetId == "hostile-A", "aim generation exposes its exact target before settling");
        Check(!gun.Tick(100.3f, "hostile-A", out _) && gun.AimGeneration == 1, "stable settling does not replace the aim offset");
        Accepted(gun, 100.61f);
        Check(gun.AimGeneration == 1, "first fire never introduces a new aim offset");
        Accepted(gun, 100.74f);
        Accepted(gun, 100.87f);
        Check(!gun.Tick(101f, "hostile-A", out _) && gun.AimGeneration == 1, "cooldown does not create the next offset early");
        Check(!gun.Tick(150f, "hostile-A", out _) && gun.AimGeneration == 2,
            "large gap after cooldown creates only a new generation, never its first shot");
        Check(!gun.Tick(150.59f, "hostile-A", out _), "new offset receives a full settle interval");
        Accepted(gun, 150.61f);
        gun.Suspend(150.62f);
        Check(gun.TargetId == null && gun.AimGeneration == 2, "suspension clears target while keeping generation monotonic");
        for (int i = 1; i <= 40; i++) gun.Suspend(150.62f + i * 0.1f);
        Check(!gun.Tick(154.63f, "hostile-A", out _) && gun.AimGeneration == 3,
            "repeated suspended frames do not extend cooldown forever");
        Accepted(gun, 155.24f);

        gun.Tick(1f, "hostile-A", out _);
        Check(gun.AcceptedRounds == 5 && gun.TargetId == null, "clock rewind clears targeting but preserves all accepted rounds");
        Check(!gun.Tick(3.49f, "hostile-A", out _) && gun.AimGeneration == 3,
            "clock rewind preserves partial-burst cooldown duration");
        Check(!gun.Tick(3.51f, "hostile-A", out _) && gun.AimGeneration == 4,
            "rebased cooldown can finish without waiting for the old absolute clock");
        Accepted(gun, 4.12f);

        var unknownAccepted = new EscortBurstController();
        unknownAccepted.Tick(0f, "hostile-A", out _);
        unknownAccepted.Tick(0.6f, "hostile-A", out _);
        unknownAccepted.RecordResult(0.6f, "wrong-target", true);
        Check(unknownAccepted.AcceptedRounds == 1 && !unknownAccepted.Tick(20f, "hostile-A", out _),
            "an accepted mismatched result consumes allowance and disables further requests");
    }

    private static void SessionCapAndIndependentGuns()
    {
        var left = new EscortBurstController();
        var right = new EscortBurstController();
        float now = 0f;
        left.Tick(now, "hostile-A", out _);
        int attempts = 0;
        for (int frame = 1; frame <= 3000; frame++)
        {
            now = frame * 0.1f;
            if (!left.Tick(now, "hostile-A", out var target)) continue;
            attempts++;
            left.RecordResult(now, target, true);
        }
        Check(attempts == EscortBurstController.SessionRoundLimit && left.AcceptedRounds == 60,
            "continuous valid tracking stops at exactly sixty accepted rounds");
        Check(left.LimitReached, "round cap is observable for diagnostics");
        left.Suspend(now);
        Check(!left.Tick(now + 100f, "hostile-B", out _), "target change and suspension never reset session cap");
        Check(right.AcceptedRounds == 0 && !right.LimitReached, "each gun has an independent session allowance");
        right.Tick(0f, "hostile-B", out _);
        Accepted(right, 0.6f, "hostile-B");
        Check(right.AcceptedRounds == 1 && left.AcceptedRounds == 60, "one exhausted gun does not prevent the other gun from firing");
    }

    private static void ConfiguredRoundLimit()
    {
        var gun = new EscortBurstController(5);
        Check(gun.RoundLimit == 5, "a configured limit is kept");
        float now = 0f;
        gun.Tick(now, "hostile-A", out _);
        int attempts = 0;
        for (int frame = 1; frame <= 3000; frame++)
        {
            now = frame * 0.1f;
            if (!gun.Tick(now, "hostile-A", out var target)) continue;
            attempts++;
            gun.RecordResult(now, target, true);
        }
        Check(attempts == 5 && gun.AcceptedRounds == 5 && gun.LimitReached, "continuous tracking stops at the configured limit");
        Check(new EscortBurstController(0).RoundLimit == EscortBurstController.MinRoundLimit, "a zero limit is raised to the minimum");
        Check(new EscortBurstController(-7).RoundLimit == EscortBurstController.MinRoundLimit, "a negative limit is raised to the minimum");
        Check(new EscortBurstController(99999).RoundLimit == EscortBurstController.MaxRoundLimit, "a huge limit is lowered to the maximum");
        Check(new EscortBurstController().RoundLimit == EscortBurstController.SessionRoundLimit, "the default stays the original sixty-round test budget");
        var escort = new EscortBurstController(200);
        now = 0f;
        escort.Tick(now, "hostile-A", out _);
        int rounds = 0;
        for (int frame = 1; frame <= 20000; frame++)
        {
            now = frame * 0.1f;
            if (!escort.Tick(now, "hostile-A", out var target)) continue;
            rounds++;
            escort.RecordResult(now, target, true);
        }
        Check(rounds == 200 && escort.AcceptedRounds == 200, "the escort default of 200 rounds per gun is exact");
    }

    private static void SuppressionProfile()
    {
        var profile = EscortBurstProfile.Suppression;
        Check(profile.Valid && profile.Settle == 0.8f && profile.Interval == 0.1f && profile.Cooldown == 2.0f && profile.Rounds == 6,
            "the covered extraction profile has a 0.8 s settle, six rounds 0.1 s apart and a 2 s pause");
        Check(EscortBurstProfile.Escort.Settle == EscortBurstController.SettleSeconds &&
              EscortBurstProfile.Escort.Interval == EscortBurstController.RoundIntervalSeconds &&
              EscortBurstProfile.Escort.Cooldown == EscortBurstController.CooldownSeconds &&
              EscortBurstProfile.Escort.Rounds == EscortBurstController.RoundsPerBurst, "the escort profile keeps the patrol timing");
        Check(new EscortBurstController().Profile.Rounds == 3 && new EscortBurstController(40).Profile.Settle == 0.6f,
            "the old constructors keep the escort profile");
        var gun = new EscortBurstController(150, profile);
        Check(gun.RoundLimit == 150 && gun.Profile.Rounds == 6, "a suppression gun keeps its limit and profile");
        Check(!gun.Tick(0f, "hostile-A", out _), "a new target first settles");
        Check(!gun.Tick(0.79f, "hostile-A", out _), "the suppression settle is 0.8 s");
        // Rounds 0.101 s apart: just after each 0.1 s interval, without float rounding doubt.
        for (int round = 0; round < 6; round++) Accepted(gun, 0.8f + round * 0.101f);
        Check(gun.AcceptedRounds == 6, "one burst has six rounds");
        Check(!gun.Tick(1.4f, "hostile-A", out _) && !gun.Tick(3.29f, "hostile-A", out _), "the pause lasts 2 s after the last round (1.305 s)");
        Check(!gun.Tick(3.31f, "hostile-A", out _) && !gun.Tick(4.1f, "hostile-A", out _), "the next burst settles again");
        Accepted(gun, 4.12f);
        Check(gun.AcceptedRounds == 7, "the next burst starts after its settle");
        var refused = new EscortBurstController(150, profile);
        refused.Tick(0f, "hostile-A", out _);
        Check(refused.Tick(0.8f, "hostile-A", out var expected), "a round is requested after the settle");
        refused.RecordResult(0.8f, expected, false);
        Check(!refused.Tick(2.79f, "hostile-A", out _), "a refused round pauses the gun for the full 2 s");
        foreach (var bad in new[] { new EscortBurstProfile(0f, 0.1f, 2f, 6), new EscortBurstProfile(0.8f, float.NaN, 2f, 6),
                     new EscortBurstProfile(0.8f, 0.1f, -1f, 6), new EscortBurstProfile(0.8f, 0.1f, 2f, 0), default(EscortBurstProfile) })
        {
            bool threw = false;
            try { new EscortBurstController(150, bad); } catch (ArgumentOutOfRangeException) { threw = true; }
            Check(threw && !bad.Valid, "a bad burst profile is refused");
        }
    }

    private static void DoorGunSettingsAndProfile()
    {
        var d = DoorGunSettings.Default;
        Check(d.Rpm == 592f && Math.Abs(d.Interval - 60f / 592f) < 1e-6f && d.BurstMin == 25 && d.BurstMax == 45 && d.Pause == 2f &&
              d.Settle == 0.6f && d.Spread == 2f && d.Damage == 1f && d.WalkIn == 3.5f && d.AimError == 1.2f && d.WalkOnto,
            "the door gun defaults (long bursts, walking fire)");
        Check(Math.Abs(DoorGunFire.LoopPitch(592f) - 1f) < 0.002f, "592 rpm plays the NSV fire loop at its own pitch (the rounds keep its beat)");
        Check(DoorGunFire.LoopPitch(5000f) == 1.3f && DoorGunFire.LoopPitch(10f) == 0.7f && DoorGunFire.LoopPitch(float.NaN) == 1f, "the loop pitch stays natural");
        var odd = new DoorGunSettings(float.NaN, 30, 4, -1f, 99f, 50f, 0f);
        Check(odd.Rpm == DoorGunFire.DefaultRpm && odd.BurstMin == 4 && odd.BurstMax == 30 && odd.Pause == DoorGunFire.MinPause &&
              odd.Settle == DoorGunFire.MaxSettle && odd.Spread == DoorGunFire.MaxSpread && odd.Damage == DoorGunFire.MinDamage, "bad settings are clamped");
        var oddWalk = new DoorGunSettings(592f, 25, 45, 2f, 0.6f, 2f, 1f, -3f, 99f, false);
        Check(oddWalk.WalkIn == DoorGunFire.MinWalkIn && oddWalk.AimError == DoorGunFire.MaxAimError && !oddWalk.WalkOnto &&
              new DoorGunSettings(592f, 25, 45, 2f, 0.6f, 2f, 1f, float.NaN, float.NaN).WalkIn == DoorGunFire.DefaultWalkIn,
            "bad walk settings are clamped; near-miss mode is kept");
        var profile = d.Profile;
        Check(profile.Valid && profile.Rounds == 25 && profile.RoundsMax == 45 && profile.Cooldown == 2f && profile.CooldownJitter == DoorGunFire.PauseJitter,
            "the settings build a valid burst profile");
        Check(!new EscortBurstProfile(0.6f, 0.1f, 1.6f, 10, 9, 0f).Valid && !new EscortBurstProfile(0.6f, 0.1f, 1.6f, 10, 101, 0f).Valid &&
              new EscortBurstProfile(0.6f, 0.1f, 1.6f, 25, 100, 0f).Valid &&
              !new EscortBurstProfile(0.6f, 0.1f, 1.6f, 10, 18, 1f).Valid, "a longest burst below the shortest, too long, or full jitter is refused");
    }

    private static void RandomBurstLengthsAndPauses()
    {
        var gun = new EscortBurstController(2000, DoorGunSettings.Default.Profile, new Random(7));
        var lengths = new System.Collections.Generic.List<int>();
        var pauses = new System.Collections.Generic.List<float>();
        float now = 0f, lastRound = -1f; int inBurst = 0;
        for (int frame = 0; frame < 200000 && lengths.Count < 50; frame++)
        {
            now = frame * 0.01f;
            if (!gun.Tick(now, "hostile-A", out var target)) continue;
            if (inBurst == 0 && lastRound >= 0f) pauses.Add(now - lastRound);
            gun.RecordResult(now, target, true);
            inBurst++;
            lastRound = now;
            if (!gun.InBurst) { lengths.Add(inBurst); inBurst = 0; }
        }
        int min = int.MaxValue, max = 0; foreach (int l in lengths) { min = Math.Min(min, l); max = Math.Max(max, l); }
        Check(lengths.Count == 50 && min == 25 && max == 45, "bursts draw 25 to 45 rounds: " + min + "-" + max);
        float pmin = float.MaxValue, pmax = 0f; foreach (float p in pauses) { pmin = Math.Min(pmin, p); pmax = Math.Max(pmax, p); }
        // Pause 2.0 s +-25 % (1.5-2.5 s), then the 0.6 s settle, measured at 10 ms frames.
        Check(pmin >= 2.1f - 0.02f && pmax <= 3.1f + 0.03f && pmax - pmin > 0.6f, "pauses vary between 1.5 and 2.5 s before the settle: " + pmin + "-" + pmax);
    }

    private static void HoldsKeepABurstShortHoldsOnly()
    {
        var gun = new EscortBurstController(500, DoorGunSettings.Default.Profile, new Random(3));
        gun.Tick(0f, "hostile-A", out _);
        Accepted(gun, 0.6f);
        Check(gun.InBurst, "a burst is under way after its first round");
        Check(gun.Tick(0.71f, "hostile-A", out var held), "the second round is requested");
        gun.RecordHold(0.71f, held);
        Check(gun.InBurst && gun.AcceptedRounds == 1, "a hold keeps the burst and fires nothing");
        Check(gun.Tick(0.72f, "hostile-A", out var again), "the held round is asked again at once");
        gun.RecordResult(0.72f, again, true);
        Check(gun.InBurst && gun.AcceptedRounds == 2, "the burst goes on after the barrel is back");
        Check(gun.Tick(0.83f, "hostile-A", out var late), "a later round is requested");
        gun.RecordHold(1.4f, late);
        Check(!gun.InBurst && gun.Status == "Barrel did not come back on aim; burst ended", "a hold past the 0.6 s limit ends the burst");
        Check(!gun.Tick(1.5f, "hostile-A", out _), "and the gun pauses");
        var settling = new EscortBurstController(500, DoorGunSettings.Default.Profile, new Random(3));
        settling.Tick(0f, "hostile-A", out _);
        Check(settling.Tick(0.6f, "hostile-A", out var first), "the first round after the settle is requested");
        settling.RecordHold(0.6f, first);
        Check(settling.Tick(0.62f, "hostile-A", out var first2), "a first round held at the end of the settle is asked again");
        settling.RecordResult(0.62f, first2, true);
        Check(settling.AcceptedRounds == 1, "and fires when the barrel is on aim");
        var bad = new EscortBurstController(500, DoorGunSettings.Default.Profile);
        bad.Tick(0f, "hostile-A", out _);
        bad.Tick(0.6f, "hostile-A", out _);
        bad.RecordHold(0.6f, "hostile-B");
        Check(!bad.Tick(5f, "hostile-A", out _) && bad.Status == "Disabled after an unmatched round hold", "an unmatched hold disables the gun");
    }

    private static void SpreadConeAndVoices()
    {
        var rng = new Random(11);
        var barrel = new GunVector(0.3f, -0.4f, 0.866f).Normalized();
        double worst = 0, sum = 0;
        for (int i = 0; i < 20000; i++)
        {
            var d = DoorGunFire.Disperse(barrel, 0.6f, rng.NextDouble(), rng.NextDouble());
            double angle = Math.Acos(Math.Max(-1.0, Math.Min(1.0, GunVector.Dot(d, barrel)))) * 180.0 / Math.PI;
            worst = Math.Max(worst, angle); sum += angle;
            if (Math.Abs(d.Length() - 1f) > 1e-4f) Check(false, "a spread direction is a unit vector");
        }
        Check(worst <= 0.6001 && worst > 0.55, "every round stays inside the 0.6 degree cone: " + worst.ToString("0.0000"));
        Check(sum / 20000 > 0.35 && sum / 20000 < 0.45, "rounds fill the cone's disc evenly (mean 0.4 degrees): " + (sum / 20000).ToString("0.000"));
        var straight = DoorGunFire.Disperse(barrel, 0f, 0.9, 0.3);
        Check(Math.Abs(GunVector.Dot(straight, barrel) - 1f) < 1e-6f, "no spread: the round leaves along the barrel");
        var up = DoorGunFire.Disperse(new GunVector(0f, 1f, 0f), 1f, 0.5, 0.5);
        Check(up.Length() > 0.999f, "a barrel pointing straight up is handled");
        foreach (float distance in new[] { 0f, 30f, 60f, 100f, 140f, 200f, 280f, 360f, 450f, 900f })
        {
            float total = DoorGunFire.VoiceWeight(0, distance) + DoorGunFire.VoiceWeight(1, distance) + DoorGunFire.VoiceWeight(2, distance);
            Check(Math.Abs(total - 1f) < 1e-5f, "the close, distant and far voices add up to one at " + distance + " m");
        }
        Check(DoorGunFire.VoiceWeight(0, 20f) == 1f && DoorGunFire.VoiceWeight(1, 200f) == 1f && DoorGunFire.VoiceWeight(2, 600f) == 1f,
            "close near, distant in the middle, far beyond 450 m");
        Check(Math.Abs(DoorGunFire.LoopStopAfter(60f / 592f) - 1.6f * 60f / 592f) < 1e-6f, "the loop stops 1.6 rounds after the last round");
    }

    private static void WalkAndLoopTiming()
    {
        Check(DoorGunFire.WalkFraction(0f, 3.5f) == 0f && DoorGunFire.WalkFraction(-1f, 3.5f) == 0f && DoorGunFire.WalkFraction(3.5f, 3.5f) == 1f &&
              DoorGunFire.WalkFraction(9f, 3.5f) == 1f, "a walk starts at its first round and ends on the target");
        Check(Math.Abs(DoorGunFire.WalkFraction(1.75f, 3.5f) - 0.75f) < 1e-6f, "a walk eases out: three quarters of the way at half the time");
        Check(DoorGunFire.WalkFraction(float.NaN, 3.5f) == 0f && DoorGunFire.WalkFraction(1f, 0f) == 1f && DoorGunFire.WalkFraction(1f, float.NaN) == 1f,
            "bad walk numbers are safe");
        float last = -1f; bool rising = true;
        for (int i = 0; i <= 40; i++) { float f = DoorGunFire.WalkFraction(i * 0.1f, 3.5f); if (f < last) rising = false; last = f; }
        Check(rising, "a walk never goes back");
        const double length = 1.6222, shot = length / 16;
        Check(Math.Abs(DoorGunFire.NextShotStart(0.05, length) - shot) < 1e-9, "the loop stops at the next shot start");
        Check(Math.Abs(DoorGunFire.NextShotStart(shot, length) - shot) < 1e-9, "a position on a shot start stops there");
        Check(Math.Abs(DoorGunFire.NextShotStart(1.7, length) - 17 * shot) < 1e-9, "a looped position keeps the shot grid");
        Check(DoorGunFire.NextShotStart(0.0, length) == 0.0 && DoorGunFire.NextShotStart(0.5, 0.0) == 0.0 && DoorGunFire.NextShotStart(double.NaN, length) == 0.0,
            "bad loop numbers are safe");
        bool onGrid = true; double lowest = 9, highest = -1; var rng = new Random(5);
        for (int i = 0; i < 2000; i++)
        {
            double at = DoorGunFire.LoopStartAt(length, rng.NextDouble());
            double k = at / shot; if (Math.Abs(k - Math.Round(k)) > 1e-9) onGrid = false;
            lowest = Math.Min(lowest, at); highest = Math.Max(highest, at);
        }
        Check(onGrid && lowest == 0.0 && Math.Abs(highest - 15 * shot) < 1e-9, "each burst starts on one of the loop's 16 shots");
        Check(DoorGunFire.LoopStartAt(length, double.NaN) == 0.0 && DoorGunFire.LoopStartAt(0.0, 0.5) == 0.0, "bad loop start numbers are safe");
    }

    private static void SingleShotBank()
    {
        float cut = DoorGunFire.ShotCutSeconds(60f / 592f);
        Check(cut > 0.045f && cut < 0.055f, "at 592 rpm each shot fades in half a round (" + cut.ToString("0.000") + " s)");
        Check(DoorGunFire.ShotCutSeconds(10f) == 0.15f && DoorGunFire.ShotCutSeconds(0.001f) == 0.04f && Math.Abs(DoorGunFire.ShotCutSeconds(float.NaN) - 0.05f) < 1e-5f,
            "the fade stays between 40 and 150 ms");
        foreach (float rpm in new[] { DoorGunFire.MinRpm, 500f, 592f, 650f, DoorGunFire.MaxRpm })
        {
            float c = DoorGunFire.ShotCutSeconds(60f / rpm);
            Check(c >= 0.04f && c <= 0.15f, "the fade at " + rpm + " rpm stays between 40 and 150 ms (" + c.ToString("0.000") + " s)");
        }
        var rng = new Random(9);
        var seen = new int[4]; int last = -1; bool repeat = false;
        for (int i = 0; i < 4000; i++)
        {
            int pick = DoorGunFire.PickVariant(4, last, rng.NextDouble());
            if (pick == last) repeat = true;
            if (pick < 0 || pick > 3) Check(false, "a variant is in range");
            seen[pick]++; last = pick;
        }
        Check(!repeat, "no shot variant plays twice in a row");
        Check(seen[0] > 800 && seen[1] > 800 && seen[2] > 800 && seen[3] > 800, "every variant plays about as often: " + string.Join(",", seen));
        Check(DoorGunFire.PickVariant(1, 0, 0.7) == 0 && DoorGunFire.PickVariant(0, -1, 0.5) == 0 && DoorGunFire.PickVariant(3, -1, 0.999) == 2 &&
              DoorGunFire.PickVariant(3, 7, double.NaN) == 0, "odd counts and bad numbers are safe");
    }

    private static void SoundOverlap()
    {
        // One distance set per shot, the expected one in each zone.
        foreach (float d in new[] { 0f, 30f, 59f, 90f }) Check(DoorGunFire.ShotSet(d, -1) == 0, "close set at " + d + " m");
        foreach (float d in new[] { 110f, 150f, 250f, 350f }) Check(DoorGunFire.ShotSet(d, -1) == 1, "distant set at " + d + " m");
        foreach (float d in new[] { 380f, 450f, 800f, 2000f }) Check(DoorGunFire.ShotSet(d, -1) == 2, "far set at " + d + " m");
        bool oneSet = true;
        for (float d = 0f; d <= 1200f; d += 5f)
        {
            int s = DoorGunFire.ShotSet(d, -1);
            if (s < 0 || s > 2 || DoorGunFire.VoiceWeight(s, d) + 1e-6f < Math.Max(DoorGunFire.VoiceWeight(0, d), Math.Max(DoorGunFire.VoiceWeight(1, d), DoorGunFire.VoiceWeight(2, d))))
                oneSet = false;
        }
        Check(oneSet, "every distance gives exactly one set, the loudest one");
        Check(DoorGunFire.ShotSet(float.NaN, -1) == 0 && DoorGunFire.ShotSet(float.PositiveInfinity, 1) == 0 && DoorGunFire.ShotSet(50f, 7) == 0,
            "bad distances and sets are safe");

        // Hysteresis: about 10 m past an edge (100 m close/distant, 365 m distant/far) before the set changes.
        Check(DoorGunFire.ShotSet(105f, 0) == 0 && DoorGunFire.ShotSet(112f, 0) == 1, "close holds to about 110 m, then distant");
        Check(DoorGunFire.ShotSet(95f, 1) == 1 && DoorGunFire.ShotSet(88f, 1) == 0, "distant holds back to about 90 m, then close");
        Check(DoorGunFire.ShotSet(370f, 1) == 1 && DoorGunFire.ShotSet(377f, 1) == 2, "distant holds to about 375 m, then far");
        Check(DoorGunFire.ShotSet(360f, 2) == 2 && DoorGunFire.ShotSet(353f, 2) == 1, "far holds back to about 355 m, then distant");
        Check(DoorGunFire.ShotSet(600f, 0) == 2 && DoorGunFire.ShotSet(20f, 2) == 0, "a big jump changes the set at once");
        int last = -1, changes = 0;
        for (int i = 0; i < 400; i++)
        {
            float d = 100f + (i % 2 == 0 ? 4f : -4f); // a gun swaying 4 m either side of the edge
            int s = DoorGunFire.ShotSet(d, last);
            if (last >= 0 && s != last) changes++;
            last = s;
        }
        Check(changes == 0, "a gun swaying near an edge does not jump between sets (" + changes + " changes)");

        // Two guns: the later burst plays at about 0.6 while the other fired within half a second.
        Check(DoorGunFire.Duck(false, true) == 1f && DoorGunFire.Duck(false, false) == 1f, "a lone gun plays at full volume");
        Check(Math.Abs(DoorGunFire.Duck(true, true) - 0.6f) < 1e-6f, "the later of two guns plays at 0.6 (about 4.4 dB quieter)");
        Check(DoorGunFire.Duck(true, false) == 1f, "the earlier of two guns stays at full volume");
        Check(DoorGunFire.OtherGunActive(10f, 9.6f) && !DoorGunFire.OtherGunActive(10f, 9.4f) && !DoorGunFire.OtherGunActive(10f, float.NaN),
            "the other gun counts for half a second after its last round");
        Check(DoorGunFire.StartedLater(5f, 0, 4f, 1) && !DoorGunFire.StartedLater(4f, 1, 5f, 0), "the gun that started later is the quieter one");
        Check(DoorGunFire.StartedLater(5f, 1, 5f, 0) && !DoorGunFire.StartedLater(5f, 0, 5f, 1), "an equal start always picks the same gun");

        // Volume settings: clamped, defaults on bad values, distant applies to the distant and far sets only.
        Check(DoorGunFire.SoundVolume(-1f) == 0f && DoorGunFire.SoundVolume(9f) == 1.5f && DoorGunFire.SoundVolume(float.NaN) == 1f &&
              DoorGunFire.SoundVolume(0.8f) == 0.8f, "Sound volume clamps to 0-1.5 (bad values: 1)");
        Check(DoorGunFire.DistantVolume(-1f) == 0f && DoorGunFire.DistantVolume(9f) == 1.5f && DoorGunFire.DistantVolume(float.PositiveInfinity) == 0.7f,
            "Distant sound volume clamps to 0-1.5 (bad values: 0.7)");
        Check(DoorGunFire.SetVolume(0, 1f, 0.7f) == 1f && Math.Abs(DoorGunFire.SetVolume(1, 1f, 0.7f) - 0.7f) < 1e-6f &&
              Math.Abs(DoorGunFire.SetVolume(2, 0.5f, 0.7f) - 0.35f) < 1e-6f, "the distant volume applies to the distant and far sets only");
    }

    private static void Main()
    {
        SettleCadenceAndCooldown();
        NoCatchUpOrUnacknowledgedRounds();
        TargetChangesAndLoss();
        SuspensionAndFailure();
        ExactTargetResultsAndInvalidTime();
        AimGenerationAndClockRebase();
        SessionCapAndIndependentGuns();
        ConfiguredRoundLimit();
        SuppressionProfile();
        DoorGunSettingsAndProfile();
        RandomBurstLengthsAndPauses();
        HoldsKeepABurstShortHoldsOnly();
        SpreadConeAndVoices();
        WalkAndLoopTiming();
        SingleShotBank();
        SoundOverlap();
        Console.WriteLine(_passed + " automatic burst scheduling checks passed.");
    }
}
