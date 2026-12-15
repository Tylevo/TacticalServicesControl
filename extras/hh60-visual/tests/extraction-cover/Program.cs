using System;
using System.Threading;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using EFT;
using TscHh60Visual;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class Program
{
    private static int _checks;
    private static void Check(bool value, string message) { _checks++; if (!value) throw new Exception(message); }
    private static void Hold(params KeyCode[] keys) { Input.Held.Clear(); foreach (var key in keys) Input.Held.Add(key); }
    private static void Trigger() => Hold(KeyCode.RightControl, KeyCode.PageDown, KeyCode.W);

    private sealed class Fixture : IDisposable
    {
        internal readonly Hh60Controller Plugin;
        internal readonly NativeAircraft Aircraft;
        internal readonly GameObject Main, Point;
        internal Fixture()
        {
            Time.time = 1; Time.deltaTime = .02f; Time.timeScale = 1;
            Application.isFocused = true; Cursor.visible = false; Cursor.lockState = CursorLockMode.Locked;
            Hold();
            EscortBenchBallistics.TotalRounds = 0; EscortBenchBallistics.AllowFire = true;
            EscortBenchTargeting.ThrowOnTick = false; EscortBenchTargeting.AllowShot = true;
            EscortBenchTargeting.Targets[0] = EscortBenchTargeting.Targets[1] = null;
            ExtractionGunVisuals.Ready = true;
            Aircraft = new GameObject("native service aircraft").AddComponent<NativeAircraft>();
            Main = new GameObject("b_vhc_main"); Main.transform.SetParent(Aircraft.transform, false);
            Point = new GameObject("native extraction point");
            Plugin = new GameObject("host").AddComponent<Hh60Controller>(); Plugin.Initialize();
        }
        internal void Request(CancellationToken cancellation = default, bool cargo = false, bool local = true, bool visualOnly = false)
        {
            Aircraft._cancellationToken = cancellation;
            Aircraft._requestSupportType = cargo ? FakeSupportType.PriorityExfil : FakeSupportType.Extract;
            Aircraft._allowLocalServicePoint = local;
            Plugin.Inbound(Aircraft, visualOnly);
        }
        // A TSC covered extraction: the native request type is Escort.
        internal void Covered(CancellationToken cancellation = default, bool visualOnly = false)
        {
            Aircraft._cancellationToken = cancellation;
            Aircraft._requestSupportType = FakeSupportType.Escort;
            Aircraft._allowLocalServicePoint = true;
            Plugin.Inbound(Aircraft, visualOnly);
        }
        internal VisualInstance AddLook() => Aircraft.gameObject.AddComponent<VisualInstance>();
        internal GameObject ShowHh60Guns()
        {
            var visible = new GameObject(TscHh60Visual.Hh60Controller.MarkerName);
            visible.transform.SetParent(Main.transform, false);
            return visible;
        }
        internal void Run(float seconds, float dt = .02f)
        {
            int steps = (int)Math.Round(seconds / dt);
            for (int i = 0; i < steps; i++) Plugin.Tick(dt);
        }
        internal void NativeIntact(string scope) => Check(Aircraft != null && Aircraft.gameObject.activeInHierarchy && Main != null && (Point != null), scope + ": native service objects must remain intact");
        public void Dispose()
        {
            Plugin.Shutdown();
            Check(EscortBenchAircraft.ActiveLoads == 0, "effect iterator must release when cover ends");
            NativeIntact("fixture cleanup");
        }
    }

    public static int Main()
    {
        try
        {
            CoveredExtractionLifecycle();
            CoveredExtractionBurstsAndSafety();
            CoveredExtractionHoldsWhileTheBarrelFollows();
            CoveredExtractionNearMissMode();
            CoveredExtractionSettingsLimitsAndFaults();
            CoveredExtractionLookAndPooling();
            CoveredExtractionAvailability();
            Console.WriteLine("PASS " + _checks + " covered pickup lifecycle checks.");
            Console.WriteLine("Uses substitutes for Unity, EFT, Harmony, targeting, ballistics, donor geometry and effects; live integration remains untested.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void CoveredExtractionLifecycle()
    {
        using var f = new Fixture();
        var look = f.AddLook();
        using var request = new CancellationTokenSource();
        f.Point.SetActive(false); f.Covered(request.Token);
        Check(f.Plugin.Automatic && look.RequestPinned, "a covered request pins the HH-60 look and selects automatic cover");
        f.Plugin.Tick();
        Check(f.Plugin.Targeting == null && !f.Plugin.Failed && EscortBenchBallistics.TotalRounds == 0,
            "automatic cover waits for the visible HH-60 door guns without the manual settings");
        f.ShowHh60Guns(); f.Plugin.Tick();
        var left = f.Plugin.Targeting; var right = f.Plugin.RightTargeting;
        Check(left != null && right != null && left.FixedGun == 0 && right.FixedGun == 1, "each door gun gets its own independent targeting");
        Check(left.Marker == TscHh60Visual.Hh60Controller.MarkerName && right.Marker == TscHh60Visual.Hh60Controller.MarkerName && f.Plugin.Guns == null,
            "covered cover uses the HH-60 guns, not the added UH-60 guns");
        Check(f.Plugin.Presentation.WeaponsOnly && f.Plugin.Presentation.Marker == TscHh60Visual.Hh60Controller.MarkerName, "effects bind the same HH-60 guns");
        Check(left.HullMotionSpeed == 80f && right.HullMotionSpeed == 80f, "both guns use the inbound hull motion bound");
        var doorGun = DoorGunSettings.Default;
        Check(f.Plugin.Burst(0).Profile.Rounds == DoorGunFire.DefaultBurstMin && f.Plugin.Burst(0).Profile.RoundsMax == DoorGunFire.DefaultBurstMax &&
              f.Plugin.Burst(1).Profile.Settle == DoorGunFire.DefaultSettle && Math.Abs(f.Plugin.Burst(1).Profile.Interval - doorGun.Interval) < 1e-6f,
            "both guns use the door gun settings' burst timing");
        Check(left.Spread == DoorGunFire.DefaultSpread && right.Spread == DoorGunFire.DefaultSpread, "both guns use the door gun spread");
        Trigger(); f.Run(3f);
        Check(EscortBenchBallistics.TotalRounds == 0 && left.ShotRequests == 0, "no visible hostile means no round, also with the manual trigger held");
        Hold();
        EscortBenchTargeting.Targets[0] = "hostile-A";
        f.Run(.5f);
        Check(EscortBenchBallistics.TotalRounds == 0 && left.HasAim && left.Walking, "a new burst first settles on its walking aim");
        // The settle (0.6 s), then one burst of 25-45 rounds (0.12 s apart at these 0.02 s frames: at most 5.3 s).
        int waited = 0;
        while ((EscortBenchBallistics.TotalRounds == 0 || f.Plugin.Burst(0).InBurst) && waited++ < 400) f.Plugin.Tick(.02f);
        int first = EscortBenchBallistics.TotalRounds;
        Check(first >= DoorGunFire.DefaultBurstMin && first <= DoorGunFire.DefaultBurstMax && f.Plugin.RoundsFired(0) == first &&
              f.Plugin.RoundsFired(1) == 0, "one suppressive burst of " + first + " rounds from the left gun only");
        Check(f.Plugin.Presentation.Flashes == first && f.Plugin.Presentation.Sounds == first, "every accepted round has a flash and a sound");
        f.Point.SetActive(true); f.Plugin.Begin(f.Aircraft, f.Point, request.Token);
        Check(f.Plugin.Targeting == left && f.Plugin.RightTargeting == right && left.HullMotionSpeed == 70f && right.HullMotionSpeed == 70f,
            "arrival keeps both guns and restores the hover motion bound");
        // The pause (at least 1.5 s) and the next settle (0.6 s) come before the next burst.
        f.Run(1.2f);
        Check(EscortBenchBallistics.TotalRounds == first, "the burst pause and the next settle come before the next burst");
        // The longest pause (2.5 s) and the settle end 3.1 s after the burst.
        f.Run(2.2f);
        Check(EscortBenchBallistics.TotalRounds > first, "the next burst follows after the pause");
        EscortBenchTargeting.Targets[1] = "hostile-B";
        waited = 0;
        while ((f.Plugin.RoundsFired(1) == 0 || f.Plugin.Burst(1).InBurst) && waited++ < 400) f.Plugin.Tick(.02f);
        Check(f.Plugin.RoundsFired(1) >= DoorGunFire.DefaultBurstMin && f.Plugin.RoundsFired(1) <= DoorGunFire.DefaultBurstMax,
            "the right gun fires its own burst at its own target: " + f.Plugin.RoundsFired(1));
        Check(f.Plugin.Presentation.GunSounds[1] == f.Plugin.RoundsFired(1), "the right gun's rounds play on its own voice");
        f.Plugin.End(new GameObject("another point"));
        Check(f.Plugin.Targeting == left && !left.Disposed, "an unrelated landing point does not end the cover");
        f.Plugin.End(f.Point);
        Check(left.Disposed && right.Disposed && !f.Plugin.HasRuntime && !f.Plugin.Automatic && f.Plugin.Point == null,
            "departure ends the cover for both guns");
        int rounds = EscortBenchBallistics.TotalRounds;
        f.Run(3f);
        Check(EscortBenchBallistics.TotalRounds == rounds, "no round after departure");
        Check(look.RequestPinned, "the HH-60 look stays until the next request of the pooled aircraft");
        f.NativeIntact("covered extraction");
    }

    private static void CoveredExtractionHoldsWhileTheBarrelFollows()
    {
        using var f = new Fixture(); f.AddLook(); f.ShowHh60Guns();
        f.Covered(); f.Plugin.Tick();
        EscortBenchTargeting.Targets[0] = "hostile-A";
        int waited = 0;
        while (!f.Plugin.Burst(0).InBurst && waited++ < 600) f.Plugin.Tick();
        Check(f.Plugin.Burst(0).InBurst, "a burst is under way");
        int before = EscortBenchBallistics.TotalRounds;
        // A short tracking hold (the barrel following the aim, 0.04 s): the burst goes on.
        EscortBenchTargeting.TrackingRefusal = true; f.Plugin.Tick(); f.Plugin.Tick();
        EscortBenchTargeting.TrackingRefusal = false;
        Check(f.Plugin.Burst(0).InBurst, "a short tracking hold keeps the burst going: " + f.Plugin.Burst(0).Status);
        f.Run(.3f);
        Check(EscortBenchBallistics.TotalRounds > before, "the burst fires on after the hold");
        while (!f.Plugin.Burst(0).InBurst && waited++ < 1200) f.Plugin.Tick();
        // A long hold (1 s, longer than DoorGunFire.HoldLimitSeconds): the burst ends and the gun pauses.
        EscortBenchTargeting.TrackingRefusal = true; f.Run(1f); EscortBenchTargeting.TrackingRefusal = false;
        Check(!f.Plugin.Burst(0).InBurst, "a long tracking hold ends the burst: " + f.Plugin.Burst(0).Status);
    }

    private static void CoveredExtractionBurstsAndSafety()
    {
        using var f = new Fixture(); f.AddLook(); f.ShowHh60Guns();
        // A long run of 25-45 round bursts: room for all of it (the setting's maximum).
        f.Covered(); f.Plugin.Tick();
        var left = f.Plugin.Targeting;
        EscortBenchTargeting.Targets[0] = "hostile-A";
        f.Run(40f);
        Check(left.FiredOffsets.Count >= 150, "the left gun keeps firing long bursts at a visible hostile: " + left.FiredOffsets.Count);
        bool walking = true;
        foreach (bool w in left.FiredWalking) walking &= w;
        Check(walking, "every round of the covered extraction uses the walking aim");
        var bursts = new System.Collections.Generic.List<System.Collections.Generic.List<SuppressionOffset>>();
        for (int i = 0; i < left.FiredOffsets.Count; i++)
        {
            if (i == 0 || left.FiredBurst[i] != left.FiredBurst[i - 1]) bursts.Add(new System.Collections.Generic.List<SuppressionOffset>());
            bursts[bursts.Count - 1].Add(left.FiredOffsets[i]);
        }
        Check(bursts.Count >= 5, "the gun fires burst after burst: " + bursts.Count);
        bool lengths = true, starts = true, walkedIn = true, closer = true; int longOnes = 0, onBody = 0;
        var sizes = new System.Collections.Generic.List<int>();
        for (int b = 0; b < bursts.Count; b++)
        {
            var burst = bursts[b]; sizes.Add(burst.Count);
            if (b < bursts.Count - 1 && (burst.Count < DoorGunFire.DefaultBurstMin || burst.Count > DoorGunFire.DefaultBurstMax)) lengths = false;
            float l0 = burst[0].Length;
            if (l0 < SuppressionAim.WalkStartMinimum - 1e-3f || l0 > SuppressionAim.WalkStartMaximum + 1e-3f) starts = false;
            // Round k leaves 0.12 k s after the first (0.02 s frames): the walk is done by round 30 (3.5 s).
            if (burst.Count >= 31) { longOnes++; if (burst[burst.Count - 1].Length > DoorGunFire.DefaultAimError + 1e-3f) walkedIn = false; }
            if (burst.Count >= 10 && burst[burst.Count - 1].Length >= l0) closer = false;
            foreach (var o in burst) if (SuppressionAim.InBodyBox(o)) onBody++;
        }
        Check(lengths, "every complete burst is " + DoorGunFire.DefaultBurstMin + "-" + DoorGunFire.DefaultBurstMax + " rounds: " + string.Join(",", sizes));
        Check(starts, "each burst starts 1.2-2.8 m from the chest (dirt near the target first)");
        Check(longOnes > 0 && walkedIn, "a long burst ends within the aim error of the chest (" + longOnes + " long bursts)");
        Check(closer, "each burst walks closer to the target");
        Check(onBody > 0, "walking fire covers the body for part of the bursts, so it can kill: " + onBody + " rounds");
        Check(f.Plugin.Presentation.GunSounds[0] == left.FiredOffsets.Count && f.Plugin.Presentation.GunSounds[2] == 0,
            "each left round plays on the left gun's own voice");
        int fired = EscortBenchBallistics.TotalRounds;
        Application.isFocused = false; Cursor.visible = true; Cursor.lockState = CursorLockMode.None;
        f.Run(4f);
        Check(EscortBenchBallistics.TotalRounds > fired, "the gunners keep firing while the player is in a menu or out of focus");
        Application.isFocused = true; Cursor.visible = false; Cursor.lockState = CursorLockMode.Locked;
        fired = EscortBenchBallistics.TotalRounds; int suspends = left.Suspends;
        Time.timeScale = 0; f.Run(2f);
        Check(EscortBenchBallistics.TotalRounds == fired && left.Suspends > suspends && !left.HasAim, "a paused game suspends both guns");
        Time.timeScale = 1; f.Plugin.Tick(.3f);
        Check(EscortBenchBallistics.TotalRounds == fired, "an unusable long frame fires nothing");
        f.Run(4f);
        Check(EscortBenchBallistics.TotalRounds > fired, "fire resumes after the pause with a fresh settle");
        fired = EscortBenchBallistics.TotalRounds;
        EscortBenchTargeting.AllowShot = false; f.Run(4f);
        Check(EscortBenchBallistics.TotalRounds == fired, "a refused safety check fires nothing");
        EscortBenchTargeting.AllowShot = true; EscortBenchBallistics.AllowFire = false; f.Run(4f);
        Check(EscortBenchBallistics.TotalRounds == fired && f.Plugin.Presentation.Flashes == fired,
            "a refused projectile has no effects and no count");
        EscortBenchBallistics.AllowFire = true; f.Run(4f);
        Check(EscortBenchBallistics.TotalRounds > fired, "fire resumes when the checks pass again");
        EscortBenchTargeting.Targets[0] = null; f.Run(1f); fired = EscortBenchBallistics.TotalRounds; f.Run(4f);
        Check(EscortBenchBallistics.TotalRounds == fired && !left.HasAim, "a target that is no longer visible stops the burst");
        EscortBenchTargeting.Targets[0] = "hostile-C"; f.Run(.5f);
        Check(EscortBenchBallistics.TotalRounds == fired && left.HasAim && left.AimTarget == "hostile-C", "a new target first gets a new settle");
    }

    // Every setting the add-on binds (all its source files, not only those compiled here): BepInEx throws on a section or key
    // with = \n \t \\ " ' [ ], and a throw in Awake leaves the whole add-on inactive (2026-12-10: "the game's gun mixer").
    private static void CoveredExtractionNearMissMode()
    {
        var saved = TscHh60Visual.Hh60Controller.DoorGun;
        try
        {
            TscHh60Visual.Hh60Controller.DoorGun = new DoorGunSettings(592f, 25, 45, 2f, 0.6f, 2f, 1f, walkOnto: false);
            using var f = new Fixture(); f.AddLook(); f.ShowHh60Guns();
            f.Covered(); f.Plugin.Tick();
            var left = f.Plugin.Targeting;
            EscortBenchTargeting.Targets[0] = "hostile-A";
            f.Run(25f);
            Check(left.FiredOffsets.Count >= 60, "near-miss mode fires bursts: " + left.FiredOffsets.Count);
            bool allowed = true, still = true;
            for (int i = 0; i < left.FiredOffsets.Count; i++)
            {
                var o = left.FiredOffsets[i];
                if (left.FiredWalking[i] || !SuppressionAim.Allowed(o) || SuppressionAim.InBodyBox(o)) allowed = false;
                if (i > 0 && left.FiredBurst[i] == left.FiredBurst[i - 1] &&
                    (o.Side != left.FiredOffsets[i - 1].Side || o.Up != left.FiredOffsets[i - 1].Up)) still = false;
            }
            Check(allowed, "near-miss mode never aims at the body box");
            Check(still, "a near-miss burst keeps its center");
        }
        finally { TscHh60Visual.Hh60Controller.DoorGun = saved; }
    }

    private static void CoveredExtractionSettingsLimitsAndFaults()
    {
        using (var f = new Fixture())
        {
            f.AddLook(); f.ShowHh60Guns();
            f.Covered(); f.Plugin.Tick();
            EscortBenchTargeting.Targets[0] = "hostile-A"; EscortBenchTargeting.Targets[1] = "hostile-B";
            f.Run(3000f);
            Check(f.Plugin.RoundsFired(0) == 600 && f.Plugin.RoundsFired(1) == 600,
                "the default pickup limit applies independently on each side");
        }
        using (var f = new Fixture())
        {
            f.AddLook(); f.ShowHh60Guns(); f.Covered(); f.Plugin.Tick();
            EscortBenchTargeting.Targets[0] = "hostile-A"; f.Run(2f);
            int fired = EscortBenchBallistics.TotalRounds; var left = f.Plugin.Targeting;
            f.Plugin.RaidValid = false; f.Plugin.Tick(); f.Run(4f);
            Check(left.Disposed && !f.Plugin.HasRuntime && EscortBenchBallistics.TotalRounds == fired, "losing the caller clears the active presentation");
            f.Plugin.RaidValid = true; f.Plugin.Tick();
            Check(f.Plugin.HasRuntime && f.Plugin.Targeting != left && f.Plugin.RoundsFired(0) == fired,
                "restoring the caller restarts the guns and keeps the round count");
            f.Run(3f);
            Check(EscortBenchBallistics.TotalRounds > fired, "fire resumes after the caller returns");
            left = f.Plugin.Targeting; EscortBenchTargeting.ThrowOnTick = true; fired = EscortBenchBallistics.TotalRounds; f.Plugin.Tick();
            Check(f.Plugin.Failed && left.Disposed && !f.Plugin.HasRuntime, "a fault stops only the door gun cover");
            Check(f.Plugin.Point == null && f.Aircraft.gameObject.activeInHierarchy, "a fault keeps the native extraction");
            EscortBenchTargeting.ThrowOnTick = false; f.Run(3f);
            Check(EscortBenchBallistics.TotalRounds == fired, "a failed pickup does not retry by itself");
            f.Covered(); f.Plugin.Tick();
            Check(!f.Plugin.Failed && f.Plugin.HasRuntime, "the next request recovers");
        }
        using (var f = new Fixture())
        using (var cancellation = new CancellationTokenSource())
        {
            f.AddLook(); f.ShowHh60Guns(); f.Covered(cancellation.Token); f.Plugin.Tick();
            EscortBenchTargeting.Targets[0] = "hostile-A"; f.Run(2f);
            var left = f.Plugin.Targeting; int fired = EscortBenchBallistics.TotalRounds;
            cancellation.Cancel(); f.Run(2f);
            Check(left.Disposed && !f.Plugin.HasRuntime && !f.Plugin.Automatic && EscortBenchBallistics.TotalRounds == fired,
                "a cancelled request stops the cover at once");
        }
    }

    private static void CoveredExtractionLookAndPooling()
    {
        using (var f = new Fixture())
        {
            var look = f.AddLook(); look.HasFailed = true;
            f.Covered(); f.Plugin.Tick();
            Check(f.Plugin.Guns != null && f.Plugin.Targeting.Marker == ExtractionGunVisuals.MarkerName &&
                  f.Plugin.RightTargeting.Marker == ExtractionGunVisuals.MarkerName,
                "a failed HH-60 look gives the UH-60 the added guns for the cover");
            EscortBenchTargeting.Targets[0] = "hostile-A"; f.Run(2f);
            Check(EscortBenchBallistics.TotalRounds > 0, "the added UH-60 guns fire the cover");
        }
        using (var f = new Fixture())
        {
            f.Covered(); f.Plugin.Tick();
            Check(f.Plugin.Guns != null && f.Plugin.Targeting.FixedGun == 0, "an aircraft without the HH-60 look uses the added UH-60 guns");
        }
        using (var f = new Fixture())
        {
            var look = f.AddLook(); f.ShowHh60Guns();
            f.Covered(); f.Plugin.Tick(); var left = f.Plugin.Targeting;
            Check(look.RequestPinned && f.Plugin.Automatic, "covered request pinned");
            f.Request();
            Check(left.Disposed && !look.RequestPinned && !f.Plugin.Automatic, "the next plain extraction of the pooled aircraft drops the pin and the automatic cover");
            Trigger(); f.Plugin.Tick();
            Check(!f.Plugin.HasRuntime && EscortBenchBallistics.TotalRounds == 0, "the old shortcut cannot activate cover during a regular pickup");
            f.Covered(); Check(look.RequestPinned && f.Plugin.Automatic, "a covered request pins again");
            f.Request(cargo: true); f.Plugin.Tick();
            Check(!look.RequestPinned && !f.Plugin.Automatic && !f.Plugin.HasRuntime, "cargo drops the pin and gets no cover");
            f.Covered(visualOnly: true); f.Plugin.Tick();
            Check(!look.RequestPinned && !f.Plugin.Automatic && !f.Plugin.HasRuntime, "a visual-only copy gets no pin and no cover");
            Check(EscortBridge.Roster.RequestId == "", "regular flights never subscribe to a bot roster");
            f.Plugin.DedicatedClient = true;
            f.Covered(visualOnly: true); f.Plugin.Tick();
            Check(look.RequestPinned && f.Plugin.Automatic && f.Plugin.HasRuntime, "dedicated requester runs the approved pickup");
            var roster = EscortBridge.Roster;
            Check(roster.RequestId == "flight" && f.Plugin.Targeting.Roster == roster &&
                f.Plugin.RightTargeting.Roster == roster, "both crew use the caller's flight roster");
            Check(roster.TryPoll(1, out int serial), "requester can query the host");
            f.Aircraft._allowLocalServicePoint = false;
            f.Plugin.Inbound(f.Aircraft, true); f.Plugin.Tick();
            Check(roster.RequestId == "" && !roster.Apply("flight", serial, 1.1f, new[] { new Player() }),
                "switching to an observer clears the roster and rejects a late reply");
            Check(look.RequestPinned && !f.Plugin.Automatic && !f.Plugin.HasRuntime, "observer sees the HH-60 without running another pickup");
            f.Request(visualOnly: true); f.Plugin.Tick();
            Check(!f.Plugin.Automatic && !f.Plugin.HasRuntime && !look.RequestPinned, "ordinary client extraction stays unchanged");
            f.Plugin.DedicatedClient = false;
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            f.Covered(cancelled.Token); f.Plugin.Tick();
            Check(!f.Plugin.HasRuntime && !f.Plugin.Automatic, "an already cancelled covered request gets no cover");
        }
    }

    private static void CoveredExtractionAvailability()
    {
        using var f = new Fixture();
        f.AddLook(); f.ShowHh60Guns(); f.Covered(); f.Plugin.Tick();
        Check(f.Plugin.HasRuntime, "a valid solo raid can have a covered extraction");
        f.Plugin.CancelFlight(f.Aircraft); f.Plugin.Tick();
        Check(!f.Plugin.HasRuntime && !f.Plugin.Automatic, "cancel stops cover immediately");
        f.Plugin.RaidValid = false; f.Covered(); f.Plugin.Tick();
        Check(!f.Plugin.HasRuntime, "an invalid raid cannot start a pickup");
    }
}
