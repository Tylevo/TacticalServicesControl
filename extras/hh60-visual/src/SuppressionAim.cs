using System;

namespace TscHh60Visual
{
    // One aim offset for a suppressive round, in metres, in the plane that faces
    // the gun: Side goes to the right of the sight line, Up goes up in that plane.
    internal readonly struct SuppressionOffset
    {
        internal readonly float Side, Up;

        internal SuppressionOffset(float side, float up)
        {
            Side = side;
            Up = up;
        }

        internal float Length => (float)Math.Sqrt((double)Side * Side + (double)Up * Up);
    }

    // Aim offsets for the door guns of a TSC covered extraction. Two kinds:
    // walking fire (WalkStart, WalkEnd, Walk: each burst walks onto the target,
    // so it can kill), and near-miss suppression (NextBurstCenter: every offset
    // stays out of a box round the target's body, head and legs included, so a
    // hit is rare). Pure math with no Unity types; the targeting turns an offset
    // into a world offset from the current sight line in every frame.
    internal static class SuppressionAim
    {
        // The targeting refuses a longer offset.
        internal const float MaximumOffset = 3.2f;

        // The body box round the chest point, seen from the gun. It is larger
        // than a standing body, so it holds the head and the legs too.
        internal const float BodyHalfWidth = 0.35f, BodyBelow = 1.4f, BodyAbove = 0.75f;

        // One burst in five passes close: beside the body, at or below the chest.
        internal const double CloseBurstChance = 0.2;
        internal const float CloseSideMinimum = 0.4f, CloseSideMaximum = 0.8f;
        internal const float CloseUpMinimum = -0.9f, CloseUpMaximum = 0.1f;

        // The other bursts go 1.1 to 3.0 m from the chest point, three in four
        // of them low: their rounds hit the ground near the target.
        internal const float WideMinimum = 1.1f, WideMaximum = 3.0f;
        internal const double WideLowChance = 0.75;

        // Each later round of a burst moves up to this far from the burst center.
        internal const float RoundSpread = 0.3f;

        private const int Attempts = 32;

        internal static bool InBodyBox(SuppressionOffset offset)
        {
            return Math.Abs(offset.Side) < BodyHalfWidth && offset.Up > -BodyBelow && offset.Up < BodyAbove;
        }

        internal static bool Allowed(SuppressionOffset offset)
        {
            return Finite(offset.Side) && Finite(offset.Up) && offset.Length <= MaximumOffset && !InBodyBox(offset);
        }

        // The center of a new burst.
        internal static SuppressionOffset NextBurstCenter(Random random, out bool close)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            close = random.NextDouble() < CloseBurstChance;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                var offset = close ? CloseCenter(random) : WideCenter(random);
                if (Allowed(offset)) return offset;
            }
            // Not expected with the values above. The fallback is outside the box.
            return close ? new SuppressionOffset(CloseSideMaximum, CloseUpMinimum)
                : new SuppressionOffset(-WideMinimum - BodyHalfWidth, -0.5f);
        }

        // The aim of the next round in the same burst: near the center, never in the box.
        internal static SuppressionOffset NextRound(SuppressionOffset center, Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            if (!Allowed(center)) throw new ArgumentOutOfRangeException(nameof(center), "The burst center must be allowed.");
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                double angle = random.NextDouble() * Math.PI * 2;
                double radius = Math.Sqrt(random.NextDouble()) * RoundSpread;
                var offset = Shorten(new SuppressionOffset(
                    center.Side + (float)(Math.Cos(angle) * radius),
                    center.Up + (float)(Math.Sin(angle) * radius)));
                if (Allowed(offset)) return offset;
            }
            return center;
        }

        // Walking fire (the covered extraction's default): each burst starts
        // 1.2 to 2.8 m from the chest point, three in four of them low, so the
        // first rounds kick up dirt near the target. The gunner then walks the
        // fire onto the target (DoorGunFire.WalkFraction) and ends on a point
        // within his aim error of the chest. Unlike the near-miss offsets, a
        // walking aim may end on the body: the spread cone decides each hit.
        internal const float WalkStartMinimum = 1.2f, WalkStartMaximum = 2.8f;

        // A walking aim: finite and within the targeting's limit. The body box does not apply.
        internal static bool WalkAllowed(SuppressionOffset offset)
        {
            return Finite(offset.Side) && Finite(offset.Up) && offset.Length <= MaximumOffset;
        }

        // Where a walking burst starts.
        internal static SuppressionOffset WalkStart(Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            double radius = WalkStartMinimum + (WalkStartMaximum - WalkStartMinimum) * random.NextDouble();
            double angle = Math.PI * random.NextDouble();
            if (random.NextDouble() < WideLowChance) angle += Math.PI;
            return new SuppressionOffset((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius));
        }

        // Where a walking burst ends: a uniform spot within the aim error of the chest point.
        internal static SuppressionOffset WalkEnd(Random random, float aimError)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            float error = Finite(aimError) ? Math.Max(0f, Math.Min(MaximumOffset - 0.01f, aimError)) : 0f;
            double radius = error * Math.Sqrt(random.NextDouble());
            double angle = random.NextDouble() * Math.PI * 2;
            return new SuppressionOffset((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius));
        }

        // The walking aim at a fraction of the walk (0 at the start, 1 at the end).
        internal static SuppressionOffset Walk(SuppressionOffset from, SuppressionOffset to, float fraction)
        {
            float t = Finite(fraction) ? Math.Max(0f, Math.Min(1f, fraction)) : 0f;
            return Shorten(new SuppressionOffset(from.Side * (1f - t) + to.Side * t, from.Up * (1f - t) + to.Up * t));
        }

        private static SuppressionOffset CloseCenter(Random random)
        {
            float side = Lerp(CloseSideMinimum, CloseSideMaximum, random.NextDouble());
            if (random.NextDouble() < 0.5) side = -side;
            return new SuppressionOffset(side, Lerp(CloseUpMinimum, CloseUpMaximum, random.NextDouble()));
        }

        private static SuppressionOffset WideCenter(Random random)
        {
            double radius = WideMinimum + (WideMaximum - WideMinimum) * random.NextDouble();
            // 0 to pi is the upper half of the plane; pi to 2 pi is the lower half.
            double angle = Math.PI * random.NextDouble();
            if (random.NextDouble() < WideLowChance) angle += Math.PI;
            return new SuppressionOffset((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius));
        }

        private static SuppressionOffset Shorten(SuppressionOffset offset)
        {
            float length = offset.Length;
            if (length <= MaximumOffset) return offset;
            // Slightly inside the limit, so float rounding cannot push it out again.
            float scale = (MaximumOffset - 0.001f) / length;
            return new SuppressionOffset(offset.Side * scale, offset.Up * scale);
        }

        private static float Lerp(float from, float to, double fraction)
        {
            return (float)(from + (to - from) * fraction);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
