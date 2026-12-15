using System;

namespace TscHh60Visual
{
    // The door gun's fire model, in one place: its tuning (the "Door guns"
    // settings, with these defaults), the burst profile built from it, the spread
    // cone of each round, and the sound sync. Pure (System.Numerics), so the
    // console tests check it without Unity.
    //
    // The HH-60's door guns in the model are .50 calibre (GAU-18/A class, an M2
    // on a pintle: 1.84 m long). EFT has no .50 machine gun, so the shots use the
    // real .50 BMG rounds (M33 ball, every fifth an M21 tracer) and the game's
    // only heavy machine gun, the NSV Utyos, for the weapon item and its sound:
    // the utes_main fire loop while the trigger is held and the utes_tail echo
    // once when it is released, as EFT plays a full-auto gun.
    internal readonly struct DoorGunSettings
    {
        internal DoorGunSettings(float rpm, int burstMin, int burstMax, float pause, float settle, float spread, float damage,
            float walkIn = DoorGunFire.DefaultWalkIn, float aimError = DoorGunFire.DefaultAimError, bool walkOnto = true)
        {
            Rpm = Clamp(rpm, DoorGunFire.MinRpm, DoorGunFire.MaxRpm, DoorGunFire.DefaultRpm);
            int low = Math.Max(1, Math.Min(DoorGunFire.MaxBurstRounds, burstMin));
            int high = Math.Max(1, Math.Min(DoorGunFire.MaxBurstRounds, burstMax));
            BurstMin = Math.Min(low, high);
            BurstMax = Math.Max(low, high);
            Pause = Clamp(pause, DoorGunFire.MinPause, DoorGunFire.MaxPause, DoorGunFire.DefaultPause);
            Settle = Clamp(settle, DoorGunFire.MinSettle, DoorGunFire.MaxSettle, DoorGunFire.DefaultSettle);
            Spread = Clamp(spread, 0f, DoorGunFire.MaxSpread, DoorGunFire.DefaultSpread);
            Damage = Clamp(damage, DoorGunFire.MinDamage, DoorGunFire.MaxDamage, DoorGunFire.DefaultDamage);
            WalkIn = Clamp(walkIn, DoorGunFire.MinWalkIn, DoorGunFire.MaxWalkIn, DoorGunFire.DefaultWalkIn);
            AimError = Clamp(aimError, 0f, DoorGunFire.MaxAimError, DoorGunFire.DefaultAimError);
            WalkOnto = walkOnto;
        }

        internal static DoorGunSettings Default => new DoorGunSettings(DoorGunFire.DefaultRpm, DoorGunFire.DefaultBurstMin,
            DoorGunFire.DefaultBurstMax, DoorGunFire.DefaultPause, DoorGunFire.DefaultSettle, DoorGunFire.DefaultSpread,
            DoorGunFire.DefaultDamage);

        // Rounds per minute; the seconds between rounds follow from it.
        internal float Rpm { get; }
        internal float Interval => 60f / Rpm;
        // Each burst draws its length between these (both included).
        internal int BurstMin { get; }
        internal int BurstMax { get; }
        // The pause after a burst, seconds (each pause varies by a quarter either way).
        internal float Pause { get; }
        // The aim settle before each burst, seconds.
        internal float Settle { get; }
        // The spread cone's radius, degrees: every round leaves the barrel within it.
        internal float Spread { get; }
        // Multiplies each round's damage and armor damage (1: the .50 BMG round as the game has it).
        internal float Damage { get; }
        // Covered extraction: the seconds the gunner takes to walk a burst from
        // its first impacts onto the target, and the aim error he keeps at the end.
        internal float WalkIn { get; }
        internal float AimError { get; }
        // Covered extraction: true walks each burst onto the target (it can kill);
        // false keeps the old near-miss suppression (never aimed at a body).
        internal bool WalkOnto { get; }

        internal EscortBurstProfile Profile =>
            new EscortBurstProfile(Settle, Interval, Pause, BurstMin, BurstMax, DoorGunFire.PauseJitter);

        private static float Clamp(float value, float min, float max, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));
    }

    // A small vector for the pure fire maths (the add-on builds against the game's
    // assemblies, without System.Numerics.Vector3).
    internal readonly struct GunVector
    {
        internal readonly float X, Y, Z;
        internal GunVector(float x, float y, float z) { X = x; Y = y; Z = z; }
        internal float Length() => (float)Math.Sqrt((double)X * X + (double)Y * Y + (double)Z * Z);
        internal GunVector Scaled(float k) => new GunVector(X * k, Y * k, Z * k);
        internal GunVector Normalized() { float l = Length(); return l > 1e-9f ? Scaled(1f / l) : this; }
        public static GunVector operator +(GunVector a, GunVector b) => new GunVector(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        internal static GunVector Cross(GunVector a, GunVector b) =>
            new GunVector(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        internal static float Dot(GunVector a, GunVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }

    internal static class DoorGunFire
    {
        // The NSV fire loops (utes_main: close, distant and far) each hold 16
        // shots in 1.622 s: 591.9 rounds per minute, measured from the clips.
        internal const float NsvLoopRpm = 16f * 60f / 1.6222f;

        internal const float DefaultRpm = 592f, MinRpm = 400f, MaxRpm = 750f;
        internal const int DefaultBurstMin = 25, DefaultBurstMax = 45, MaxBurstRounds = 100;
        internal const float DefaultPause = 2f, MinPause = 0.3f, MaxPause = 6f;
        internal const float DefaultSettle = 0.6f, MinSettle = 0.1f, MaxSettle = 3f;
        internal const float DefaultSpread = 2f, MaxSpread = 5f;
        internal const float DefaultDamage = 1f, MinDamage = 0.1f, MaxDamage = 2f;
        internal const float DefaultWalkIn = 3.5f, MinWalkIn = 0.5f, MaxWalkIn = 10f;
        internal const float DefaultAimError = 1.2f, MaxAimError = 3f;

        // The first defaults (2026-12-09 morning). A saved value equal to one of
        // these is moved to the new default once (Hh60Controller.DoorGun settings version 2).
        internal const int FirstBurstMin = 10, FirstBurstMax = 18;
        internal const float FirstPause = 1.6f, FirstSpread = 0.6f;

        // Each NSV fire loop holds this many shots, evenly spaced from its start.
        internal const int NsvLoopShots = 16;

        // Each pause varies by up to this share either way (a gunner, not a metronome).
        internal const float PauseJitter = 0.25f;

        // During a burst the gunner walks the fire: later rounds may leave while
        // the barrel is this far from the aim (the first round of a burst keeps
        // the strict EscortBenchSafetyPolicy.MaximumAimError).
        internal const float BurstAimTolerance = 2f;

        // A burst ends if the barrel is not back within its tolerance (or the
        // target not back in sight) this long after its last round.
        internal const float HoldLimitSeconds = 0.6f;

        // How far a walking burst has come (0 at its first round, 1 on the
        // target): it eases out, fast at first, as a gunner walks his fire in.
        internal static float WalkFraction(float secondsSinceFirstRound, float walkIn)
        {
            if (float.IsNaN(secondsSinceFirstRound) || secondsSinceFirstRound <= 0f) return 0f;
            if (float.IsNaN(walkIn) || walkIn <= 0f || float.IsInfinity(walkIn)) return 1f;
            float t = Math.Min(1f, secondsSinceFirstRound / walkIn);
            return 1f - (1f - t) * (1f - t);
        }

        // The loop position, seconds, at which the fire loop may stop: the next
        // shot start at or after the position (the echo starts with a shot).
        internal static double NextShotStart(double position, double loopLength)
        {
            if (double.IsNaN(position) || double.IsNaN(loopLength) || loopLength <= 0.0 || position <= 0.0) return 0.0;
            double shot = loopLength / NsvLoopShots;
            return Math.Ceiling(position / shot - 1e-6) * shot;
        }

        // A burst's start in the fire loop, seconds: a random shot start, so no two bursts begin alike.
        internal static double LoopStartAt(double loopLength, double random01)
        {
            if (double.IsNaN(loopLength) || loopLength <= 0.0) return 0.0;
            int shot = (int)Math.Floor(Clamp01(random01) * NsvLoopShots);
            return Math.Min(NsvLoopShots - 1, Math.Max(0, shot)) * (loopLength / NsvLoopShots);
        }

        // The fire loop's pitch for a rate: 1 at the NSV's own 592 rpm, so the
        // sound and the rounds keep the same beat. Kept inside a natural range.
        internal static float LoopPitch(float rpm) =>
            float.IsNaN(rpm) || float.IsInfinity(rpm) ? 1f : Math.Max(0.7f, Math.Min(1.3f, rpm / NsvLoopRpm));

        // Single-shot mode (an EFT 1.0 bank): each shot fades out over this long once the next starts, so the rounds stay
        // apart instead of smearing their echoes together (the burst's last shot rings out in full).
        internal static float ShotCutSeconds(float interval) =>
            Math.Max(0.04f, Math.Min(0.15f, (float.IsNaN(interval) || float.IsInfinity(interval) ? 0.1f : interval) * 0.5f));

        // The "Sound volume" (all door gun sound) and "Distant sound volume" (the distant and far sets) settings.
        internal const float DefaultSoundVolume = 1f, DefaultDistantVolume = 0.7f, MaxSoundVolume = 1.5f;

        internal static float SoundVolume(float value) => ClampVolume(value, DefaultSoundVolume);

        internal static float DistantVolume(float value) => ClampVolume(value, DefaultDistantVolume);

        // How loud a distance set plays: close at the sound volume, distant and far also at the distant volume.
        internal static float SetVolume(int set, float soundVolume, float distantVolume) =>
            SoundVolume(soundVolume) * (set == 0 ? 1f : DistantVolume(distantVolume));

        private static float ClampVolume(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(0f, Math.Min(MaxSoundVolume, value));

        // A gun near a zone edge keeps its distance set until it is this far past the edge.
        internal const float SetHysteresis = 10f;

        // Single-shot mode: the one distance set (0 close, 1 distant, 2 far) a round plays, the one with the largest
        // VoiceWeight. lastSet (or -1) is the set this gun played last: it stays until the gun is SetHysteresis past the edge.
        internal static int ShotSet(float distance, int lastSet)
        {
            if (float.IsNaN(distance) || float.IsInfinity(distance)) distance = 0f;
            int set = LoudestSet(distance);
            if (lastSet < 0 || lastSet > 2 || set == lastSet) return set;
            // Look back towards the last set's side by the hysteresis: if the last set still wins there, keep it.
            float back = set > lastSet ? distance - SetHysteresis : distance + SetHysteresis;
            return LoudestSet(back) == lastSet ? lastSet : set;
        }

        private static int LoudestSet(float distance)
        {
            int best = 0;
            for (int i = 1; i < 3; i++)
                if (VoiceWeight(i, distance) > VoiceWeight(best, distance)) best = i;
            return best;
        }

        // Two guns firing together: the gun whose burst started later plays at DuckFactor (about 4.4 dB quieter) while
        // another gun fired within DuckWindowSeconds. A lone gun plays at full volume.
        internal const float DuckFactor = 0.6f, DuckWindowSeconds = 0.5f;

        internal static bool OtherGunActive(float now, float otherLastRound) =>
            !float.IsNaN(now) && !float.IsNaN(otherLastRound) && now - otherLastRound <= DuckWindowSeconds && now >= otherLastRound;

        // True when this gun is the later (quieter) one; an equal start goes to the higher gun index, so it never flips.
        internal static bool StartedLater(float thisBurstStart, int thisGun, float otherBurstStart, int otherGun) =>
            thisBurstStart > otherBurstStart || (thisBurstStart == otherBurstStart && thisGun > otherGun);

        internal static float Duck(bool otherGunActive, bool startedLater) => otherGunActive && startedLater ? DuckFactor : 1f;

        // A shot variant for this round: any of count but the last one played (random01 in [0, 1)).
        internal static int PickVariant(int count, int last, double random01)
        {
            if (count <= 1) return 0;
            double r = double.IsNaN(random01) ? 0.0 : Math.Max(0.0, Math.Min(0.999999, random01));
            if (last < 0 || last >= count) return Math.Min(count - 1, (int)(r * count));
            int pick = Math.Min(count - 2, (int)(r * (count - 1)));
            return pick >= last ? pick + 1 : pick;
        }

        // The fire loop stops (and the echo plays) once no round has come for this long.
        internal static float LoopStopAfter(float interval) =>
            Math.Max(0.12f, (float.IsNaN(interval) || float.IsInfinity(interval) ? 0.1f : interval) * 1.6f);

        // How loud each of the three NSV recordings (0 close, 1 distant, 2 far)
        // is at a listener distance, m: one at a time, crossfaded between 60-140 m
        // and 280-450 m, so the voice changes with distance as EFT's banks do.
        internal static float VoiceWeight(int voice, float distance)
        {
            if (float.IsNaN(distance) || float.IsInfinity(distance)) distance = 0f;
            float closeToDistant = Smooth(distance, 60f, 140f);
            float distantToFar = Smooth(distance, 280f, 450f);
            switch (voice)
            {
                case 0: return 1f - closeToDistant;
                case 1: return closeToDistant * (1f - distantToFar);
                case 2: return distantToFar;
                default: return 0f;
            }
        }

        // A round's direction inside the spread cone round the barrel: a uniform
        // spot in the cone's disc (u1, u2 in [0, 1) from the gun's own random).
        internal static GunVector Disperse(GunVector barrel, float spreadDegrees, double u1, double u2)
        {
            float length = barrel.Length();
            if (!(length > 1e-6f) || float.IsNaN(length)) return barrel;
            GunVector forward = barrel.Scaled(1f / length);
            if (!(spreadDegrees > 0f) || float.IsInfinity(spreadDegrees)) return forward;
            GunVector reference = Math.Abs(forward.Y) < 0.95f ? new GunVector(0f, 1f, 0f) : new GunVector(1f, 0f, 0f);
            GunVector right = GunVector.Cross(reference, forward).Normalized();
            GunVector up = GunVector.Cross(forward, right);
            double radius = Math.Min(spreadDegrees, MaxSpread) * Math.PI / 180.0 * Math.Sqrt(Clamp01(u1));
            double angle = Clamp01(u2) * Math.PI * 2.0;
            double tan = Math.Tan(radius);
            GunVector offset = right.Scaled((float)(Math.Cos(angle) * tan)) + up.Scaled((float)(Math.Sin(angle) * tan));
            return (forward + offset).Normalized();
        }

        private static double Clamp01(double v) => double.IsNaN(v) ? 0.0 : Math.Max(0.0, Math.Min(0.999999, v));

        private static float Smooth(float x, float from, float to)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - from) / (to - from)));
            return t * t * (3f - 2f * t);
        }
    }
}
