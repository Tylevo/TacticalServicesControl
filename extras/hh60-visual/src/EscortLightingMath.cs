using System;

namespace TscHh60Visual
{
    public enum EscortLightMode { Auto, Always, Off }

    // Unity-free light timing, night window and searchlight aiming, shared with
    // the deterministic regression tests. Searchlight directions use the
    // aircraft root axes: +Z forward, +Y up, +X right.
    internal static class EscortLightingMath
    {
        internal const float BeaconPeriod = 1.1f;
        internal const float BeaconFlash = 0.14f;
        internal const float StrobePeriod = 1.7f;
        internal const float StrobeFlash = 0.05f;
        internal const float StrobeSecondFlashAt = 0.16f;
        // Auto lights treat 20:30 to 05:30 game time as night.
        internal const double NightStartHour = 20.5, NightEndHour = 5.5;
        // Searchlight mount limits: yaw from the nose, and depression below the horizon.
        internal const float MaxYawDegrees = 120f, MinDownDegrees = 4f, MaxDownDegrees = 88f;
        internal const float SlewDegreesPerSecond = 55f;
        internal const float DefaultDownDegrees = 35f;
        // The sweep stays this far from its center, so the light does not sit on the caller.
        internal const float SweepRadiusMin = 22f, SweepRadiusMax = 55f;

        // Full brightness (1) during the flash, else 0. Phase shifts the flash by a
        // fraction of the period, so two beacons can alternate.
        internal static float Beacon(double time, float phase)
        {
            if (!Finite(time) || !Finite(phase)) return 0f;
            double t = Repeat(time + phase * BeaconPeriod, BeaconPeriod);
            return t < BeaconFlash ? 1f : 0f;
        }

        // Two short white flashes in each period.
        internal static float Strobe(double time)
        {
            if (!Finite(time)) return 0f;
            double t = Repeat(time, StrobePeriod);
            return t < StrobeFlash || (t >= StrobeSecondFlashAt && t < StrobeSecondFlashAt + StrobeFlash) ? 1f : 0f;
        }

        internal static bool? IsNightHour(double hour)
        {
            if (!Finite(hour) || hour < 0 || hour >= 24) return null;
            return hour >= NightStartHour || hour < NightEndHour;
        }

        // Unknown time of day keeps Auto lights on: a dark helicopter at night is
        // the worse failure than a light in daylight.
        internal static bool Enabled(EscortLightMode mode, bool? night)
        {
            switch (mode)
            {
                case EscortLightMode.Always: return true;
                case EscortLightMode.Auto: return night != false;
                default: return false;
            }
        }

        internal static FlightVector DefaultAim()
        {
            double down = DefaultDownDegrees * Deg;
            return new FlightVector(0f, -(float)Math.Sin(down), (float)Math.Cos(down));
        }

        // Clamp a wanted direction to what the nose mount can reach. Invalid or
        // zero input returns the default forward-down aim.
        internal static FlightVector ClampToMount(FlightVector local)
        {
            if (!EscortFlightMath.IsFinite(local)) return DefaultAim();
            double length = Math.Sqrt((double)local.X * local.X + (double)local.Y * local.Y + (double)local.Z * local.Z);
            if (length < 1e-6) return DefaultAim();
            double x = local.X / length, y = local.Y / length, z = local.Z / length;
            double yaw = Math.Atan2(x, z) / Deg;
            double down = -Math.Asin(Math.Max(-1.0, Math.Min(1.0, y))) / Deg;
            yaw = Math.Max(-MaxYawDegrees, Math.Min(MaxYawDegrees, yaw));
            down = Math.Max(MinDownDegrees, Math.Min(MaxDownDegrees, down));
            double horizontal = Math.Cos(down * Deg);
            return new FlightVector((float)(horizontal * Math.Sin(yaw * Deg)), (float)-Math.Sin(down * Deg),
                (float)(horizontal * Math.Cos(yaw * Deg)));
        }

        // Turn the current unit direction toward the wanted one by at most the
        // given rate. Long frames cannot make the light jump.
        internal static FlightVector Slew(FlightVector current, FlightVector desired, float degreesPerSecond, float dt)
        {
            desired = Normalize(desired, DefaultAim());
            current = Normalize(current, desired);
            dt = EscortFlightMath.LimitDeltaTime(dt);
            if (!Finite(degreesPerSecond) || degreesPerSecond <= 0 || dt == 0) return current;
            double dot = Math.Max(-1.0, Math.Min(1.0, (double)current.X * desired.X + (double)current.Y * desired.Y + (double)current.Z * desired.Z));
            double angle = Math.Acos(dot);
            double step = degreesPerSecond * Deg * dt;
            if (angle <= step || angle < 1e-6) return desired;
            // The part of desired that is perpendicular to current.
            double px = desired.X - current.X * dot, py = desired.Y - current.Y * dot, pz = desired.Z - current.Z * dot;
            double p = Math.Sqrt(px * px + py * py + pz * pz);
            if (p < 1e-6)
            {
                // Opposite directions: turn through the vertical plane first.
                px = -current.Z; py = 0; pz = current.X;
                p = Math.Sqrt(px * px + pz * pz);
                if (p < 1e-6) { px = 1; py = 0; pz = 0; p = 1; }
            }
            px /= p; py /= p; pz /= p;
            double c = Math.Cos(step), s = Math.Sin(step);
            return Normalize(new FlightVector((float)(current.X * c + px * s), (float)(current.Y * c + py * s),
                (float)(current.Z * c + pz * s)), desired);
        }

        // Slow horizontal search pattern around a center point. The radius
        // changes between the limits, and the angle turns about once a minute.
        internal static FlightVector SweepOffset(double time)
        {
            if (!Finite(time)) time = 0;
            double angle = Repeat(time * 0.11, Math.PI * 2);
            double mid = (SweepRadiusMin + SweepRadiusMax) * 0.5, amplitude = (SweepRadiusMax - SweepRadiusMin) * 0.5;
            double radius = mid + amplitude * Math.Sin(time * 0.37);
            return new FlightVector((float)(Math.Cos(angle) * radius), 0f, (float)(Math.Sin(angle) * radius));
        }

        // A glow marker keeps about the same apparent size from 100 m to 900 m.
        internal static float GlowSize(float distance, float baseSize)
        {
            if (!Finite(distance) || !Finite(baseSize) || baseSize <= 0) return 0f;
            return Math.Max(baseSize, Math.Min(baseSize * 12f, distance * baseSize * 0.012f));
        }

        private const double Deg = Math.PI / 180.0;
        private static FlightVector Normalize(FlightVector value, FlightVector fallback)
        {
            if (!EscortFlightMath.IsFinite(value)) return fallback;
            double length = Math.Sqrt((double)value.X * value.X + (double)value.Y * value.Y + (double)value.Z * value.Z);
            if (length < 1e-6) return fallback;
            return new FlightVector((float)(value.X / length), (float)(value.Y / length), (float)(value.Z / length));
        }
        private static double Repeat(double value, double period)
        {
            double result = value % period;
            return result < 0 ? result + period : result;
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
