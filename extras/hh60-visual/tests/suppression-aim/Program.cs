using System;
using TscHh60Visual;

// Pure checks of the covered extraction aim offsets. They do not test Unity,
// the gun tracking, native ballistics or a live raid.
internal static class Program
{
    private static int _checks;
    private static void Check(bool value, string message) { _checks++; if (!value) throw new Exception(message); }

    public static int Main()
    {
        try
        {
            BodyBox();
            BurstCenters();
            RoundsInsideABurst();
            BadInput();
            WalkingFire();
            Console.WriteLine("PASS " + _checks + " suppression aim checks.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void BodyBox()
    {
        Check(SuppressionAim.InBodyBox(new SuppressionOffset(0f, 0f)), "the chest point is in the body box");
        Check(SuppressionAim.InBodyBox(new SuppressionOffset(0f, 0.5f)), "the head is in the body box");
        Check(SuppressionAim.InBodyBox(new SuppressionOffset(0.2f, -1.2f)), "the legs are in the body box");
        Check(!SuppressionAim.InBodyBox(new SuppressionOffset(0.4f, 0f)), "arm's length beside the chest is outside");
        Check(!SuppressionAim.InBodyBox(new SuppressionOffset(0f, -1.5f)), "the ground in front of the feet is outside");
        Check(!SuppressionAim.InBodyBox(new SuppressionOffset(0f, 0.8f)), "above the head is outside");
        Check(!SuppressionAim.Allowed(new SuppressionOffset(0f, 0.3f)), "a body aim is not allowed");
        Check(!SuppressionAim.Allowed(new SuppressionOffset(3.3f, 0f)), "an offset past the limit is not allowed");
        Check(!SuppressionAim.Allowed(new SuppressionOffset(float.NaN, 1f)), "a bad number is not allowed");
        Check(SuppressionAim.Allowed(new SuppressionOffset(-2f, -1f)), "a wide low offset is allowed");
        Check(SuppressionAim.MaximumOffset <= 3.2f + 1e-6f, "the limit is the targeting limit");
    }

    private static void BurstCenters()
    {
        var random = new Random(1234);
        int samples = 40000, close = 0, wideLow = 0, wide = 0;
        float closest = float.MaxValue, farthest = 0f;
        for (int i = 0; i < samples; i++)
        {
            var center = SuppressionAim.NextBurstCenter(random, out bool isClose);
            Check(SuppressionAim.Allowed(center), "every burst center is allowed: " + center.Side + "," + center.Up);
            float length = center.Length;
            closest = Math.Min(closest, length);
            farthest = Math.Max(farthest, length);
            if (isClose)
            {
                close++;
                float side = Math.Abs(center.Side);
                Check(side >= SuppressionAim.CloseSideMinimum - 1e-5f && side <= SuppressionAim.CloseSideMaximum + 1e-5f,
                    "a close burst passes beside the body");
                Check(center.Up >= SuppressionAim.CloseUpMinimum - 1e-5f && center.Up <= SuppressionAim.CloseUpMaximum + 1e-5f,
                    "a close burst stays at or below the chest");
            }
            else
            {
                wide++;
                Check(length >= SuppressionAim.WideMinimum - 1e-4f && length <= SuppressionAim.WideMaximum + 1e-4f,
                    "a wide burst is 1.1 to 3.0 m from the chest point");
                if (center.Up < 0f) wideLow++;
            }
        }
        double closeShare = (double)close / samples, lowShare = (double)wideLow / wide;
        Check(Math.Abs(closeShare - SuppressionAim.CloseBurstChance) < 0.01, "about one burst in five is close: " + closeShare);
        Check(Math.Abs(lowShare - SuppressionAim.WideLowChance) < 0.02, "about three wide bursts in four are low: " + lowShare);
        Check(closest >= SuppressionAim.CloseSideMinimum - 1e-5f, "no burst center is nearer than arm's length: " + closest);
        Check(farthest <= SuppressionAim.WideMaximum + 1e-4f, "no burst center is past 3.0 m: " + farthest);
        var first = new Random(77); var second = new Random(77);
        for (int i = 0; i < 100; i++)
        {
            var a = SuppressionAim.NextBurstCenter(first, out bool aClose);
            var b = SuppressionAim.NextBurstCenter(second, out bool bClose);
            Check(a.Side == b.Side && a.Up == b.Up && aClose == bClose, "the same seed gives the same centers");
        }
    }

    private static void RoundsInsideABurst()
    {
        var random = new Random(4321);
        int rounds = 0, moved = 0;
        for (int burst = 0; burst < 5000; burst++)
        {
            var center = SuppressionAim.NextBurstCenter(random, out _);
            for (int round = 0; round < 6; round++)
            {
                var next = SuppressionAim.NextRound(center, random);
                rounds++;
                Check(SuppressionAim.Allowed(next), "every round aim is allowed");
                Check(!SuppressionAim.InBodyBox(next), "no round aim is in the body box");
                float dx = next.Side - center.Side, dy = next.Up - center.Up;
                Check(Math.Sqrt(dx * dx + dy * dy) <= SuppressionAim.RoundSpread + 1e-4, "a round stays near its burst center");
                if (dx != 0f || dy != 0f) moved++;
            }
        }
        Check(moved > rounds * 0.9, "most rounds move from the burst center: " + moved + "/" + rounds);
        // Centers at the edge of the body box and at the far limit stay allowed.
        foreach (var edge in new[] { new SuppressionOffset(0.36f, 0.5f), new SuppressionOffset(-0.36f, -1.3f),
                     new SuppressionOffset(0f, -1.41f), new SuppressionOffset(0f, 0.76f), new SuppressionOffset(2.4f, -2.1f) })
        {
            Check(SuppressionAim.Allowed(edge), "test center is allowed");
            for (int i = 0; i < 2000; i++)
            {
                var next = SuppressionAim.NextRound(edge, random);
                Check(SuppressionAim.Allowed(next), "a round near the edge never enters the box or passes the limit");
            }
        }
    }

    private static void BadInput()
    {
        bool threw = false;
        try { SuppressionAim.NextBurstCenter(null, out _); } catch (ArgumentNullException) { threw = true; }
        Check(threw, "no random source is refused");
        threw = false;
        try { SuppressionAim.NextRound(new SuppressionOffset(0f, 0f), new Random(1)); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check(threw, "a body center is refused");
    }

    private static void WalkingFire()
    {
        var random = new Random(21);
        int low = 0; float shortest = 99f, longest = 0f;
        for (int i = 0; i < 4000; i++)
        {
            var start = SuppressionAim.WalkStart(random);
            shortest = Math.Min(shortest, start.Length); longest = Math.Max(longest, start.Length);
            if (start.Up < 0f) low++;
            if (!SuppressionAim.WalkAllowed(start) || SuppressionAim.InBodyBox(start) && start.Length < SuppressionAim.WalkStartMinimum - 1e-4f)
                Check(false, "a walk start is allowed and starts off the chest");
        }
        Check(shortest >= SuppressionAim.WalkStartMinimum - 1e-4f && longest <= SuppressionAim.WalkStartMaximum + 1e-4f,
            "walks start 1.2 to 2.8 m from the chest: " + shortest.ToString("0.00") + "-" + longest.ToString("0.00"));
        Check(low > 2800 && low < 3200, "three in four walks start low (dirt short of the target): " + low);
        float farthest = 0f; int onBody = 0;
        for (int i = 0; i < 4000; i++)
        {
            var end = SuppressionAim.WalkEnd(random, 1.2f);
            farthest = Math.Max(farthest, end.Length);
            if (SuppressionAim.InBodyBox(end)) onBody++;
        }
        Check(farthest <= 1.2f + 1e-4f && farthest > 1.1f, "a walk ends within the aim error of the chest: " + farthest.ToString("0.00"));
        Check(onBody > 400, "many walks end on the body, so a burst can kill: " + onBody + " of 4000");
        Check(SuppressionAim.WalkEnd(random, 0f).Length == 0f && SuppressionAim.WalkEnd(random, float.NaN).Length == 0f &&
              SuppressionAim.WalkEnd(random, 99f).Length <= SuppressionAim.MaximumOffset, "bad aim errors are safe");
        var from = new SuppressionOffset(-2f, -1.5f); var to = new SuppressionOffset(0.2f, 0.1f);
        var half = SuppressionAim.Walk(from, to, 0.5f);
        Check(Math.Abs(half.Side + 0.9f) < 1e-5f && Math.Abs(half.Up + 0.7f) < 1e-5f, "a walk moves in a straight line");
        Check(SuppressionAim.Walk(from, to, 0f).Side == from.Side && SuppressionAim.Walk(from, to, 1f).Up == to.Up &&
              SuppressionAim.Walk(from, to, 5f).Side == to.Side && SuppressionAim.Walk(from, to, float.NaN).Side == from.Side,
            "a walk stays between its start and its end");
        Check(SuppressionAim.WalkAllowed(new SuppressionOffset(0f, 0f)) && !SuppressionAim.WalkAllowed(new SuppressionOffset(3.3f, 0f)) &&
              !SuppressionAim.WalkAllowed(new SuppressionOffset(float.NaN, 0f)), "a walking aim may cover the chest, never past the limit");
        Check(SuppressionAim.Walk(new SuppressionOffset(4f, 0f), new SuppressionOffset(5f, 0f), 0.5f).Length <= SuppressionAim.MaximumOffset,
            "a walk is kept inside the limit");
        bool threw = false;
        try { SuppressionAim.WalkStart(null); } catch (ArgumentNullException) { threw = true; }
        Check(threw, "a walk needs a random source");
    }
}
