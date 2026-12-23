using System;
using System.Linq;

namespace VehicleHandling
{
    /// <summary>Called from Program.cs: FlightTests.Run(check). Print() writes the tables of the flight model.</summary>
    internal static class FlightTests
    {
        private static readonly Func<float, float> No = _ => 0, Full = _ => 1;
        private static Action<bool, string> _check;
        private static bool _print;
        private static void In(string what, float x, float lo, float hi) { if (_print) Console.WriteLine($"{(x >= lo && x <= hi ? "  " : "! ")}{what}: {x:0.##}  [{lo:0.##}..{hi:0.##}]"); _check(x >= lo && x <= hi, $"{what}: {x} not in {lo}..{hi}"); }
        private static FlightSim New(FlightFeel feel = FlightFeel.Middle, float top = 50, float down = 50, float lift = 20, float rs = 1) => new FlightSim { Feel = feel, Top = top, GearDownTop = down, Lift = lift, TurnSetting = rs };

        public static void Print() { _print = true; Run((ok, s) => { }); }

        public static void Run(Action<bool, string> check)
        {
            _check = check;
            foreach (var (n, top, down, lift, rs) in new[] { ("YellowPlane", 50f, 50f, 20f, 1f), ("LargePlane", 40, 40, 20, 1), ("FighterPlane down", 50, 50, 35, 2), ("FighterPlane up", 70, 50, 35, 2), ("FighterJet up", 100, 50, 20, 1) })
            {
                FlightSim S(float nose, float gas, float v0) => New(FlightFeel.Middle, top, down, lift, rs).Start(v0, nose).Run(60, FlightSim.View(_ => nose, No, _ => gas));
                In(n + " level, full", S(0, 1, top).End.Speed / top, .99f, 1.01f);
                In(n + " 20 up, full, share", S(-20, 1, top).End.Speed / top, .60f, .70f);
                In(n + " 20 down, full, share", S(20, 1, top).End.Speed / top, 1.2f, 1.3f);
                In(n + " level, released, share", S(0, 0, top).End.Speed / top, .70f, .80f);
                var o = New(FlightFeel.Middle, top, down, lift, rs).Start(top).Run(60, FlightSim.Own(No, Full, Full)); In(n + " climb key held 60 s: stall", o.End.Stall, 0, .1f);
                o = New(FlightFeel.Middle, top, down, lift, rs).Start(top).Run(20, FlightSim.Own(No, No, No)); In(n + " released, hands off 20 s: height", o.End.Y - 500, -5, 5);
                o = New(FlightFeel.Middle, top, down, lift, rs).Start(top).Run(6, FlightSim.Own(t => t < 3 ? 1 : 0, No, Full)); In(n + " full turn, deg/s", (o.At(3).Yaw - o.At(2).Yaw + 720) % 360, top > 60 ? 15 : 34, 46);
                In(n + " bank in it", -o.At(3).Bank, 30, 56); In(n + " bank 2 s after", Math.Abs(o.At(5).Bank), 0, 5);
                In(n + " more turned after release", CameraHeading.Wrap(o.End.Yaw - o.At(3).Yaw), 0, 12); In(n + " height lost in the turn", -o.Rows.Min(r => r.Y) + 500, -1, 3);
            }
            foreach (var feel in new[] { FlightFeel.Light, FlightFeel.Heavy })
            {
                In(feel + " 20 up", New(feel).Start(50, -20).Run(60, FlightSim.View(_ => -20, No, Full)).End.Speed / 50, .58f, .85f);
                In(feel + " 20 down", New(feel).Start(50, 20).Run(60, FlightSim.View(_ => 20, No, Full)).End.Speed / 50, 1.1f, 1.3f);
            }
            var c = New().Start(50).Run(60, FlightSim.Own(No, Full, Full)); In("climb from 50: after 2 s", c.At(2).Speed, 36, 48); In("after 5 s", c.At(5).Speed, 28, 38); In("in the end", c.End.Speed, 26, 32);
            c = New().Start(50).Run(60, FlightSim.Own(No, _ => -1, Full)); In("dive from 50: after 5 s", c.At(5).Speed, 58, 66); In("in the end", c.End.Speed, 60, 66);
            c = New().Start(20).Run(20, FlightSim.Own(No, No, Full)); In("level, 20 to 45 m/s, s", c.Rows.First(r => r.Speed >= 45).T, 2, 6);
            c = New().Start(25).Run(12, FlightSim.View(No, t => t < 1 ? 0 : 10, Full)); // firmness is checked below by itself
            var y = FlightTuning.Of(FlightFeel.Middle, 10, 50, 50, 20); In("firm at 20/50", Flight.Firm(20, y) / Flight.Firm(50, y), .55f, .7f); In("firm at 35", Flight.Firm(35, y), .98f, 1.02f);

            foreach (var (n, lift, rs) in new[] { ("YellowPlane", 20f, 1f), ("FighterPlane", 35f, 2f) })
            {
                c = New(lift: lift, rs: rs).Start(50).Run(60, FlightSim.Own(No, No, _ => -1)); In(n + " S held, hands off: fastest fall", -c.Rows.Min(r => r.Vy), 0, 12); In("  at the end: sink", -c.End.Vy, 1, 10); In("  speed", c.End.Speed, 14, 30);
                In("  glide, m forward per m down", (c.End.Z - c.At(40).Z) / (c.At(40).Y - c.End.Y), 2, 8);
                c = New(lift: lift, rs: rs).Start(30).Run(40, FlightSim.Own(No, Full, _ => -1)); In(n + " S and climb held 40 s: fastest fall", -c.Rows.Min(r => r.Vy), 0, 12); In("  slowest", c.Rows.Min(r => r.Speed), 8, 30);
                var i = c.Rows.FindIndex(r => r.Stall > .05f); In("  1 s after the stall begins, falling", -c.Rows[i + 60].Vy, -5, 6); In("  and after 2 s", -c.Rows[i + 120].Vy, -5, 10);
                c.Run(6, FlightSim.Own(No, No, Full)); In("  then W, hands off: back above lift, s", c.Rows.First(r => r.T > 40 && r.Speed > 1.15f * Math.Min(lift, 22.5f)).T - 40, 0, 3); In("  sinking 3 s later", -c.At(43).Vy, -2, 2);
            }
            c = New().Start(3).Run(8, FlightSim.Own(No, No, No)); In("rolled off a cliff at 3 m/s: fastest fall", -c.Rows.Min(r => r.Vy), 0, 12);
            c = new FlightSim { Stall = StallKind.Never }.Start(50).Run(40, FlightSim.Own(No, No, _ => -1)); In("stall never, S held: height lost in 40 s", 500 - c.End.Y, -5, 40);
            foreach (var (n, g, m, rs, tl) in new[] { ("guest", true, true, 1f, 3f), ("guest, unmodded host", true, false, 1, 3), ("unmodded host", false, false, 1, 3), ("30 steps/s", false, true, 1, 3) })
            {
                c = new FlightSim { Guest = g, HostMod = m, Dt = n[0] == '3' ? 1 / 30f : 1 / 60f }.Start(50).Run(8, FlightSim.Own(t => t < 3 ? 1 : 0, No, Full));
                In(n + ": turn, deg/s", (c.At(3).Yaw - c.At(2).Yaw + 720) % 360, 34, 46); In("  after release", CameraHeading.Wrap(c.End.Yaw - c.At(3).Yaw), 0, 16); In("  swing back", c.Rows.Where(r => r.T > 3).Max(r => CameraHeading.Wrap(r.Yaw - c.End.Yaw)), 0, 3);
                c = new FlightSim { Guest = g, HostMod = m }.Start(50).Run(40, FlightSim.Own(No, No, Full)); In("  hands off 40 s, height", c.End.Y - 500, -6, 6); In("  roughest vy, last 20 s", c.Rows.Skip(1200).Max(r => Math.Abs(r.Vy)), 0, 2.6f);
            }
            // steering with the view on a modded host
            c = New().Start(50).Run(6, FlightSim.View(_ => 2, t => t < 1 ? 0 : 90, Full)); In("view swung 90: nose within 9 deg after, s", c.Rows.First(r => r.Yaw > 81).T - 1, .6f, 1.6f); In("  most bank", -c.Rows.Min(r => r.Bank), 25, 62); In("  vy at the end", -c.End.Vy, 1, 2.5f);
            // landing help on flat ground
            foreach (var (n, top) in new[] { ("50", 50f), ("jet 100", 100f) })
            {
                c = New(top: top).Start(top, 0, 150); c.Ground = 0; c.Run(40, FlightSim.Own(No, _ => -1, _ => 0)); var hit = c.Rows.First(r => r.Y <= 1); In(n + ": descend held to the ground, sink there", -hit.Vy, 2, 9);
                c = New(top: top).Start(top, 0, 150); c.Ground = 0; c.Run(40, FlightSim.View(_ => 60, No, _ => 1)); hit = c.Rows.First(r => r.Y <= 1); In(n + ": view swung 60 down at 150 m", -hit.Vy, 0, 200);
                c = New(top: top).Start(top, 60, 150); c.Ground = 0; c.Run(40, FlightSim.View(_ => 60, No, _ => 1)); hit = c.Rows.First(r => r.Y <= 1); In(n + ": view held 60 down from 150 m, still a crash", -hit.Vy, 20, 200);
            }
            c = New().Start(50, 0, 60); c.Ground = 0; c.Run(60, FlightSim.Own(No, No, _ => -1)); In("S held from 60 m: touchdown sink", -c.Rows.First(r => r.Y <= .5f).Vy, 1, 9); In("  speed", c.Rows.First(r => r.Y <= .5f).Speed, 14, 28);
            Level(); Sea(); Stand(); Helicopter(); Camera(); Gear();
        }

        /// <summary>Letting go of the keys: the plane stays where the climb or descent ended. Limits in metres; an earlier version came back 1.6 to 3.2 m.</summary>
        private static void Level()
        {
            float Back(System.Collections.Generic.IEnumerable<FlightSim.Row> rows, int way) { float top = -1e9f, back = 0; foreach (var r in rows) { top = Math.Max(top, way * r.Y); back = Math.Max(back, top - way * r.Y); } return back; }
            foreach (var droop in new[] { 0f, 20.8f, 40f })
            {
                // the first moment in the air measured in the game: 21 m/s, nose 9.4 up, climbing 4.9
                var s = new FlightSim { Droop = droop, Ground = -.3f }.Start(20.97f, -9.38f, .22f); s.V = new System.Numerics.Vector3(0, 4.92f, 20.4f); s.F.Start(20.97f, 0, 4.92f, 20.4f, -9.38f, 0, 50, true);
                s.Run(40, FlightSim.Own(No, No, Full)); In($"take-off, pilot's pull {droop}: comes down", Back(s.Rows, 1), 0, .6f); In("  height in the end", s.End.Y, 5, 12); In("  climbs on in the last 20 s", Math.Abs(s.End.Y - s.At(20).Y), 0, .3f);
                foreach (var v in new[] { 30f, 50f })
                    foreach (var way in new[] { 1, -1 })
                    {
                        s = new FlightSim { Droop = droop }.Start(v).Run(20, FlightSim.Own(No, t => t < 2 ? way : 0, Full));
                        In($"  {(way > 0 ? "climb" : "descend")} let go at {v}: comes back", Back(s.Rows.Where(r => r.T > 2.4f), way), 0, .7f);
                    }
                s = new FlightSim { Droop = droop, Ground = 0 }.Start(45, 0, 9); var p = FlightSim.Own(No, No, Full); s.Run(3, p); int n = s.Rows.Count;
                for (int i = 0; i < 12; i++) { s.Ground = 4.5f; s.Run(.5f, p); s.Ground = 0; s.Run(1, p); }
                In("  twelve roofs: comes down", Back(s.Rows.Skip(n), 1), 0, .5f); In("  height after them", s.End.Y, 7, 12);
            }
        }

        /// <summary>Over deep water. Before the fix the mod saw the sea bed only. In the game the sea is 16 to 26 m deep.</summary>
        private static void Sea()
        {
            const float None = float.MaxValue; const bool Floats = true, Wet = true;
            float Warn(float ground, float water, bool floats, bool wet, float speed) => Bottom.StallWarning(Bottom.Land(ground, water, floats, wet), wet, speed, 20);
            foreach (var bed in new[] { 16.5f, 26.5f, 150f, None })
            {
                In($"sea bed {bed:0} m down: warning afloat at rest", Warn(bed, None, Floats, Wet, 0), 0, 0); In("  taking off, still wet", Warn(bed, None, Floats, Wet, 19), 0, 0);
                In("  just out of the water", Warn(bed, .5f, Floats, !Wet, 21), 0, 0); In("  touching down at 18 m/s", Warn(bed, 2, Floats, !Wet, 18), 0, 0);
                In("  sunk, a plane that can't float", Warn(bed, None, !Floats, Wet, 5), 0, 0);
            }
            In("stall 90 m above the sea: warning", Warn(110, 90, Floats, !Wet, 18), 1, 1); In("  at 6 m", Warn(26, 6, Floats, !Wet, 18), 1, 1); In("  fast there", Warn(110, 90, Floats, !Wet, 30), 0, 0);
            In("  3 m above it, a plane that can't float", Warn(20, 3, !Floats, !Wet, 18), 1, 1);
            In("beach: the ground is nearer", Bottom.Land(2, 4, Floats, !Wet), 2, 2); In("shallow water", Bottom.Land(4, 2, Floats, !Wet), 2, 2); In("bridge between plane and water", Bottom.Land(6, 14, Floats, !Wet), 6, 6);
            In("steep shore under water: flat", Bottom.Flat(false, 9, 3, Floats, !Wet) ? 1 : 0, 1, 1); In("steep shore above water: not flat", Bottom.Flat(false, 3, 9, Floats, !Wet) ? 1 : 0, 0, 0); In("steep bed, no floats: not flat", Bottom.Flat(false, 9, 3, !Floats, !Wet) ? 1 : 0, 0, 0);
            // over land nothing changes, for any plane: height, flatness and warning as before
            int other = 0;
            foreach (var h in new[] { 0f, 1.5f, 4.99f, 5, 5.01f, 30, 149, None }) foreach (var v in new[] { -5f, 0, 17.9f, 18, 22, 25.9f, 26, 26.1f, 50 }) foreach (var lift in new[] { 20f, 22.5f }) foreach (var f in new[] { true, false }) foreach (var flat in new[] { true, false })
            {
                float a = 1.3f * lift, b = .9f * lift, was = h < 5 ? 0 : Math.Max(0, Math.Min(1, (v - a) / (b - a)));
                if (Bottom.Land(h, None, f, false) != h || Bottom.Flat(flat, h, None, f, false) != flat || Math.Abs(Bottom.StallWarning(h, false, v, lift) - was) > 1e-5f) other++;
            }
            In("over land: answers that differ from before", other, 0, 0);

            // landing help over the sea as over land: the descend key held from 60 m down to the water
            float Down(float bed, float gas, bool host, bool guest) { var s = new FlightSim { Droop = 20.8f, Ground = -bed, Water = 0, HostMod = host, Guest = guest }.Start(45, 0, 60); var p = FlightSim.Own(No, _ => -1, _ => gas); return -s.Run(12, p).Rows.First(r => r.Y <= 0).Vy; }
            foreach (var bed in new[] { 0f, 16.5f, 26.5f }) foreach (var gas in new[] { 0f, 1f }) In($"sea bed {bed:0} m down, descend key, throttle {gas}: touches the water sinking", Down(bed, gas, true, false), 3, 9);
            In("  a guest with the mod on a host with it", Down(26.5f, 0, true, true), 3, 10); In("  a guest on a host without it", Down(26.5f, 0, false, true), 0, 10);

            // a fast touch and go: 1.5 s on the water at 32 m/s with W held, then off. It must not come back to the height it had on the water
            var steer = new PlaneSteer(); float x = 0, y = 0;
            for (int i = 0; i < 67; i++) steer.Step(new PlaneView { Speed = 32, Y = 0, Vy = .01f, LiftSpeed = 20, TurnSetting = 1, Height = 26, LandHeight = 0, InWater = true }, 0, 0, 1, 100, true, 1 / 45f);
            var go = new FlightSim { Droop = 20.8f, Ground = -26, Water = 0 }.Start(32, -5, .3f); go.F.Start(32, go.V.X, go.V.Y, go.V.Z, -5, 0, 50, true);
            go.Run(20, (float t, PlaneView v, float dt, out float th, out float p, out float w) => { th = 1; steer.Step(v, 0, 0, 1, 100, true, dt); p = x = steer.OutPitch; w = y = steer.OutYaw; });
            float top = -1e9f, back = 0; foreach (var r in go.Rows) { top = Math.Max(top, r.Y); back = Math.Max(back, top - r.Y); }
            In("touch and go on water: comes down again", back, 0, .7f); In("  height in the end", go.End.Y, 3, 15);
        }

        /// <summary>A plane on something no look at the ground finds, engine idling for 2 s, then full throttle. A step of physics on it: what pushes down is stopped and rubs, and rolling costs some speed.</summary>
        private static void Stand()
        {
            const float Dt = 1 / 50f, G = 19.62f, Lift = 20;
            (float Moved, float Speed) Go(bool fix, float rub, float loss)
            {
                var t = FlightTuning.Of(FlightFeel.Middle, 10, 50, 50, Lift); var f = new Flight(); var rest = new Resting(); float speed = 0, x = 0, vx = 0, vy = 0, off = 0; bool flying = false;
                for (int i = 0; i < 500; i++)
                {
                    float gas = i < 100 ? 0 : 1, before = speed; off += Dt;
                    if (fix) { rest.Step(flying, (float)Math.Sqrt(vx * vx + vy * vy), (float)Math.Sqrt(f.Vx * f.Vx + f.Vy * f.Vy + f.Vz * f.Vz), vy, speed, Lift, Dt); if (rest.On) flying = false; }
                    bool still = vx * vx + vy * vy < .5f, own = flying || !(speed < Lift && (off < .5f || rest.On));
                    if (own && !flying) { f.Start(speed, 0, vy, vx, 0, 0, 50, false); flying = true; }
                    if (!own) speed += gas * 10 * Dt;
                    float wx = speed, wy = vy;
                    if (still) speed += (0 - speed) * 10 * Dt;      // the game's own brake
                    if (own) { f.Speed = Math.Max(0, speed); f.Step(t, gas, 0, 0, Dt); speed = f.Speed; wx = f.Vz; wy = f.Vy + G * Dt; }
                    else if (rest.On) speed = Resting.Speed(speed, before, gas, 10, 50, Dt);
                    if (own && speed >= Lift) return (x, speed);      // it flies
                    wy -= G * Dt; vx = Math.Max(0, wx - loss - rub * Math.Max(0, -wy)); vy = Math.Max(0, wy); x += vx * Dt;
                }
                return (x, speed);
            }
            foreach (var rub in new[] { .2f, .6f, 1f }) foreach (var loss in new[] { 0, .5f, 1f })
                In($"standing unseen, rub {rub:0.0}, loss {loss:0.0}: gets to lift speed", Go(true, rub, loss).Speed, 20, 51);
            In("  before the fix: metres in 8 s", Go(false, .6f, .5f).Moved, 0, .5f); In("  before the fix: speed", Go(false, .6f, .5f).Speed, 0, 2);
            var r = new Resting(); void Steps(bool flying, float moves, float asked, float vy, float speed) { for (int i = 0; i < 50; i++) r.Step(flying, moves, asked, vy, speed, Lift, Dt); }
            Steps(true, 7, 7, -7, 0); In("a stalled plane in the air doesn't rest", r.On ? 1 : 0, 0, 0); Steps(true, .3f, .4f, 0, 0); In("  nor at the top of a climb", r.On ? 1 : 0, 0, 0);
            Steps(true, 0, 7, 0, 0); In("  one that is held does", r.On ? 1 : 0, 1, 1); Steps(false, 5, 5, 0, 5); In("  and while it rolls", r.On ? 1 : 0, 1, 1); r.Step(false, 5, 5, -4, 5, Lift, Dt); In("  until it falls", r.On ? 1 : 0, 0, 0);
            In("standing, nothing seen below: no warning", Bottom.StallWarning(float.MaxValue, false, 0, Lift, 0), 0, 0); In("  sinking in a stall: warning", Bottom.StallWarning(90, false, 15, Lift, 14), 1, 1);
        }

        private static void Gear()
        {
            var s = New(top: 100).Start(100); s.Run(1, FlightSim.Own(No, No, Full)); s.Top = 50; s.Run(10, FlightSim.Own(No, No, Full));
            In("jet, gear down at 100: hardest slowing, m/s2", Enumerable.Range(60, 540).Max(i => s.Rows[i].Speed - s.Rows[i + 60 > s.Rows.Count - 1 ? s.Rows.Count - 1 : i + 60].Speed), 8, 25); In("  in the end", s.End.Speed, 49, 53);
        }

        private static void Helicopter()
        {
            foreach (var (n, freq, v) in new[] { ("Helicopter hovering", 5f, 0f), ("RescueHelicopter at 25", 3f, 25f) })
            {
                var steer = new HelicopterSteer(); var s = new FlightSim(); float cur = 0, y = 0, at2 = 0, top = 0, r1 = 0; const float dt = 1 / 60f;
                for (int i = 0; i < 480; i++)
                {
                    float t = i * dt; steer.Step(y, v, true, t < 2 ? 1 : 0, 0, 100, 1, freq, dt);
                    cur += CameraHeading.Wrap(steer.OutYaw - cur) * dt; s.Turn(FlightSim.Euler(0, cur, 0), freq, 1); FlightSim.Angles(s.Q, out _, out y, out _);
                    if (i == 60) r1 = y; if (i == 119) { at2 = y; In(n + ": turn, deg/s", y - r1, 48, 60); In("  side push", steer.OutSide, v > 5 ? .5f : 0, v > 5 ? .7f : .01f); }
                    if (i > 119) top = Math.Max(top, CameraHeading.Wrap(y - at2));
                }
                In("  more after release", CameraHeading.Wrap(y - at2), 0, 15); In("  swing back", top - CameraHeading.Wrap(y - at2), 0, 3);
            }
        }

        private static void Camera()
        {
            float dt = 1 / 60f;
            foreach (bool plane in new[] { true, false })
            {
                string n = plane ? "camera, plane" : "camera, helicopter"; var c = new AircraftCamera(); float yaw = 77, pitch = 20, craft = 350;
                void F(int frames, float lookX = 0, float lookY = 0, float turn = 0, float climb = 0, float speed = 40, float h = 200, bool side = false, float lag = .2f)
                { for (int i = 0; i < frames; i++) { craft = HeadingHold.Positive(craft + turn * dt); c.Step(ref yaw, ref pitch, craft, climb, speed, h, climb, plane, lookX != 0 || lookY != 0, side, lag, dt); yaw = HeadingHold.Positive(yaw + lookX * dt); pitch += lookY * dt; } }
                float rest = plane ? 10 : 15;
                F(1); In(n + ": starts behind", Math.Abs(CameraHeading.Wrap(yaw - craft)), 0, .01f); In("  tilt", pitch, rest, rest);
                F(120, turn: 40); In("  trails a 40 deg/s turn by", CameraHeading.Wrap(craft - yaw), 6, 10); F(60);
                F(60, lookX: 90); In("  looked 90 right", CameraHeading.Wrap(yaw - craft), 88, 92); F(100, turn: 30); In("  kept while turning, 1.7 s", CameraHeading.Wrap(yaw - craft), 80, 92);
                F(180); In("  back behind, 3 s later", Math.Abs(CameraHeading.Wrap(yaw - craft)), 0, 1);
                F(30, lookY: 60); In("  looked 30 down", pitch, rest + 28, rest + 31); F(300, h: 10, climb: -1, speed: plane ? 40 : 3); In("  low and slow: tilt stays", pitch, rest + 28, rest + 31);
                F(300, climb: 3); In("  climbing away: rest" , pitch, rest - 2, rest + .5f);
                F(60, lookX: 90, speed: 0); F(600, speed: 0); In("  still: look after 10 s", CameraHeading.Wrap(yaw - craft), plane ? -1 : 88, plane ? 1 : 92);
                F(30, lookX: 5, side: true); F(1); In("  side view leaves no offset", Math.Abs(CameraHeading.Wrap(yaw - craft)), 0, plane ? 1 : 93);
                F(120, lookY: -200); In("  looking up stops at -85", pitch, -89, -84); F(1, lookY: 200); F(1); In("  and turns round at once", pitch, -85, -80);
                c.Reset(); craft = 10; F(1); In("  after a teleport: behind", Math.Abs(CameraHeading.Wrap(yaw - craft)), 0, .01f); F(1, lag: 0, turn: 60); In("  lag 0: stiff", Math.Abs(CameraHeading.Wrap(yaw - craft)), 0, .1f);
            }
            var a = new AircraftCamera(); float ya = 0, pa = 20; for (int i = 0; i < 180; i++) a.Step(ref ya, ref pa, 0, 25, 30, 8, 12, true, false, false, .2f, dt); In("camera: climbing away low", pa, 3, 3);
        }
    }
}
