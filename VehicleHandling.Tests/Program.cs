using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VehicleHandling;
using H = VehicleHandling.HandlingMath;

const float G = 19.62f, Dt60 = 1f / 60f, Dt30 = 1f / 30f;
int failures = 0, checks = 0;
void Check(bool ok, string what) { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + what); } }

var golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden-handling.json"))).RootElement;
float F(JsonElement e, string name) => (float)e.GetProperty(name).GetDouble();

// ---- golden vectors
int locks = 0; double worstLock = 0;
foreach (var r in golden.GetProperty("limit").EnumerateArray())
{
    float want = F(r, "want");
    float got = H.Lock(F(r, "maxAngle"), F(r, "wheelbase"), F(r, "grip"), F(r, "downForce"), F(r, "mass"), G, F(r, "speed"), F(r, "factor"));
    double rel = Math.Abs(got - want) / Math.Max(1e-9, Math.Abs(want));
    worstLock = Math.Max(worstLock, rel); locks++;
    Check(rel <= 1e-4, $"lock {r.GetProperty("car").GetString()} v {F(r, "speed")}: {got} want {want}");
}
int depths = 0; double worstDepth = 0;
foreach (var r in golden.GetProperty("depth").EnumerateArray())
{
    float want = F(r, "want"), got = H.Depth(F(r, "now"), F(r, "preset"), F(r, "track"), F(r, "grip"), F(r, "leanPerMetre"), F(r, "driver"));
    double rel = Math.Abs(got - want) / Math.Max(1e-9, Math.Abs(want));
    worstDepth = Math.Max(worstDepth, rel); depths++;
    Check(rel <= 1e-4, $"depth {r.GetProperty("car").GetString()}: {got} want {want}");
}
int steps = 0; double worstStab = 0;
foreach (var run in golden.GetProperty("stabiliser").EnumerateArray())
{
    var mode = run.GetProperty("mode").GetString() == "growth" ? SlideMode.Growth : SlideMode.Handbrake;
    var stab = new Stabiliser();
    float dt = F(run, "dt");
    foreach (var row in run.GetProperty("rows").EnumerateArray())
    {
        var c = row.EnumerateArray().Select(e => (float)e.GetDouble()).ToArray();   // rearSlip,speed,forward,yaw,hand,returning,want
        float a = stab.Step(mode, 1f, true, dt, c[0], c[1], c[2], c[3], 1f, c[4] > 0 || c[5] > 0, 10f);
        double d = Math.Abs(a - c[6]);
        worstStab = Math.Max(worstStab, d); steps++;
        Check(d <= 2e-4, $"stabiliser {run.GetProperty("car").GetString()} {run.GetProperty("case").GetString()} {mode} step {steps}: {a} want {c[6]}");
    }
}
Check(locks == 48 && depths == 24 && steps == 1195, $"vector counts {locks}/48, {depths}/24, {steps}/1195");
Console.WriteLine($"golden: {locks} locks (worst rel {worstLock:G2}), {depths} depths (worst rel {worstDepth:G2}), {steps} stabiliser steps (worst abs {worstStab:G2})");

// ---- stabiliser edges
float[] Slide(float sign, int n, float v = 20f, float vz = 20f, float grounded = 1f, SlideMode mode = SlideMode.Growth, float growth = 0.02f)
{
    var s = new Stabiliser();
    return Enumerable.Range(0, n).Select(i => s.Step(mode, 1f, true, Dt60, sign * (0.3f + growth * i), v, vz, sign * 0.8f, grounded, false, 35f)).ToArray();
}
var right = Slide(1, 20);
Check(right[0] == 0 && right[1] == 0, "stabiliser 0 on the first two samples");
Check(right[2] > 0, "stabiliser acts on the third sample");
Check(right.Zip(Slide(-1, 20), (a, b) => Math.Abs(a + b)).All(d => d < 1e-6f), "mirrored input, mirrored output");
Check(Slide(1, 20, vz: -5f).All(a => a == 0), "0 in reverse");
Check(Slide(1, 20, v: 2.9f, vz: 2.9f).All(a => a == 0), "0 below 3 m/s");
Check(Slide(1, 20, grounded: 0.49f).All(a => a == 0), "0 with under half the wheels grounded");
Check(Slide(1, 20, growth: 0.3f).All(a => Math.Abs(a) <= 12f) && Slide(1, 20, growth: 0.3f).Any(a => a == 12f), "never above 12");
Check(Slide(1, 20, mode: SlideMode.Off).All(a => a == 0), "0 in mode Off");
{
    var s = new Stabiliser();
    for (int i = 0; i < 10; i++) s.Step(SlideMode.Growth, 1f, true, Dt60, 0.3f + 0.02f * i, 20, 20, 0.8f, 1f, false, 35f);
    s.Step(SlideMode.Growth, 1f, true, Dt60, 0.5f, 20, 20, 0.8f, 0f, false, 35f);      // airborne
    var after = Enumerable.Range(0, 3).Select(i => s.Step(SlideMode.Growth, 1f, true, Dt60, 0.3f + 0.02f * i, 20, 20, 0.8f, 1f, false, 35f)).ToArray();
    Check(after[0] == 0 && after[1] == 0 && after[2] > 0, "three fresh samples after landing");
}

// ---- substeps
{
    int N(float dt, float mph, float mass) => H.SubstepsAbove(dt, mph / H.Mph, mass, G, 100, 4, 5f, 20f);
    Check(N(Dt60, 12, 1000) == 15 && N(Dt60, 60, 1000) == 15 && N(Dt60, 90, 600) == 15, "1/60: always 15");
    Check(N(1f / 30, 60, 1000) == 5 && N(1f / 30, 40, 1000) == 7 && N(1f / 30, 20, 1000) == 13 && N(1f / 30, 12, 1000) == 15, "1/30: fewer when fast (Saloon 5, 7, 13, 15)");
    Check(N(1f / 30, 40, 600) == 5 && N(1f / 30, 20, 600) == 8, "1/30: QuadBike 5 and 8");
}

// ---- where the push back starts
{
    // a steady 20 degree slide: nothing grows, so only the push back acts
    float Steady(bool hand, int steps, float freeHold)
    {
        var s = new Stabiliser(); float a = 0;
        for (int i = 0; i < steps; i++) a = s.Step(SlideMode.Growth, 1f, true, Dt60, 20f / H.Deg, 20, 20, 0.8f, 1f, hand, freeHold);
        return a;
    }
    Check(Steady(true, 120, 10f) == 0f, "handbrake on: a steady 20 degree slide is left alone");
    Check(Math.Abs(Steady(false, 120, 10f) - 16f * 10f / H.Deg) < 1e-4f, "handbrake off: pushed back past 10 degrees");
    Check(Steady(false, 20, 10f) == 0f, "the start angle comes down at 40 deg/s, not at once");
    Check(Steady(false, 120, 35f) == 0f, "35 switches it off");
}

// ---- brake
foreach (float dt in new[] { Dt60, Dt30 })
    foreach (float build in new[] { 0.15f, 0.25f, 0.35f, 0.6f })
    {
        float level = 0; int n = 0;
        while (level < 1f && n < 1000) { level = H.BrakeLevel(level, dt, build); n++; }
        Check(Math.Abs(n * dt - build) <= dt + 1e-4f, $"brake level full after {n * dt:F3} s, build {build}, dt {dt:F4}");
    }
Check(H.BrakeLevel(0, Dt60, 0f) == 1f, "no build-up: full at once");
Check(H.BrakeTorque(30000f, 1f, 250f, 0.6f, 28f, 2f, G) == 250f * 0.6f * 28f, "brake torque at full level, peak limits");
Check(Math.Abs(H.BrakeTorque(30000f, 1f, 250f, 0.6f, 38f, 2f, G) - 250f * 0.6f * 0.82f * 2f * G) < 1e-2f, "brake torque, grip limits");
Check(H.BrakeTorque(100f, 1f, 250f, 0.6f, 28f, 2f, G) == 100f, "never above the game's value");

// ---- handbrake grip
foreach (float dt in new[] { Dt60, Dt30 })
{
    float front = 2f, rear = 2f; int n = 0;
    while ((front > 1f || rear > 0.6f) && n < 1000) { H.HandbrakeGrip(ref front, ref rear, 2f, true, 0.6f, 0.4f, dt); n++; }
    Check(Math.Abs(front - 1f) < 1e-5f && Math.Abs(rear - 0.6f) < 1e-5f, $"handbrake grip 1.0/0.6, got {front}/{rear}");
    Check(Math.Abs(n * dt - 0.14f) <= dt + 1e-4f, $"grip down in {n * dt:F3} s (0.14), dt {dt:F4}");
    int nf = 0, nr = 0; n = 0;
    while ((front < 2f || rear < 2f) && n < 1000) { H.HandbrakeGrip(ref front, ref rear, 2f, false, 0.6f, 0.4f, dt); n++; if (front >= 2f && nf == 0) nf = n; if (rear >= 2f && nr == 0) nr = n; }
    Check(Math.Abs(nf * dt - 0.2f) <= dt + 1e-4f && Math.Abs(nr * dt - 0.28f) <= dt + 1e-4f, $"grip back front {nf * dt:F3} s (0.2), rear {nr * dt:F3} s (0.28)");
    front = 1f; rear = 0.6f; H.HandbrakeGrip(ref front, ref rear, 2f, false, 0.6f, 0f, dt);
    Check(front == 2f && rear == 2f, "grip return 0: at once");
}

// ---- heavy springs (values from the game data; depth at the Heavy preset)
bool Heavy(float mass, float downForce, float topMph, float depth, float[] x, float k, float travel, float target) =>
    H.HeavyAllowed(mass, downForce, 2f, G, Math.Min(60f, topMph) / H.Mph, x.Select(_ => depth).ToArray(), x,
        x.Select(_ => k).ToArray(), x.Select(_ => travel).ToArray(), x.Select(_ => target).ToArray());
Check(!Heavy(1000, 100, 80, 0.35f, new[] { -1.237f, 1.237f, -1.237f, 1.237f }, 35000, 0.2f, 0.5f), "heavy springs refused for the Taxi");
Check(!Heavy(100, 10, 60, 0.35f, new[] { -1.2489f, 1.2502f, -1.2489f, 1.2502f }, 6500, 0.29f, 0.81f), "heavy springs refused for the GoCart");
Check(!Heavy(1200, 100, 50, 0.706477f, new[] { -1.6565f, 1.6681f, -1.6565f, 1.6681f }, 35000, 0.35f, 0.5f), "heavy springs refused for the DumpTruck");
Check(Heavy(1000, 100, 100, 0.35f, new[] { -1.21f, 1.23f, -1.236f, 1.23f }, 35000, 0.35f, 0.3f), "heavy springs accepted for the Saloon");
Check(Heavy(800, 100, 100, 0.35f, new[] { -1.2343f, 1.2649f, -1.1666f, 1.1733f }, 35000, 0.35f, 0.5f), "heavy springs accepted for the Jeep");
Check(!Heavy(600, 100, 40, 0.161f, new[] { -0.6196f, 0.642f, -0.6196f, 0.642f }, 35000, 0.35f, 0.3f), "heavy springs refused for the QuadBike");
Check(!Heavy(800, 100, 80, 0.204f, new[] { -0.761f, 0.78f, -0.761f, 0.78f }, 35000, 0.35f, 0.5f), "heavy springs refused for the ClownCar");
Check(Math.Abs((0.35f + H.ExtraTravel) * (1f - H.HeavyTarget(0.3f, 0.35f)) - 0.35f * 0.7f) < 1e-5f, "heavy target keeps the compression room");

// ---- steering
float lockDeg = H.Lock(30, 3.39f, 2, 100, 1000, G, 26.8f, 0.9f);
Check(H.SteerAngle(1, lockDeg, 30, 0.2f, 20) > lockDeg, "countersteer raises the lock when steering into the slide");
Check(H.SteerAngle(-1, lockDeg, 30, -0.2f, 20) < -lockDeg, "and mirrored");
Check(H.SteerAngle(-1, lockDeg, 30, 0.2f, 20) == -lockDeg, "not when steering the other way");
Check(H.SteerAngle(1, lockDeg, 30, 0.2f, -20) == lockDeg, "not in reverse");
Check(H.SteerAngle(1, lockDeg, 30, 2f, 20) == 35f, "countersteer lock is capped at max(35, maxAngle)");
Check(H.RearSlip(0.5f, 0.5f, 1f, -1.5f) == 0f, "rear slip 0 below 1 m/s");
Check(Math.Abs(H.RearSlip(3f, 20f, 2f, -1.5f)) < 1e-6f, "no rear slip when the rear axle tracks");

// ---- camera heading
{
    // 71 deg/s for 3 s, then straight: trail at the end of the turn, time to within 2 deg of straight, overshoot
    (float trail, float settle, float over) Turn(float lag, int fps, float rate = 71f)
    {
        var c = new CameraHeading(); float dt = 1f / fps, car = 350f, y = 350f, trail = 0, settle = -1, over = 0;
        for (int i = 0; i < 6 * fps; i++)
        {
            bool turning = i < 3 * fps;
            if (turning) car += rate * dt;
            y = c.Step(y, car % 360f, CameraHeading.SmoothTime(lag), dt);
            float behind = CameraHeading.Wrap(car - y);
            if (turning) trail = behind; else { if (settle < 0 && Math.Abs(behind) < 2f) settle = (float)i / fps - 3f; over = Math.Max(over, -behind); }
        }
        return (trail, settle, over);
    }
    foreach (int fps in new[] { 30, 60, 144 })
    {
        var half = Turn(50, fps); var full = Turn(100, fps); var little = Turn(1, fps);
        Check(Math.Abs(half.trail - 14.2f) < 1.3f, $"camera at 50%, {fps} fps: trails {half.trail}, want 14.2 behind the car");
        Check(Math.Abs(full.trail - 28.4f) < 1.3f, $"camera at 100%, {fps} fps: trails {full.trail}, want 28.4");
        Check(half.settle > 0.1f && half.settle < 0.5f && full.settle < 1f, $"camera settles, {fps} fps: {half.settle} and {full.settle} s");
        Check(half.over < 0.01f && full.over < 0.01f && little.over < 0.01f, $"camera doesn't overshoot, {fps} fps");
        Check(Math.Abs(Turn(100, fps, 300f).trail - 40f) < 0.01f, $"camera trails at most 40 deg, {fps} fps");
        Check(Turn(50, fps, -71f).trail < -12f, $"camera left turn mirrors, {fps} fps");
    }
    var s = new CameraHeading(); float h = 0f, last = 0f, jump = 0f;      // starts 170 deg off, as after reversing: swings round, no snap to 40
    for (int i = 0; i < 120; i++) { h = s.Step(h, 170f, 0.2f, Dt60); jump = Math.Max(jump, Math.Abs(CameraHeading.Wrap(h - last))); last = h; }
    Check(jump < 13f && Math.Abs(h - 170f) < 0.1f, $"camera swings round softly: largest step {jump}, ends at {h}");
    Check(s.Step(12f, 80f, 0.2f, 0f) == 12f && s.Step(12f, 80f, 0f, Dt60) == 12f, "camera: nothing while paused or at 0");
    Check(CameraHeading.Wrap(359f) == -1f && CameraHeading.Wrap(-359f) == 1f && CameraHeading.Wrap(540f) == 180f, "wrap");
}

// ---- a slider moved in the same Apply as a feel
{
    var hand = new HandEdits();
    hand.Mark("LeanDepth", 7);
    Check(hand.Keeps("LeanDepth", 7) && !hand.Keeps("LeanDepth", 8) && !hand.Keeps("BrakePeak", 7), "hand edits hold for their own frame only");
}

// ---- classes: the rule against every car in scope (mass, wheelbase, largest angle where it matters)
{
    void Class(VehicleClass want, string list)
    {
        foreach (var e in list.Split(';'))
        {
            var f = e.Split(','); float m = float.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture), l = float.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture);
            var got = ClassTuning.Of(m, l, f.Length > 3 ? float.Parse(f[3]) : 30f);
            Check(got == want, $"class of {f[0]}: {got}, want {want}");
        }
    }
    Class(VehicleClass.Small, "GoCart,100,3.0;CaveManCar,500,3.2;QuadBike,600,1.9;QuadBike_Jungle,600,1.9;GolfCart,600,2.8;ClownCar,800,2.5");
    Class(VehicleClass.Cars, "LabRaceCar,500,3.5;JellyCar,600,4.6;Sports_Car,600,5.4;ToxicWaste_Car,600,5.8;RocketCar,600,7.0;Jeep,800,3.2;FBI,800,3.8;MuscleCar,800,4.8;OldCar,800,5.0;Taxi,1000,3.4;Convertable,1000,3.4;Saloon,1000,3.4;HatchBack,1000,3.4;PoliceCar,1000,3.4;PizzaDelivery,1000,3.8;Estate,1000,3.8;Pickup,1000,3.8;Police_Super_Car,1000,4.5;MoonBuggy,1000,4.5;FormulaWobbly,1000,6.5,45");
    Class(VehicleClass.Heavy, "FlatBedTruck_01,1000,5.0;FlatBedTruck_02,1000,5.0;Ambulance,1000,5.0;TreeCutter,1000,5.0;Limo,1000,8.6;DumpTruck,1200,3.9;IceCream_Truck,1200,5.0;LabWaterBottleCar,1200,6.4;MonsterTruck,1500,3.4;GarbageTruck,1500,5.0;DeliveryTruck,1500,5.0;CamperVan,1500,5.1;CamperVan_Jungle,1500,5.1;FireTruck,1500,10.1;Bus,2000,4.9;Bus_Jungle,2000,4.9");
    Check(ClassTuning.Of(0, 3, 30) == VehicleClass.Cars && ClassTuning.Of(float.NaN, 3, 30) == VehicleClass.Cars && ClassTuning.Of(1500, -1, 30) == VehicleClass.Cars, "class of nonsense: Cars");
}

// ---- three-wheeler: steering eases off once it leans out of the turn
Check(NarrowMath.TiltEase(8f, 1f) == 1f && NarrowMath.TiltEase(-20f, 1f) == 1f && NarrowMath.TiltEase(20f, 0f) == 1f, "no easing up to 8 degrees, leaning in, or with straight wheels");
Check(Math.Abs(NarrowMath.TiltEase(14f, 1f) - .2f) < 1e-5f && Math.Abs(NarrowMath.TiltEase(-11f, -1f) - .6f) < 1e-5f && Math.Abs(NarrowMath.TiltEase(40f, .5f) - .2f) < 1e-5f, "full easing at 14, half way at 11, both sides");

// ---- class values
{
    var g = new TuningValues { Feel = Preset.Heavy, HeavySprings = true, LeanDepth = .35f, BrakePeak = 24, BrakeBuildUp = .35f, SteeringLimit = .9f, OverallGrip = 2, HandbrakeRearGrip = .6f, GripReturn = .4f, SlideControlMode = 0, SlideControlStrength = 100, LeanAngle = 22, TurnBraking = 40, TipLimit = 1.2f };
    var c = new ClassTuning();
    foreach (VehicleClass k in Enum.GetValues(typeof(VehicleClass)))
    {
        var want = g;
        if (k == VehicleClass.Bikes) { want.SteeringLimit = .8f; want.HandbrakeRearGrip = .8f; }      // the bikes' own starting values
        Check(c.Resolve(k, g).Equals(want), $"{k} starts equal to the global values");
    }
    for (int i = 0; i < ClassTuning.Tunes; i++) { var v = g; v[(Tune)i] = -5; Check(v[(Tune)i] == -5 && Enumerable.Range(0, ClassTuning.Tunes).Count(j => v[(Tune)j] != g[(Tune)j]) == 1, $"index {(Tune)i}"); }
    c.SetFeel(VehicleClass.Small, ClassFeel.Light, 1);
    var s = c.Resolve(VehicleClass.Small, g);
    Check(s.Feel == Preset.Light && s.LeanDepth == .20f && s.BrakePeak == 32 && s.BrakeBuildUp == .15f && !s.HeavySprings && s.OverallGrip == 2, "a class feel sets four values");
    Check(c.Resolve(VehicleClass.Cars, g).Equals(g), "and leaves the other classes alone");
    c.Set(VehicleClass.Small, Tune.LeanDepth, .25f, 2); c.Set(VehicleClass.Small, Tune.OverallGrip, 1.8f, 2);
    Check(c.Resolve(VehicleClass.Small, g).LeanDepth == .25f && c.Inherited(VehicleClass.Small, g).LeanDepth == .20f, "a class slider beats its feel");
    // one Apply (frame 5): slider first, then feel; then the other order; then a feel alone
    c.Set(VehicleClass.Small, Tune.LeanDepth, .11f, 5); c.SetFeel(VehicleClass.Small, ClassFeel.Middle, 5);
    Check(c.Own(VehicleClass.Small, Tune.LeanDepth) == .11f, "slider then feel in one Apply keeps the slider");
    c.SetFeel(VehicleClass.Small, ClassFeel.Heavy, 6); c.Set(VehicleClass.Small, Tune.LeanDepth, .12f, 6);
    Check(c.Own(VehicleClass.Small, Tune.LeanDepth) == .12f, "feel then slider too");
    c.SetFeel(VehicleClass.Small, ClassFeel.Light, 7);
    Check(c.Own(VehicleClass.Small, Tune.LeanDepth) == null && c.Own(VehicleClass.Small, Tune.OverallGrip) == 1.8f, "a feel alone clears its three sliders only");

    // the file
    c.Set(VehicleClass.Heavy, Tune.SlideControlMode, (float)(int)SlideMode.Off, 8);
    var was = System.Globalization.CultureInfo.CurrentCulture;
    System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
    string text = c.Save(); var d = new ClassTuning(); var bad = d.Load(text);
    System.Globalization.CultureInfo.CurrentCulture = was;
    Check(bad.Count == 0 && d.Save() == text && text.Contains("OverallGrip = 1.8\n") && text.Contains("SlideControlMode = Off"), "file round trip, also with a comma locale:\n" + text);
    foreach (VehicleClass k in Enum.GetValues(typeof(VehicleClass))) Check(d.Resolve(k, g).Equals(c.Resolve(k, g)), $"{k} is the same after the round trip");
    string odd = "# mine\r\n[class Boats]\r\nFeel = Heavy\r\n[class Small]\r\nLeanDepth = 9\r\nBrakePeak = lots\r\nFeel = 7\r\nWheelie = 3\r\n[vehicle Vehicle_Saloon]\r\nLeanDepth = 0.2\r\n";
    bad = d.Load(odd); text = d.Save();
    Check(bad.Count == 2 && d.Own(VehicleClass.Small, Tune.LeanDepth) == .40f && d.Own(VehicleClass.Small, Tune.BrakePeak) == null && d.Feel(VehicleClass.Small) == ClassFeel.AsAll, "bad values ignored, out of range clamped");
    Check(text.Contains("# mine") && text.Contains("[class Boats]\nFeel = Heavy") && text.Contains("Wheelie = 3") && text.Contains("[vehicle Vehicle_Saloon]\nLeanDepth = 0.2"), "unknown sections and keys survive:\n" + text);
    d.Clear(); Check(d.Resolve(VehicleClass.Small, g).Equals(g) && d.Save().Contains("[class Boats]") && !d.Save().Contains("LeanDepth = 0.4"), "clear");
    Check(new ClassTuning().Load("").Count == 0, "an empty file");
}

// ---- bikes and the three-wheeler: vectors made separately in Python
{
    var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bikes2-golden.json"))).RootElement;
    int count = 0;
    foreach (var set in vectors.EnumerateObject())
        foreach (var r in set.Value.EnumerateArray())
        {
            float V(string s) => (float)r.GetProperty(s).GetDouble();
            bool B(string s) => r.GetProperty(s).GetBoolean();
            float got = set.Name switch
            {
                "lock" => NarrowMath.Lock(V("maxAngle"), V("L"), V("v"), V("accel")),
                "lean" => NarrowMath.LeanTarget(NarrowMath.TurnAsked(V("v"), V("steer"), V("L"), V("grip")), G, V("cap")),
                "roll" => NarrowMath.RollAccel(V("roll"), V("target"), V("rate"), V("spring"), V("fwd")),
                "ease" => NarrowMath.Ease(V("ease"), V("asked"), V("yaw"), V("v"), V("grip"), V("slip"), V("dt")),
                "brake" => NarrowMath.BrakeTorque(V("game"), V("level"), V("load"), V("mass"), V("radius"), V("peak"), V("turning"), V("ease"), B("rear"), V("mu"), G),
                "tip" => NarrowMath.TipHalf(V("xf"), V("zf"), V("xl"), V("zl"), V("xr"), V("zr")),
                "hill" => NarrowMath.FalseHillPush(V("mph"), V("torque"), B("hand"), V("top"), V("tilt"), V("fwd")),
                _ => float.NaN,
            };
            float want = V("want");
            count++;
            Check(Math.Abs(got - want) <= 1e-3f * Math.Max(1f, Math.Abs(want)), $"bikes {set.Name}: {got} want {want}");
        }
    Check(count == 420, $"420 bike vectors, read {count}");
}

// ---- bikes, by hand
{
    float turn = NarrowMath.TurnAsked(10f, 10f, 2f, 40f), want = NarrowMath.LeanTarget(turn, G, 22f);
    Check(turn > 0 && want < 0 && NarrowMath.RollAccel(0f, want, 0f, 2f, 0f) < 0, "a right turn (positive steering) leans right: negative roll");
    Check(NarrowMath.RollAccel(80f, 0f, 1f, 2f, 0f) == 0f, "no roll help at 80 degrees");
    float ease = NarrowMath.Ease(0f, 20f, 0f, 20f, 40f, 0f, Dt60);
    Check(ease == 1f, $"brake ease to 1 in one step, got {ease}");
    int n = 0;
    while (ease > 1e-4f && n < 100) { ease = NarrowMath.Ease(ease, 0f, 0f, 20f, 40f, 0f, Dt60); n++; }
    Check(n == 20, $"and back in 20 steps at 1/60, got {n}");
    Check(NarrowMath.LeanRate(Preset.Light) == 130f && NarrowMath.LeanRate(Preset.Middle) == 100f && NarrowMath.LeanRate(Preset.Heavy) == 80f, "lean rate per feel");
    Check(NarrowMath.FalseHillPush(10f, 300f, false, 60f, 20f, (float)Math.Sin(6.0 / H.Deg)) == 0f, "no push taken back with the nose up 6 degrees");
    Check(NarrowMath.FalseHillPush(10f, 300f, false, 60f, 20f, 0f) == NarrowMath.HillPush, "taken back when only the lean tilts it");
}

// ---- the two new classes
{
    var g = new TuningValues { Feel = Preset.Heavy, HeavySprings = true, LeanDepth = .35f, BrakePeak = 24, BrakeBuildUp = .35f, SteeringLimit = .9f, OverallGrip = 2, HandbrakeRearGrip = .6f, GripReturn = .4f, SlideControlMode = 0, SlideControlStrength = 100 };
    var c = new ClassTuning();
    Check(ClassTuning.Classes == 5 && Enum.GetValues(typeof(VehicleClass)).Length == 5 && ClassTuning.Tunes == 12 && Enum.GetValues(typeof(Tune)).Length == 12, "five classes, twelve values");
    var cars = c.Resolve(VehicleClass.Cars, g);
    Check(cars.SteeringLimit == .9f && cars.HandbrakeRearGrip == .6f && cars.LeanAngle == 22f && cars.TurnBraking == 40f && cars.TipLimit == 1.2f, "cars keep the global steering limit and rear grip");
    var other = g; other.SteeringLimit = 1.05f; other.HandbrakeRearGrip = .5f;
    var bikes = c.Resolve(VehicleClass.Bikes, other);
    Check(bikes.SteeringLimit == .8f && bikes.HandbrakeRearGrip == .8f && c.Resolve(VehicleClass.Cars, other).SteeringLimit == 1.05f && c.Resolve(VehicleClass.ThreeWheeler, other).SteeringLimit == 1.05f,
        "the bikes' steering limit and rear grip stay when the global ones change");
    var light = g; light.BrakePeak = 32; light.Feel = Preset.Light; light.BrakeBuildUp = .15f;
    Check(c.Resolve(VehicleClass.Bikes, light).BrakePeak == 32 && c.Resolve(VehicleClass.Bikes, light).Feel == Preset.Light, "bikes' hardest braking follows the global feel");

    var three = new ClassTuning();
    var bad = three.Load("[class Small]\nFeel = Light\n[class Cars]\nLeanDepth = 0.2\n[class Heavy]\nBrakePeak = 30\n");
    Check(bad.Count == 0 && three.Feel(VehicleClass.Small) == ClassFeel.Light && three.Own(VehicleClass.Cars, Tune.LeanDepth) == .2f && three.Own(VehicleClass.Heavy, Tune.BrakePeak) == 30f
        && three.Feel(VehicleClass.Bikes) == ClassFeel.AsAll && three.Own(VehicleClass.ThreeWheeler, Tune.TipLimit) == null, "a file of three classes loads with nothing ignored");

    c.Set(VehicleClass.Bikes, Tune.LeanAngle, 15f, 1); c.Set(VehicleClass.Bikes, Tune.TurnBraking, 60f, 1); c.Set(VehicleClass.ThreeWheeler, Tune.TipLimit, .7f, 1);
    var d = new ClassTuning(); bad = d.Load(c.Save());
    Check(bad.Count == 0 && d.Own(VehicleClass.Bikes, Tune.LeanAngle) == 15f && d.Own(VehicleClass.Bikes, Tune.TurnBraking) == 60f && d.Own(VehicleClass.ThreeWheeler, Tune.TipLimit) == .7f
        && d.Resolve(VehicleClass.ThreeWheeler, g).TipLimit == .7f, "the new values survive a round trip");
    bad = d.Load("[class Bikes]\nLeanAngle = 90\nTurnBraking = 1\n[class ThreeWheeler]\nTipLimit = 5\n");
    Check(bad.Count == 0 && d.Own(VehicleClass.Bikes, Tune.LeanAngle) == 28f && d.Own(VehicleClass.Bikes, Tune.TurnBraking) == 20f && d.Own(VehicleClass.ThreeWheeler, Tune.TipLimit) == 1.4f, "and are clamped");
}

BikeSwingTests.Run((ok, what) => Check(ok, what));
FlightTests.Run((ok, what) => Check(ok, what));
CameraHeldTests.Run((ok, what) => Check(ok, what));
PlanePassTests.Run((ok, what) => Check(ok, what));
DriftTests.Run((ok, what) => Check(ok, what));
HandBackTests.Run((ok, what) => Check(ok, what));
HintTextTests.Run((ok, what) => Check(ok, what));
CraftRuleTests.Run((ok, what) => Check(ok, what), System.IO.Path.Combine(AppContext.BaseDirectory, "flight-crafts.json"));

Console.WriteLine($"{checks - failures}/{checks} checks passed");
return failures == 0 ? 0 : 1;
