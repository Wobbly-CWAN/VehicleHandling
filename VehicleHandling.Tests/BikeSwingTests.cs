// Full steering left, right, left at top speed on a scooter, through the mod's own formulas.
// The bike is a flat single-track model with one addition: turning while it leans over takes load off the rear wheel (seen in a full
// simulation). It shows whether the swing grows, not the game's exact angles.
using System;
using VehicleHandling;

internal static class BikeSwingTests
{
    private const float Dt = 1f / 60f, G = 19.62f, Mu = 2f, Base = 2.115f, Zr = -.874f, Zf = Base + Zr, Mass = 72f, Turn = 50f, Down = 15f;      // scooter with its rider

    /// <summary>Sideways tyre force per load, over the slip angle (rad): most at 0.2, 0.7 of it from 0.5 on.</summary>
    private static float Tyre(float slip)
    {
        float s = Math.Abs(slip), f = s < .2f ? 1f - (1f - s / .2f) * (1f - s / .2f) : s < .5f ? 1f - .3f * (s - .2f) / .3f : .7f;
        return Math.Sign(slip) * f;
    }

    internal struct Ride { public float Slip, TurnRate, Ready; }

    /// <summary>steer(t): -1..1, already ramped. Turn rate: mean after 2 s; Ready: when 90% of it was reached first.</summary>
    internal static Ride Run(Func<float, float> steer, float seconds, Func<float, bool> hand = null, float loadShift = 60f)
    {
        float vx = 0, yaw = 0, roll = 0, rollRate = 0, lean = 0, ease = NarrowMath.SlideStart, shift = 0, v = 40f / HandlingMath.Mph, sum = 0; int n = 0;
        var help = new Stabiliser(); var rates = new System.Collections.Generic.List<float>(); var ride = new Ride();
        for (float t = 0; t < seconds; t += Dt)
        {
            float vz = (float)Math.Sqrt(Math.Max(1f, v * v - vx * vx)), b = HandlingMath.RearSlip(vx, vz, yaw, Zr), grip = HandlingMath.Grip(Mu, G, Down, v, 50f), s = steer(t);
            bool pull = hand != null && hand(t);
            float most = NarrowMath.Lock(30f, Base, v, .8f * grip);
            ease = NarrowMath.SlideFrom(ease, pull, Dt);
            most *= NarrowMath.SlideEase(s, b, vz, ease);
            float angle = HandlingMath.SteerAngle(s, most, 30f, b, vz), want = NarrowMath.LeanTarget(NarrowMath.TurnAsked(v, angle, Base, grip), G, NarrowMath.ScooterLean);
            lean = HandlingMath.MoveTowards(lean, want, NarrowMath.LeanRate(Preset.Middle) * Dt);
            float push = help.Step(SlideMode.Growth, 1f, true, Dt, b, v, vz, yaw, 1f, pull, 10f);
            for (int i = 0; i < 10; i++)
            {
                float dt = Dt / 10, whole = Mass * G + Down * v;
                rollRate += NarrowMath.RollAccel(roll, lean, rollRate, 0f, 0f) * dt; roll += rollRate * HandlingMath.Deg * dt;
                shift += (loadShift * yaw * rollRate - shift) * dt / .05f;                                   // N, + = onto the rear wheel
                float rear = Math.Max(0f, whole * Zf / Base + shift), front = Math.Max(0f, whole - rear);
                float ff = -Tyre((float)Math.Atan((vx + yaw * Zf) / vz) - angle / HandlingMath.Deg) * Mu * front, fr = -Tyre((float)Math.Atan((vx + yaw * Zr) / vz)) * (pull ? .4f : 1f) * Mu * rear;
                vx += ((ff + fr) / Mass - yaw * vz) * dt; yaw += ((ff * Zf + fr * Zr) / Turn + push) * dt;
            }
            ride.Slip = Math.Max(ride.Slip, Math.Abs(b) * HandlingMath.Deg);
            rates.Add(yaw * HandlingMath.Deg); if (t > 2f) { sum += yaw * HandlingMath.Deg; n++; }
        }
        ride.TurnRate = sum / Math.Max(1, n); ride.Ready = rates.FindIndex(r => r >= .9f * ride.TurnRate) * Dt;
        return ride;
    }

    /// <summary>Sides changed every period seconds. Keyboard: from 0 at 3 per second; stick: across in 0.1 s.</summary>
    internal static Func<float, float> Weave(float period, bool stick)
    {
        float now = 0;
        return t => { float to = (int)((t + period / 2) / period) % 2 == 0 ? 1 : -1; if (!stick && now * to < 0) now = 0; return now = HandlingMath.MoveTowards(now, to, (stick ? 20f : 3f) * Dt); };
    }

    public static void Run(Action<bool, string> check)
    {
        float E(float steer, float deg, float vz = 18, float from = NarrowMath.SlideStart) => NarrowMath.SlideEase(steer, deg / HandlingMath.Deg, vz, from);
        bool Is(float a, float b) => Math.Abs(a - b) < 1e-4f;
        check(NarrowMath.SlideSteer == NarrowMath.SlideSteerDefault, "the fix is on unless the test plugin switches it off");
        check(E(1, -8) == 1 && E(-1, 8) == 1 && E(1, 0) == 1 && E(0, -40) == 1, "bikes: all of the steering up to 8 degrees of rear slip");
        check(Is(E(1, -12), .6f) && Is(E(-1, 12), .6f) && Is(E(1, -16), .2f) && Is(E(-.3f, 80), .2f), "bikes: 60% at 12, 20% from 16 degrees, both sides");
        check(E(1, 30) == 1 && E(-1, -30) == 1, "bikes: steering against a slide is never eased");
        check(E(1, -170, -5) == 1 && E(-1, 170, -5) == 1, "bikes: nothing in reverse");
        float f = NarrowMath.SlideFrom(NarrowMath.SlideStart, true, Dt); check(f == 35 && E(1, -34, 18, f) == 1, "bikes: a handbrake slide keeps its steering");
        int k = 0; while (f > NarrowMath.SlideStart && k < 200) { f = NarrowMath.SlideFrom(f, false, Dt); k++; } check(k >= 40 && k <= 42, "bikes: 27 degrees back to normal in 0.7 s after it: " + k);

        float worst = 0, before = 0; var where = "";
        foreach (var stick in new[] { false, true })
            for (float p = .3f; p < 1.05f; p += .05f)
            {
                float a = Run(Weave(p, stick), 6).Slip; worst = Math.Max(worst, a);
                NarrowMath.SlideSteer = 1; float o = Run(Weave(p, stick), 6).Slip; NarrowMath.SlideSteer = NarrowMath.SlideSteerDefault;
                if (o > before) { before = o; where = $"{(stick ? "stick" : "keys")}, every {p:0.00} s"; }
            }
        check(worst < 20, $"bikes: left-right-left at top speed stays under 20 degrees of rear slip: {worst:0}");
        check(before > 45, $"bikes: without the fix the same test bike spins: {before:0} ({where})");

        // a jump: takes off at 60 mph turning 75 deg/s with the nose 5 degrees into the turn, flies 0.6 s
        float Fly(float turning, float nose)
        {
            float off = -nose / HandlingMath.Deg, y = turning / HandlingMath.Deg, air = 0, v = 60f / HandlingMath.Mph;      // off: the way it flies, seen from the nose, + = right
            for (int i = 0; i < 36; i++) { air += Dt; if (air > NarrowMath.AirWait) y += NarrowMath.AirYaw(v * (float)Math.Sin(off), v * (float)Math.Cos(off), y) * Dt; off -= y * Dt; }
            return Math.Abs(off) * HandlingMath.Deg;
        }
        float with = Fly(75, 5), left = Fly(-75, -5); NarrowMath.AirHelp = false; float without = Fly(75, 5); NarrowMath.AirHelp = true;
        check(with < 10 && Math.Abs(with - left) < .01f, $"bikes: after a jump out of a turn it lands within 10 degrees of the way it flies: {with:0.0}, {left:0.0}");
        check(without > 45, $"bikes: without the help it lands sideways: {without:0}");
        check(NarrowMath.AirYaw(0, 20, 0) == 0 && NarrowMath.AirYaw(5, -20, 1) == 0 && NarrowMath.AirYaw(1, 2, 1) == 0, "bikes: nothing in the air when it flies straight, backwards or slowly");
        check(NarrowMath.AirYaw(9, 9, 0) == NarrowMath.AirMost && NarrowMath.AirYaw(-9, 9, 0) == -NarrowMath.AirMost, "bikes: the help in the air has a limit, both sides");

        Func<float, float> Hold(float rate) { float now = 0; return _ => now = HandlingMath.MoveTowards(now, 1, rate * Dt); }
        foreach (var rate in new[] { 3f, 20f })
        {
            var a = Run(Hold(rate), 5); NarrowMath.SlideSteer = 1; var o = Run(Hold(rate), 5); NarrowMath.SlideSteer = NarrowMath.SlideSteerDefault;
            check(Math.Abs(a.TurnRate - o.TurnRate) < .5f && Math.Abs(a.Ready - o.Ready) < .02f, $"bikes: a normal hard turn is unchanged: {a.TurnRate:0.0} against {o.TurnRate:0.0} deg/s, there after {a.Ready:0.00} against {o.Ready:0.00} s");
        }
    }
}
