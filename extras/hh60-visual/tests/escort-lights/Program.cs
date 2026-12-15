using System;
using TscHh60Visual;

// Unity-free checks of the escort light timing, night window, searchlight
// mount limits and slewing, the fly-in start choice, and the Fika host rule.
// No Unity light, mesh, shader or rendering is run here.
internal static class Program
{
    private static int _passed;
    private static void Check(string name, bool value)
    {
        if (!value) throw new InvalidOperationException("FAIL " + name);
        ++_passed;
        Console.WriteLine("PASS " + name);
    }
    private static bool Near(double a, double b, double tolerance = 0.0005) => Math.Abs(a - b) <= tolerance;
    private static double Length(FlightVector v) => Math.Sqrt((double)v.X * v.X + (double)v.Y * v.Y + (double)v.Z * v.Z);
    private static double AngleDegrees(FlightVector a, FlightVector b)
    {
        double dot = ((double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z) / (Length(a) * Length(b));
        return Math.Acos(Math.Max(-1, Math.Min(1, dot))) * 180 / Math.PI;
    }
    private static FlightVector Dir(double yawDegrees, double downDegrees)
    {
        double yaw = yawDegrees * Math.PI / 180, down = downDegrees * Math.PI / 180;
        return new FlightVector((float)(Math.Cos(down) * Math.Sin(yaw)), (float)-Math.Sin(down), (float)(Math.Cos(down) * Math.Cos(yaw)));
    }
    private static double YawOf(FlightVector v) => Math.Atan2(v.X, v.Z) * 180 / Math.PI;
    private static double DownOf(FlightVector v) => -Math.Asin(v.Y / Length(v)) * 180 / Math.PI;

    private static int Main()
    {
        try
        {
            Blinking();
            NightWindow();
            MountLimits();
            Slewing();
            Sweep();
            GlowSize();
            Arrival();
            FikaRule();
            Console.WriteLine("RESULT " + _passed + "/" + _passed + " PASS; pure light, fly-in and Fika-role helpers only, no Unity rendering");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void Blinking()
    {
        Check("beacon is on at the start of its period", EscortLightingMath.Beacon(0, 0f) == 1f);
        Check("beacon is on just before its flash ends", EscortLightingMath.Beacon(0.13, 0f) == 1f);
        Check("beacon is off after its flash", EscortLightingMath.Beacon(0.2, 0f) == 0f);
        Check("beacon repeats each period", EscortLightingMath.Beacon(EscortLightingMath.BeaconPeriod * 7 + 0.05, 0f) == 1f);
        Check("half-phase beacon is off when the first flashes", EscortLightingMath.Beacon(0.05, 0.5f) == 0f);
        Check("half-phase beacon flashes half a period later",
            EscortLightingMath.Beacon(EscortLightingMath.BeaconPeriod * 0.5 + 0.05, 0f) == 0f &&
            EscortLightingMath.Beacon(EscortLightingMath.BeaconPeriod * 0.5 + 0.05, 0.5f) == 1f);
        int onSamples = 0;
        for (int i = 0; i < 11000; i++) if (EscortLightingMath.Beacon(i * 0.001, 0f) > 0f) onSamples++;
        Check("beacon duty is about 14 of 110 parts", Math.Abs(onSamples - 1400) <= 20);
        Check("beacon handles negative time", EscortLightingMath.Beacon(-0.05, 0f) == 0f && EscortLightingMath.Beacon(-1.05, 0f) == 1f);
        Check("beacon rejects invalid time", EscortLightingMath.Beacon(double.NaN, 0f) == 0f && EscortLightingMath.Beacon(0, float.NaN) == 0f);
        Check("strobe first flash", EscortLightingMath.Strobe(0.02) == 1f);
        Check("strobe gap between flashes", EscortLightingMath.Strobe(0.1) == 0f);
        Check("strobe second flash", EscortLightingMath.Strobe(0.18) == 1f);
        Check("strobe dark after the double flash", EscortLightingMath.Strobe(0.5) == 0f && EscortLightingMath.Strobe(1.6) == 0f);
        Check("strobe repeats each period", EscortLightingMath.Strobe(EscortLightingMath.StrobePeriod * 3 + 0.17) == 1f);
        Check("strobe rejects invalid time", EscortLightingMath.Strobe(double.PositiveInfinity) == 0f);
    }

    private static void NightWindow()
    {
        Check("21:00 is night", EscortLightingMath.IsNightHour(21) == true);
        Check("03:00 is night", EscortLightingMath.IsNightHour(3) == true);
        Check("00:00 is night", EscortLightingMath.IsNightHour(0) == true);
        Check("20:30 starts night", EscortLightingMath.IsNightHour(20.5) == true);
        Check("20:20 is still day", EscortLightingMath.IsNightHour(20.34) == false);
        Check("05:30 ends night", EscortLightingMath.IsNightHour(5.5) == false);
        Check("05:20 is still night", EscortLightingMath.IsNightHour(5.34) == true);
        Check("noon is day", EscortLightingMath.IsNightHour(12) == false);
        Check("invalid hours are unknown", EscortLightingMath.IsNightHour(double.NaN) == null &&
            EscortLightingMath.IsNightHour(-1) == null && EscortLightingMath.IsNightHour(24) == null);
        Check("Always is on in daylight", EscortLightingMath.Enabled(EscortLightMode.Always, false));
        Check("Off is off at night", !EscortLightingMath.Enabled(EscortLightMode.Off, true));
        Check("Auto follows night", EscortLightingMath.Enabled(EscortLightMode.Auto, true) && !EscortLightingMath.Enabled(EscortLightMode.Auto, false));
        Check("Auto stays on when the time is unknown", EscortLightingMath.Enabled(EscortLightMode.Auto, null));
        Check("an undefined mode is off", !EscortLightingMath.Enabled((EscortLightMode)99, true));
    }

    private static void MountLimits()
    {
        var reachable = Dir(30, 40);
        var clamped = EscortLightingMath.ClampToMount(reachable);
        Check("a reachable direction is unchanged", AngleDegrees(reachable, clamped) < 0.01);
        Check("clamped output has unit length", Near(Length(clamped), 1));
        var up = EscortLightingMath.ClampToMount(new FlightVector(0, 1, 0));
        Check("straight up drops to the minimum depression", Near(DownOf(up), EscortLightingMath.MinDownDegrees, 0.01));
        var level = EscortLightingMath.ClampToMount(new FlightVector(0, 0, 1));
        Check("a level direction drops to the minimum depression", Near(DownOf(level), EscortLightingMath.MinDownDegrees, 0.01) && Near(YawOf(level), 0, 0.01));
        var down = EscortLightingMath.ClampToMount(new FlightVector(0, -1, 0));
        Check("straight down rises to the maximum depression", Near(DownOf(down), EscortLightingMath.MaxDownDegrees, 0.01));
        var behind = EscortLightingMath.ClampToMount(Dir(170, 30));
        Check("a target behind is limited to the right yaw limit", Near(YawOf(behind), EscortLightingMath.MaxYawDegrees, 0.01) && Near(DownOf(behind), 30, 0.01));
        var behindLeft = EscortLightingMath.ClampToMount(Dir(-150, 50));
        Check("a target behind on the left is limited to the left yaw limit", Near(YawOf(behindLeft), -EscortLightingMath.MaxYawDegrees, 0.01));
        Check("a zero direction returns the default aim", AngleDegrees(EscortLightingMath.ClampToMount(new FlightVector(0, 0, 0)), EscortLightingMath.DefaultAim()) < 0.01);
        Check("an invalid direction returns the default aim", AngleDegrees(EscortLightingMath.ClampToMount(new FlightVector(float.NaN, 0, 1)), EscortLightingMath.DefaultAim()) < 0.01);
        Check("the default aim is forward and down", Near(DownOf(EscortLightingMath.DefaultAim()), EscortLightingMath.DefaultDownDegrees, 0.01) &&
            Near(YawOf(EscortLightingMath.DefaultAim()), 0, 0.01));
        var scaled = EscortLightingMath.ClampToMount(new FlightVector(0, -30, 52));
        Check("long input vectors are normalized", Near(Length(scaled), 1));
    }

    private static void Slewing()
    {
        var a = Dir(0, 30);
        var b = Dir(2, 30);
        Check("a small turn reaches the target at once", AngleDegrees(EscortLightingMath.Slew(a, b, 55, 0.1f), b) < 0.01);
        var far = Dir(90, 30);
        var step = EscortLightingMath.Slew(a, far, 55, 0.1f);
        Check("a large turn is limited to rate times time", Near(AngleDegrees(a, step), 5.5, 0.01));
        Check("the limited step turns toward the target", AngleDegrees(step, far) < AngleDegrees(a, far));
        Check("a slewed direction keeps unit length", Near(Length(step), 1));
        var longFrame = EscortLightingMath.Slew(a, far, 55, 5f);
        Check("a long frame is limited like a 0.1 second frame", Near(AngleDegrees(a, longFrame), 5.5, 0.01));
        var opposite = EscortLightingMath.Slew(new FlightVector(0, 0, 1), new FlightVector(0, 0, -1), 55, 0.1f);
        Check("opposite directions turn without invalid numbers", EscortFlightMath.IsFinite(opposite) && Near(Length(opposite), 1) &&
            Near(AngleDegrees(new FlightVector(0, 0, 1), opposite), 5.5, 0.01));
        var straightDown = EscortLightingMath.Slew(new FlightVector(0, -1, 0), new FlightVector(0, 1, 0), 55, 0.1f);
        Check("vertical opposite directions also turn", EscortFlightMath.IsFinite(straightDown) && Near(Length(straightDown), 1));
        Check("a zero rate keeps the current direction", AngleDegrees(EscortLightingMath.Slew(a, far, 0, 0.1f), a) < 0.01);
        Check("an invalid rate keeps the current direction", AngleDegrees(EscortLightingMath.Slew(a, far, float.NaN, 0.1f), a) < 0.01);
        Check("an invalid current direction starts from the target", AngleDegrees(EscortLightingMath.Slew(new FlightVector(float.NaN, 0, 0), far, 55, 0.1f), far) < 0.01);
        var current = a;
        for (int i = 0; i < 40; i++) current = EscortLightingMath.Slew(current, far, 55, 0.05f);
        Check("repeated slewing arrives at the target", AngleDegrees(current, far) < 0.01);
    }

    private static void Sweep()
    {
        bool inside = true, flat = true;
        double minimum = double.MaxValue, maximum = 0;
        for (int i = 0; i < 20000; i++)
        {
            var offset = EscortLightingMath.SweepOffset(i * 0.05);
            double radius = Math.Sqrt((double)offset.X * offset.X + (double)offset.Z * offset.Z);
            minimum = Math.Min(minimum, radius);
            maximum = Math.Max(maximum, radius);
            inside &= radius >= EscortLightingMath.SweepRadiusMin - 0.01 && radius <= EscortLightingMath.SweepRadiusMax + 0.01;
            flat &= offset.Y == 0f && EscortFlightMath.IsFinite(offset);
        }
        Check("the sweep stays between its radius limits", inside);
        Check("the sweep uses most of its radius band", minimum < EscortLightingMath.SweepRadiusMin + 2 && maximum > EscortLightingMath.SweepRadiusMax - 2);
        Check("the sweep stays horizontal and finite", flat);
        var a = EscortLightingMath.SweepOffset(10);
        var b = EscortLightingMath.SweepOffset(10.05);
        double move = Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));
        Check("the sweep moves slowly between frames", move < 0.6);
        Check("invalid sweep time is handled", EscortFlightMath.IsFinite(EscortLightingMath.SweepOffset(double.NaN)));
    }

    private static void GlowSize()
    {
        Check("glow keeps its base size close by", Near(EscortLightingMath.GlowSize(5, 0.2f), 0.2));
        Check("glow grows with distance", EscortLightingMath.GlowSize(400, 0.2f) > EscortLightingMath.GlowSize(150, 0.2f));
        Check("glow growth is capped at twelve times", Near(EscortLightingMath.GlowSize(100000, 0.2f), 2.4));
        Check("invalid glow input gives zero size", EscortLightingMath.GlowSize(float.NaN, 0.2f) == 0f && EscortLightingMath.GlowSize(10, -1f) == 0f);
    }

    private static void Arrival()
    {
        Check("arrival distance default for invalid input", EscortArrivalMath.ClampDistance(float.NaN) == EscortArrivalMath.DefaultDistance);
        Check("arrival distance minimum", EscortArrivalMath.ClampDistance(10) == EscortArrivalMath.MinDistance);
        Check("arrival distance maximum", EscortArrivalMath.ClampDistance(9000) == EscortArrivalMath.MaxDistance);
        Check("arrival distance inside the range is kept", EscortArrivalMath.ClampDistance(650) == 650);
        float preferred = 0.7f;
        var bearings = EscortArrivalMath.CandidateBearings(preferred);
        Check("eight candidate bearings", bearings.Length == EscortArrivalMath.BearingCount);
        Check("the preferred bearing is tried first", Near(bearings[0], preferred, 1e-5));
        Check("the opposite bearing is tried last", Near(Math.Abs(Math.IEEERemainder(bearings[7] - preferred, Math.PI * 2)), Math.PI, 1e-4));
        bool distinct = true;
        for (int i = 0; i < bearings.Length; i++)
            for (int j = i + 1; j < bearings.Length; j++)
                distinct &= Math.Abs(Math.IEEERemainder(bearings[i] - bearings[j], Math.PI * 2)) > 0.5;
        Check("candidate bearings are 45 degrees apart or more", distinct);
        Check("nearer bearings come before farther ones",
            Math.Abs(Math.IEEERemainder(bearings[1] - preferred, Math.PI * 2)) < Math.Abs(Math.IEEERemainder(bearings[3] - preferred, Math.PI * 2)));
        Check("invalid preferred bearing is handled", EscortFlightMath.IsFinite(EscortArrivalMath.CandidateBearings(float.NaN)[0]));
        var caller = new FlightVector(100, 20, -50);
        float east = EscortArrivalMath.PreferredBearing(caller, new FlightVector(400, 25, -50), 0f);
        Check("a mark to the east gives an east bearing", Near(east, Math.PI / 2, 1e-4));
        float north = EscortArrivalMath.PreferredBearing(caller, new FlightVector(100, 0, 250), 1f);
        Check("a mark to the north gives a north bearing", Near(north, 0, 1e-4));
        Check("a mark under the caller uses the caller's facing", Near(EscortArrivalMath.PreferredBearing(caller, new FlightVector(105, 20, -45), 1.2f), 1.2, 1e-5));
        Check("no mark uses the caller's facing", Near(EscortArrivalMath.PreferredBearing(caller, null, -2f), -2, 1e-5));
        Check("an invalid mark uses the caller's facing", Near(EscortArrivalMath.PreferredBearing(caller, new FlightVector(float.NaN, 0, 0), 0.3f), 0.3, 1e-5));
        Check("an invalid facing falls back to north", EscortArrivalMath.PreferredBearing(caller, null, float.NaN) == 0f);
        var start = EscortArrivalMath.StartPoint(caller, east, 700);
        double horizontal = Math.Sqrt(Math.Pow(start.X - caller.X, 2) + Math.Pow(start.Z - caller.Z, 2));
        Check("the start is at the arrival distance", Near(horizontal, 700, 0.01));
        Check("the start is high above the caller", Near(start.Y - caller.Y, EscortArrivalMath.StartHeight, 0.001));
        Check("the start lies on the bearing", start.X > caller.X + 699 && Math.Abs(start.Z - caller.Z) < 0.01);
        Check("the start distance is clamped", Near(Math.Sqrt(Math.Pow(EscortArrivalMath.StartPoint(caller, 0, 99999).Z - caller.Z, 2)), EscortArrivalMath.MaxDistance, 0.01));
        float facing = EscortArrivalMath.FacingYaw(east);
        double fx = Math.Sin(facing), fz = Math.Cos(facing);
        double tx = caller.X - start.X, tz = caller.Z - start.Z, tl = Math.Sqrt(tx * tx + tz * tz);
        Check("the start heading points at the caller", fx * tx / tl + fz * tz / tl > 0.9999);
        Check("fly-in time covers the distance at cruise speed", EscortArrivalMath.FlyInSeconds(700) > (700 - 150) / 30f &&
            EscortArrivalMath.FlyInSeconds(300) < EscortArrivalMath.FlyInSeconds(1200));
    }

    private static void FikaRule()
    {
        Check("no Fika allows the escort", EscortBenchSafetyPolicy.FikaAllowsLocalEscort(false, null, null, null, out var reason) && reason == null);
        Check("a Fika host allows the escort", EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, true, false, false, out reason) && reason == null);
        Check("a Fika client is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, false, true, false, out reason) && reason.Contains("host"));
        Check("a raid hosted elsewhere is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, false, false, false, out reason) && reason != null);
        Check("the headless itself is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, true, false, true, out reason) && reason.Contains("headless"));
        Check("unknown Fika server state is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, null, false, false, out reason) && reason != null);
        Check("unknown Fika client state is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, true, null, false, out reason) && reason != null);
        Check("unknown headless state is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, true, false, null, out reason) && reason != null);
        Check("server and client together is blocked", !EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, true, true, false, out reason));
    }
}
