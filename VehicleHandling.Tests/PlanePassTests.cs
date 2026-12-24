using System;
using System.Collections.Generic;
using System.Numerics;
using Game = V101.Game;
using Input = V101.Input;

namespace VehicleHandling
{
    /// <summary>The golden flight test: 1.0.1's flight (V101, frozen) and PlanePass fly the same pilot through the same world, and must agree bit for bit
    /// after every step.</summary>
    internal static class PlanePassTests
    {
        private const float G = 19.62f, NoLift = 1e6f;

        private sealed class Craft
        {
            public string Name = "YellowPlane"; public float Lift = 20f, Top = 50f, GearDownTop = 50f, Turn = 1f; public bool Floats;
        }
        private struct Settings { public float Dt; public int Feel; public bool Stall, Help; public override string ToString() => $"dt {Dt:0.####} feel {(FlightFeel)Feel} stall {(Stall ? "gentle" : "never")} help {(Help ? "on" : "off")}"; }

        /// <summary>What the game read in a step, and what was asked of the body.</summary>
        private struct Read { public float Lift, Top, Acceleration, Turn, Nose; }

        /// <summary>One plane in its world. The old and the new flight each have their own.</summary>
        private sealed class World
        {
            public readonly Game M = new Game();
            public readonly FlightSim Body = new FlightSim();
            public Read Read;
            public bool WasDown;
        }

        /// <summary>What the script does to both worlds.</summary>
        private sealed class Script
        {
            public float Throttle, Pitch, Yaw;
            public bool Pinned, NoGround, Water, HardTouchdown, Done;
            public float PinX, PinY, PinZ;
            public float? SpeedAdd, SpeedSet, Jump, Height, Top;
        }

        private delegate void Pilot(int step, float t, World old, Script s);

        /// <summary>Which parts of the flight step the cases walked through, so an equal result can't come from never getting there.</summary>
        private sealed class Seen
        {
            public int Ground, Bump, Rest, Fly, TakeOffs, Water, Moved, RestingOn, NegativeStart, Touchdowns, NoseForced;
            public FlightMode Last;
        }

        private static float Unity(float a) => a < 0f ? a + 360f : a;

        private static void Around(World w, Script s, Craft craft, float dt)
        {
            var m = w.M;
            m.InWater = s.Water && !s.Pinned && m.Y <= 0.2f;
            m.OnGround = !s.Water && !s.Pinned && !s.NoGround && m.Y <= 0.3f;
            float ground = s.Water ? float.MaxValue : m.OnGround ? 0f : Math.Max(0f, m.Y);
            float water = craft.Floats && s.Water && !m.InWater ? m.Y : float.MaxValue;
            m.RayHeight = ground;
            m.RayLandHeight = V101.Bottom.Land(ground, water, craft.Floats, m.InWater);
            m.RayLandFlat = V101.Bottom.Flat(!s.Water, ground, water, craft.Floats, m.InWater);
            FlightSim.Angles(w.Body.Q, out var p, out var y, out _);
            m.EulerX = Unity(p); m.EulerY = Unity(y);
            m.Torqued = false;
            w.Body.Dt = dt;
        }

        private static float MoveTowards(float a, float b, float d) => Math.Abs(b - a) <= d ? b : a + Math.Sign(b - a) * d;
        private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Max(0f, Math.Min(1f, t));

        /// <summary>The game's SimulateVehicleInput (the decompiled PlayerPlaneMovement), with the values it has at this moment.</summary>
        private static void Simulate(World w, Input input, float dt)
        {
            var m = w.M;
            w.Read = new Read { Lift = m.Lift, Top = m.Top, Acceleration = m.Acceleration, Turn = m.Turn, Nose = input.xRotationAngle };
            bool flag = m.OnGround;
            float num = input.acceleration;
            if (Math.Abs(input.acceleration) < 1e-6f && Math.Abs(m.Speed) > 1e-6f) num = (0f - Math.Sign(m.Speed)) * 0.2f;
            bool flag2 = m.InWater;
            if (m.Speed < m.Reverse) m.Speed = MoveTowards(m.Speed, m.Reverse, dt * 10f);
            else if (m.Speed > m.Top) m.Speed = MoveTowards(m.Speed, m.Top, dt * 10f);
            else m.Speed += num * m.Acceleration * dt;
            bool flag3 = m.Speed >= m.Lift;
            float num2 = 0f, num3 = 0f;
            if (!flag && !flag2) num2 = 0f - CameraHeading.Wrap(input.yRotationAngle - m.EulerY);
            if (!flag | flag3)
            {
                num3 = input.xRotationAngle;
                if (flag2 && num3 >= 0f && num3 <= 90f) num3 = 0f;
            }
            if ((!flag || m.Speed > 0.5f || w.Body.W.LengthSquared() > 0.1f) && m.Turn != 0f)
            {
                m.Torqued = true; m.TorquePitch = num3; m.TorqueYaw = input.yRotationAngle; m.TorqueBank = num2; m.TorqueFrequency = m.Turn * 2f;
            }
            var velocity = Vector3.Transform(Vector3.UnitZ, w.Body.Q) * m.Speed;
            if (flag3) velocity.Y += Math.Max(0f, Math.Min(1f, m.Speed)) * 2f;       // liftForce
            else velocity.Y = m.Vy;
            if (!flag && m.Vx * m.Vx + m.Vy * m.Vy + m.Vz * m.Vz < 0.5f) m.Speed = Lerp(m.Speed, 0f, dt * 10f);
            m.Vx = velocity.X; m.Vy = velocity.Y; m.Vz = velocity.Z;
        }

        /// <summary>The physics step.</summary>
        private static void Physics(World w, Script s, float dt)
        {
            var m = w.M;
            m.Vy -= G * dt;
            m.X += m.Vx * dt; m.Y += m.Vy * dt; m.Z += m.Vz * dt;
            if (m.Torqued) w.Body.Turn(FlightSim.Euler(m.TorquePitch, m.TorqueYaw, m.TorqueBank), m.TorqueFrequency, 2f);
            else w.Body.Turn(w.Body.Q, 0f, 0f);
            if (s.Pinned) { m.X = s.PinX; m.Y = s.PinY; m.Z = s.PinZ; m.Vx = m.Vy = m.Vz = 0f; return; }
            bool down = m.Y <= 0f;
            if (down)
            {
                if (s.HardTouchdown && !w.WasDown && m.Vy < -1f) { m.Vx *= 0.7f; m.Vy *= 0.7f; m.Vz *= 0.7f; }
                m.Y = 0f; if (m.Vy < 0f) m.Vy = 0f;
            }
            w.WasDown = down;
        }

        /// <summary>The toolkit's order around the game's step: the decision (with the speed put right first), the ground rules, the switch-off, the
        /// game's code, the values put back, our flight.</summary>
        private sealed class NewSide
        {
            public readonly PlanePass P = new PlanePass();
            private readonly V101.Ground _ground = new V101.Ground();
            private float _decided = -10f;
            public bool Moved;
            public float SpeedRead;       // after Rested
            private FlightTuning _tuning;

            public PlaneSet Step(World w, Craft craft, Settings set, Input input, float time)
            {
                var m = w.M; float dt = set.Dt;
                bool followed = time - _decided < 1.5f * dt;
                _decided = time;
                P.Mode = FlightMode.None;
                float speed = m.Speed, rested = P.Rested(speed, followed, dt);
                if (rested != speed) m.Speed = speed = rested;
                SpeedRead = speed;
                if (!followed) P.Stop();
                Moved = P.Arrive(time, m.X, m.Y, m.Z, speed, dt);
                if (Moved) _ground.Forget();
                _ground.Look(time, m.RayHeight, m.RayLandHeight, m.RayLandFlat);
                float acceleration = m.Acceleration, top = m.Top, lift = m.Lift, turn = m.Turn;
                _tuning = FlightTuning.Of((FlightFeel)set.Feel, acceleration, top, craft.GearDownTop, lift, 100f, set.Stall ? StallKind.Gentle : StallKind.Never, set.Help);
                P.Choose(new PlaneNow
                {
                    Dt = dt, Speed = speed, Acceleration = acceleration, Top = top, Vx = m.Vx, Vy = m.Vy, Vz = m.Vz,
                    Pitch = CameraHeading.Wrap(m.EulerX), Yaw = m.EulerY, Height = _ground.Height, OnGround = m.OnGround, InWater = m.InWater, Tuning = _tuning,
                });
                if (P.Mode == FlightMode.Fly) m.Speed = P.Flight.Speed;

                float throttle = Math.Max(-1f, Math.Min(1f, input.acceleration));
                float asked = input.xRotationAngle;
                if (P.Mode == FlightMode.Ground && input.acceleration > 0f && m.Speed >= _tuning.LiftSpeed)
                    input.xRotationAngle = Math.Min(CameraHeading.Wrap(input.xRotationAngle), -FlightTuning.TakeOffNose);
                if (P.Mode == FlightMode.Ground) m.Lift = throttle > 0f ? _tuning.LiftSpeed : NoLift;
                else if (P.Mode == FlightMode.Rest) P.AtRest(throttle);
                float reverse = m.Reverse;
                if (P.Mode == FlightMode.Fly) { m.Acceleration = 0f; m.Turn = 0f; m.Lift = -NoLift; m.Top = NoLift; m.Reverse = -NoLift; }

                Simulate(w, input, dt);
                m.Lift = lift; m.Top = top; m.Acceleration = acceleration; m.Turn = turn; m.Reverse = reverse;

                PlaneSet result = default;
                if (P.Mode == FlightMode.Fly)
                {
                    result = P.Fly(_tuning, turn, throttle, CameraHeading.Wrap(asked), input.yRotationAngle, _ground.LandHeight, _ground.LandFlat,
                        m.Speed, CameraHeading.Wrap(m.EulerX), m.EulerY, -G, 0f, 0f, 0f, dt);
                    m.Speed = result.Speed;
                    m.Torqued = true; m.TorquePitch = result.Pitch; m.TorqueYaw = result.Yaw; m.TorqueBank = result.Bank; m.TorqueFrequency = result.Quick * 2f;
                    m.Vx = result.Vx; m.Vy = result.Vy; m.Vz = result.Vz;
                }
                return result;
            }
        }

        private static string Differs(string name, float was, float now) =>
            BitConverter.SingleToInt32Bits(was) == BitConverter.SingleToInt32Bits(now) ? null : $"{name}: 1.0.1 {was:R}, now {now:R}";

        private static World Make(Craft craft, float x, float y, float speed, float pitch)
        {
            var w = new World();
            var m = w.M;
            m.Speed = speed; m.Lift = craft.Lift; m.Top = craft.Top; m.Reverse = -20f; m.Acceleration = 10f; m.Turn = craft.Turn;
            m.X = x; m.Y = y;
            w.Body.Q = FlightSim.Euler(pitch, 0f, 0f);
            var v = Vector3.Transform(Vector3.UnitZ, w.Body.Q) * speed;
            m.Vx = v.X; m.Vy = v.Y; m.Vz = v.Z;
            w.WasDown = y <= 0f;
            return w;
        }

        /// <summary>Flies one case. Null when the two agree in every step, else the first difference.</summary>
        private static string Run(Craft craft, Settings set, float seconds, float y, float speed, Pilot pilot, Seen seen)
        {
            var old = Make(craft, 0f, y, speed, 0f); var now = Make(craft, 0f, y, speed, 0f);
            var was = new V101.Pass101 { Feel = (V101.FlightFeel)set.Feel, Stall = set.Stall ? V101.StallKind.Gentle : V101.StallKind.Never, LandingHelp = set.Help, FixedDeltaTime = set.Dt };
            was.Craft.GearDownTop = craft.GearDownTop;
            var side = new NewSide();
            var s = new Script();
            bool restBefore = false;
            int steps = (int)(seconds / set.Dt + .5f);
            for (int i = 0; i < steps && !s.Done; i++)
            {
                float time = 1f + i * set.Dt;
                s.SpeedAdd = s.SpeedSet = s.Jump = s.Height = s.Top = null;
                pilot(i, i * set.Dt, old, s);
                foreach (var w in new[] { old, now })
                {
                    if (s.SpeedAdd is float add) w.M.Speed += add;
                    if (s.SpeedSet is float to) w.M.Speed = to;
                    if (s.Jump is float jump) w.M.X += jump;
                    if (s.Height is float h) w.M.Y = h;
                    if (s.Top is float top) w.M.Top = top;
                    Around(w, s, craft, set.Dt);
                }
                var input = new Input { acceleration = s.Throttle, xRotationAngle = s.Pitch, yRotationAngle = s.Yaw };

                // 1.0.1: Prepare, game, After, values put back
                var m = old.M; var oldInput = input; float speedIn = m.Speed;
                was.Time = time;
                was.Before(m, ref oldInput, out var call);
                Simulate(old, oldInput, set.Dt);
                was.After(m, call);
                was.GiveBack(m, call);

                var n = now.M;
                bool follows = restBefore;
                var result = side.Step(now, craft, set, input, time);
                restBefore = side.P.Mode == FlightMode.Rest;

                string d = null;
                // after a step at rest the speed is put right at the start of the next one
                if (follows) d = Differs("speed after a step at rest", speedIn, side.SpeedRead);
                d ??= Differs("lift speed read", old.Read.Lift, now.Read.Lift)
                    ?? Differs("top speed read", old.Read.Top, now.Read.Top)
                    ?? Differs("acceleration read", old.Read.Acceleration, now.Read.Acceleration)
                    ?? Differs("turn read", old.Read.Turn, now.Read.Turn)
                    ?? Differs("nose angle read", old.Read.Nose, now.Read.Nose)
                    ?? (restBefore || call.Rest ? null : Differs("currentSpeed", m.Speed, n.Speed))
                    ?? Differs("velocity x", m.Vx, n.Vx) ?? Differs("velocity y", m.Vy, n.Vy) ?? Differs("velocity z", m.Vz, n.Vz)
                    ?? (m.Torqued != n.Torqued ? $"torque: 1.0.1 {m.Torqued}, now {n.Torqued}" : null)
                    ?? (!m.Torqued ? null : Differs("nose", m.TorquePitch, n.TorquePitch) ?? Differs("yaw", m.TorqueYaw, n.TorqueYaw)
                        ?? Differs("bank", m.TorqueBank, n.TorqueBank) ?? Differs("quickness", m.TorqueFrequency, n.TorqueFrequency))
                    ?? (call.Rest != restBefore ? $"rest: 1.0.1 {call.Rest}, now {restBefore}" : null)
                    ?? (call.Fly != (side.P.Mode == FlightMode.Fly) ? $"flying: 1.0.1 {call.Fly}, now {side.P.Mode}" : null);
                if (d != null) return $"step {i} (t {i * set.Dt:0.###} s, {side.P.Mode}): {d}";

                if (seen != null)
                {
                    var mode = side.P.Mode;
                    if (mode == FlightMode.Ground) { seen.Ground++; if (n.InWater) seen.Water++; if (seen.Last == FlightMode.Fly) seen.Touchdowns++; if (old.Read.Nose != input.xRotationAngle) seen.NoseForced++; }
                    else if (mode == FlightMode.Bump) seen.Bump++;
                    else if (mode == FlightMode.Rest) seen.Rest++;
                    else if (mode == FlightMode.Fly) { seen.Fly++; if (seen.Last != FlightMode.Fly) { seen.TakeOffs++; if (speedIn < 0f) seen.NegativeStart++; } }
                    if (side.Moved) seen.Moved++;
                    if (side.P.Resting.On) seen.RestingOn++;
                    seen.Last = mode;
                }

                Physics(old, s, set.Dt); Physics(now, s, set.Dt);
                var bad = Differs("position x", old.M.X, now.M.X) ?? Differs("position y", old.M.Y, now.M.Y) ?? Differs("position z", old.M.Z, now.M.Z);
                if (bad != null) return $"step {i}: {bad}";
            }
            return null;
        }

        private static IEnumerable<Settings> All()
        {
            foreach (var dt in new[] { 1f / 60f, 0.02f })
                for (int feel = 0; feel < 3; feel++)
                    foreach (var stall in new[] { true, false })
                        foreach (var help in new[] { true, false })
                            yield return new Settings { Dt = dt, Feel = feel, Stall = stall, Help = help };
        }

        // ---- the cases

        /// <summary>A flight in parts; each ends after its time or when its condition holds.</summary>
        private static Pilot Parts(params (float Most, Func<World, bool> Until, Action<Script> Keys)[] parts)
        {
            int at = 0; float since = 0;
            return (i, t, old, s) =>
            {
                if (i == 0) { at = 0; since = 0; }
                while (at < parts.Length && (t - since >= parts[at].Most || i > 0 && parts[at].Until != null && t - since > 0.1f && parts[at].Until(old))) { at++; since = t; }
                if (at >= parts.Length) { s.Done = true; return; }
                parts[at].Keys(s);
            };
        }

        private static (float, Func<World, bool>, Action<Script>) Keys(float seconds, float throttle, float pitch, float yaw = 0f) =>
            (seconds, null, s => { s.Throttle = throttle; s.Pitch = pitch; s.Yaw = yaw; });
        private static (float, Func<World, bool>, Action<Script>) Until(Func<World, bool> until, float most, float throttle, float pitch, float yaw = 0f) =>
            (most, until, s => { s.Throttle = throttle; s.Pitch = pitch; s.Yaw = yaw; });

        private static Pilot WholeFlight() => Parts(
            Keys(6, 1, 0), Keys(5, 1, -20), Keys(3, 1, 0), Keys(3, 1, 20), Keys(5, 1, 0, 90), Keys(4, 0, 0, 90), Keys(6, -1, -30, 90), Keys(5, -1, 0, 90),
            Keys(3, 1, -10, 90), Until(w => w.M.OnGround || w.M.InWater, 90, 0, 8, 90), Until(w => w.M.Speed < 1f, 30, -1, 0, 90),
            Keys(8, 1, 0, 90), Keys(4, 1, -15, 90));

        private static Pilot Bumps()
        {
            var p = Parts(Keys(30, 0.05f, 0));
            return (i, t, old, s) =>
            {
                p(i, t, old, s);
                if (i == 0) s.SpeedSet = 10f;
                bool In(float from, float time) => t >= from && t < from + time;
                s.NoGround = In(0.5f, 0.1f) || In(1.5f, 0.3f) || In(3f, 0.6f) || In(8f, 0.1f) || In(14f, 0.3f) || In(20f, 0.6f);
                if (t >= 6f && !s.NoGround && old.M.OnGround && (In(7.9f, 0.1f) || In(13.9f, 0.1f) || In(19.9f, 0.1f))) s.SpeedSet = 30f;
                if (t >= 5f && t < 6f) s.SpeedSet = 10f;
                s.Throttle = t < 5f ? 0.3f : 0f;
            };
        }

        private static Pilot Hard()
        {
            var p = Parts(Keys(2, 1, 0), Until(w => w.M.OnGround, 60, 1, 25), Keys(2, 0, 0), Keys(6, 1, 0), Keys(3, 1, -15), Until(w => w.M.OnGround, 60, 0, 15), Keys(3, -1, 0));
            return (i, t, old, s) => { s.HardTouchdown = true; p(i, t, old, s); };
        }

        private static Pilot Held()
        {
            int phase = 0; float since = 0;
            return (i, t, old, s) =>
            {
                if (i == 0) { phase = 0; since = 0; }
                void Next() { phase++; since = t; }
                void Pin() { s.Pinned = true; s.PinX = old.M.X; s.PinY = 1f; s.PinZ = old.M.Z; s.Height = 1f; }
                s.Yaw = 0; s.Pitch = 0;
                switch (phase)
                {
                    case 0: s.Throttle = 1; if (t - since >= 2) { Pin(); Next(); } break;
                    case 1: s.Throttle = 0; if (t - since >= 2) Next(); break;
                    case 2: s.Throttle = 1; if (old.M.Speed >= 25f && t - since > 0.2f) { s.Pinned = false; Next(); } break;      // it leaves
                    case 3: s.Throttle = 1; s.Pitch = -20; if (t - since >= 5) { Pin(); Next(); } break;
                    case 4: s.Throttle = 0; if (t - since >= 5) { s.Pinned = false; Next(); } break;
                    default: s.Throttle = 0; if (t - since >= 3) s.Done = true; break;
                }
            };
        }

        private static Pilot Sea()
        {
            var p = Parts(Keys(1, 0, 0), Keys(8, 1, 0), Keys(4, 1, -15), Keys(4, 1, 0, 60), Until(w => w.M.InWater, 90, 0, 10, 60), Keys(4, 0, 0, 60), Keys(8, 1, 0, 60), Keys(3, 1, -15, 60));
            return (i, t, old, s) => { s.Water = true; p(i, t, old, s); };
        }

        private static Pilot Gears(Craft craft)
        {
            var p = Parts(Keys(4, 1, 0), Keys(10, 1, 0), Keys(8, 1, 0), Keys(3, 1, -20), Keys(5, 0, 10, 40));
            return (i, t, old, s) => { p(i, t, old, s); if (i == (int)(4f / old.Body.Dt)) s.Top = craft.Top * 2f; if (i == (int)(14f / old.Body.Dt)) s.Top = craft.Top; };
        }

        private static Pilot Outside()
        {
            var p = Parts(Keys(12, 1, 0));
            return (i, t, old, s) =>
            {
                p(i, t, old, s);
                int At(float at) => (int)(at / old.Body.Dt);
                if (i == At(2)) s.SpeedAdd = 0.5f;
                if (i == At(4)) s.SpeedAdd = -0.5f;
                if (i == At(6)) s.SpeedAdd = 3f;
                if (i == At(8)) s.SpeedAdd = -3f;
                if (i == At(10)) s.Jump = 50f;
            };
        }

        private static readonly Craft Yellow = new Craft();
        private static readonly Craft SeaPlane = new Craft { Name = "SeaPlane", Floats = true };
        private static readonly Craft Jet = new Craft { Name = "FighterJet" };
        private static readonly Craft Fighter = new Craft { Name = "FighterPlane", Lift = 35f, Turn = 2f };
        private static readonly Craft Large = new Craft { Name = "LargePlane", Top = 40f, GearDownTop = 40f };

        private static Pilot Random(int seed, Craft craft, bool water)
        {
            var r = new System.Random(seed);
            float keys = 0, event_ = 3, holdEnd = 0, missEnd = 0;
            return (i, t, old, s) =>
            {
                float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
                s.Water = water;
                s.HardTouchdown = seed % 3 == 0;
                if (t >= keys)
                {
                    keys = t + F(0.3f, 4f);
                    s.Throttle = r.Next(6) switch { 0 => -1f, 1 => 0f, 2 => F(-1.5f, 1.5f), _ => 1f };
                    s.Pitch = r.Next(3) == 0 ? 0f : F(-80f, 80f);
                    if (r.Next(3) == 0) s.Pitch = Unity(s.Pitch);
                    if (r.Next(2) == 0) s.Yaw = F(0f, 360f);
                    if (old.M.Y > 150f) s.Pitch = F(10f, 40f);
                }
                if (t >= event_)
                {
                    event_ = t + F(2f, 9f);
                    int what = r.Next(4);
                    if (what == 0 && !s.Pinned) { s.Pinned = true; s.PinX = old.M.X; s.PinZ = old.M.Z; s.PinY = r.Next(2) == 0 ? 1f : Math.Max(0.5f, old.M.Y); s.Height = s.PinY; holdEnd = t + F(0.2f, 4f); }
                    else if (what == 1) { s.NoGround = true; missEnd = t + F(0.05f, 1.2f); }
                    else if (what == 2 && craft == Jet) s.Top = old.M.Top > 60f ? 50f : 100f;
                }
                if (s.Pinned && t >= holdEnd) s.Pinned = false;
                if (s.NoGround && t >= missEnd) s.NoGround = false;
            };
        }

        public static void Run(Action<bool, string> check)
        {
            var total = new Seen();
            void Case(string name, Craft craft, float seconds, float y, float speed, Func<Pilot> pilot, Func<Seen, bool> walked)
            {
                var seen = new Seen(); string first = null; int runs = 0;
                foreach (var set in All())
                {
                    runs++;
                    var d = Run(craft, set, seconds, y, speed, pilot(), seen);
                    if (d != null) { first = $"{name} {craft.Name}, {set}, {d}"; break; }
                }
                check(first == null, "golden flight " + first);
                if (first == null)
                    check(walked(seen), $"golden flight {name} {craft.Name} never got where it should: ground {seen.Ground} bump {seen.Bump} rest {seen.Rest} fly {seen.Fly} " +
                        $"take-offs {seen.TakeOffs} touchdowns {seen.Touchdowns} water {seen.Water} moved {seen.Moved} resting {seen.RestingOn} negative {seen.NegativeStart} nose {seen.NoseForced}");
                total.Ground += seen.Ground; total.Fly += seen.Fly; total.Rest += seen.Rest; total.Bump += seen.Bump;
            }
            Case("G1", Yellow, 200, 0, 0, WholeFlight, v => v.TakeOffs >= 48 && v.Touchdowns >= 48 && v.NoseForced > 0);
            Case("G2", Yellow, 30, 0, 0, Bumps, v => v.Bump > 0 && v.Rest > 0 && v.TakeOffs >= 24);
            Case("G3", Yellow, 150, 0, 30, Hard, v => v.Touchdowns >= 24 && v.TakeOffs >= 24);
            Case("G4", Yellow, 40, 100, 40, Held, v => v.RestingOn > 0 && v.Rest > 0 && v.TakeOffs >= 48);
            Case("G5", SeaPlane, 150, 0, 0, Sea, v => v.Water > 0 && v.Touchdowns >= 24 && v.TakeOffs >= 48);
            Case("G6", Jet, 30, 100, 50, () => Gears(Jet), v => v.Fly > 0);
            Case("G6", Fighter, 30, 100, 50, () => Gears(Fighter), v => v.Fly > 0);
            Case("G6", Large, 30, 100, 40, () => Gears(Large), v => v.Fly > 0);
            Case("G7", Yellow, 12, 100, 40, Outside, v => v.Moved >= 24 * 3 && v.Fly > 0);
            Case("G8", Yellow, 12, 200, -10, () => Parts(Keys(3, 0, 0), Keys(8, 1, 0)), v => v.NegativeStart >= 24);
            Case("G8", Yellow, 12, 200, -25, () => Parts(Keys(3, -1, 0), Keys(8, 1, 0)), v => v.NegativeStart >= 24);

            var random = new Seen(); string bad = null; int flights = 0;
            var crafts = new[] { Yellow, SeaPlane, Jet, Fighter, Large };
            for (int seed = 0; seed < 200 && bad == null; seed++)
            {
                var r = new System.Random(1000 + seed);
                var craft = crafts[seed % crafts.Length];
                var set = new Settings { Dt = r.Next(2) == 0 ? 1f / 60f : 0.02f, Feel = r.Next(3), Stall = r.Next(2) == 0, Help = r.Next(2) == 0 };
                bool water = craft.Floats && seed % 2 == 1;
                bool air = r.Next(3) == 0;
                var d = Run(craft, set, 60, air ? 80 : 0, air ? 35 : 0, Random(seed, craft, water), random);
                if (d != null) bad = $"G9 seed {seed} {craft.Name}, {set}, {d}"; else flights++;
            }
            check(bad == null, "golden flight " + bad);
            check(bad != null || random.Ground > 0 && random.Bump > 0 && random.Rest > 0 && random.Fly > 0 && random.TakeOffs > 200 && random.RestingOn > 0,
                $"golden flight G9 never got everywhere: ground {random.Ground} bump {random.Bump} rest {random.Rest} fly {random.Fly} take-offs {random.TakeOffs} resting {random.RestingOn}");
            Console.WriteLine($"golden flight: {flights}/200 random flights; steps ground {total.Ground + random.Ground}, bump {total.Bump + random.Bump}, rest {total.Rest + random.Rest}, flown {total.Fly + random.Fly}");
        }
    }
}
