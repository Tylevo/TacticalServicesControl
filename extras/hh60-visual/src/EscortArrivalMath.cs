using System;

namespace TscHh60Visual
{
    public enum EscortArrival { FlyIn, Nearby }

    // Unity-free choice of the escort start point for a fly-in. The aircraft
    // starts high and far away on a bearing from the caller, faces the caller,
    // and the normal flight controller flies it in (its transit phase).
    // Bearings use the flight convention: direction = (sin yaw, 0, cos yaw).
    internal static class EscortArrivalMath
    {
        internal const float DefaultDistance = 700f, MinDistance = 300f, MaxDistance = 1200f;
        internal const float StartHeight = 120f;
        internal const float MinMarkDistance = 20f;
        internal const int BearingCount = 8;

        internal static float ClampDistance(float distance)
        {
            if (!EscortFlightMath.IsFinite(distance)) return DefaultDistance;
            return Math.Max(MinDistance, Math.Min(MaxDistance, distance));
        }

        // The preferred bearing first, then alternate sides in 45-degree steps,
        // ending with the opposite bearing. All values are wrapped radians.
        internal static float[] CandidateBearings(float preferred)
        {
            if (!EscortFlightMath.IsFinite(preferred)) preferred = 0f;
            var result = new float[BearingCount];
            result[0] = EscortFlightMath.WrapRadians(preferred);
            int index = 1;
            for (int step = 1; step < BearingCount / 2; step++)
            {
                float offset = step * (float)(Math.PI / 4);
                result[index++] = EscortFlightMath.WrapRadians(preferred + offset);
                result[index++] = EscortFlightMath.WrapRadians(preferred - offset);
            }
            result[index] = EscortFlightMath.WrapRadians(preferred + (float)Math.PI);
            return result;
        }

        // A marked point gives the bearing: the escort comes in over the mark.
        // Without a usable mark, the caller's facing gives it, so the caller sees
        // the helicopter come in.
        internal static float PreferredBearing(FlightVector caller, FlightVector? mark, float callerYaw)
        {
            if (mark.HasValue && EscortFlightMath.IsFinite(mark.Value) && EscortFlightMath.IsFinite(caller))
            {
                double x = (double)mark.Value.X - caller.X, z = (double)mark.Value.Z - caller.Z;
                if (Math.Sqrt(x * x + z * z) >= MinMarkDistance) return (float)Math.Atan2(x, z);
            }
            return EscortFlightMath.IsFinite(callerYaw) ? EscortFlightMath.WrapRadians(callerYaw) : 0f;
        }

        internal static FlightVector StartPoint(FlightVector caller, float bearing, float distance)
        {
            distance = ClampDistance(distance);
            return new FlightVector(caller.X + (float)Math.Sin(bearing) * distance, caller.Y + StartHeight,
                caller.Z + (float)Math.Cos(bearing) * distance);
        }

        // The start heading points back at the caller.
        internal static float FacingYaw(float bearing)
        {
            return EscortFlightMath.WrapRadians(bearing + (float)Math.PI);
        }

        // Expected seconds of flight before the patrol starts, used to add the
        // fly-in to the time on station. Cruise is 30 m/s; the patrol starts 150 m out.
        internal static float FlyInSeconds(float distance)
        {
            return Math.Max(0f, (ClampDistance(distance) - 150f) / 30f) + 10f;
        }
    }
}
