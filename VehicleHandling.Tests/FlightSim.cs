using System;
using System.Collections.Generic;
using System.Numerics;

namespace VehicleHandling
{
    /// <summary>Test only: a plane or helicopter in open air. The attitude is the game's own spring (HawkMathUtils.ComputeTorque), stepped in 3D.
    /// No ground contact, water, wind, network jitter or uneven inertia.</summary>
    internal sealed class FlightSim
    {
        public struct Row { public float T, Pitch, Yaw, Bank, Speed, Vx, Vy, Vz, Y, X, Z, Stall, Asked; }

        public float Lift = 20f, Top = 50f, GearDownTop = 50f, TurnSetting = 1f, Dt = 1 / 60f, Ground = float.NaN;
        public float Water = float.NaN;      // height of a water surface; the plane floats, but the model has no water to float on
        public FlightFeel Feel = FlightFeel.Middle;
        public StallKind Stall = StallKind.Gentle;
        public bool HostMod = true, Help = true, Guest;     // Guest: 100 ms each way and one-byte angles
        public float Climb0 = 100f;
        public float Droop;      // degrees/s2 that push the nose down, as the seated pilot does: 20.8 gives the half degree at 50 m/s measured in the game
        public const float G = 19.62f;

        public Quaternion Q = Quaternion.Identity; public Vector3 W, V, P;
        public Flight F = new Flight(); public float Speed;
        public readonly List<Row> Rows = new List<Row>();

        public static Quaternion Euler(float x, float y, float z)
        {
            const float d = (float)(Math.PI / 180);
            return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, y * d) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, x * d) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z * d));
        }
        public static void Angles(Quaternion q, out float pitch, out float yaw, out float bank)
        {
            const float d = (float)(180 / Math.PI);
            var f = Vector3.Transform(Vector3.UnitZ, q); var r = Vector3.Transform(Vector3.UnitX, q); var u = Vector3.Transform(Vector3.UnitY, q);
            pitch = -(float)Math.Asin(Math.Max(-1, Math.Min(1, f.Y))) * d; yaw = (float)Math.Atan2(f.X, f.Z) * d; bank = (float)Math.Atan2(r.Y, u.Y) * d;
        }
        public static float Crush(float a) => (float)Math.Round(a * 127 / 360) * 360 / 127;

        public void Turn(Quaternion want, float freq, float damp)
        {
            float kp = 9 * freq * freq, kd = 4.5f * freq * damp;
            var e = want * Quaternion.Inverse(Q); if (e.W < 0) e = new Quaternion(-e.X, -e.Y, -e.Z, -e.W);
            var ax = new Vector3(e.X, e.Y, e.Z); float n = ax.Length(), an = 2 * (float)Math.Atan2(n, e.W);
            W += ((n > 1e-7f ? ax / n * kp * an : Vector3.Zero) - kd * W + Vector3.Transform(Vector3.UnitX, Q) * (Droop * (float)Math.PI / 180)) * Dt; W *= 1 - 0.05f * Dt;
            float w = W.Length(); if (w > 7f) { W *= 7f / w; w = 7f; }
            if (w > 1e-7f) Q = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(W / w, w * Dt) * Q);
        }

        public delegate void Pilot(float t, PlaneView v, float dt, out float throttle, out float pitch, out float yaw);

        public FlightSim Start(float speed, float pitch = 0, float y = 500) { Q = Euler(pitch, 0, 0); Speed = speed; P = new Vector3(0, y, 0); V = Vector3.Transform(Vector3.UnitZ, Q) * speed; F.Start(speed, V.X, V.Y, V.Z, pitch, 0, Top, false); return this; }

        public FlightSim Run(float seconds, Pilot pilot)
        {
            var seen = new List<PlaneView>(); float th = 0, xa = 0, ya = 0, last = -1; var sent = new Queue<(float, float, float, float)>();
            float t0 = Rows.Count == 0 ? 0 : Rows[Rows.Count - 1].T;
            for (int i = 0; i < (int)(seconds / Dt + .5f); i++)
            {
                float t = t0 + i * Dt; Angles(Q, out var p, out var yw, out _);
                var tune = FlightTuning.Of(Feel, 10, Top, GearDownTop, Lift, Climb0, Stall, Help);
                float h = float.IsNaN(Ground) ? float.MaxValue : P.Y - Ground;
                float land = Bottom.Land(h, float.IsNaN(Water) ? float.MaxValue : P.Y - Water, !float.IsNaN(Water), P.Y <= Water);
                seen.Add(new PlaneView { LandHeight = land, InWater = P.Y <= Water, Yaw = yw, Pitch = p, Speed = Speed, Vy = V.Y, Y = P.Y, LiftSpeed = tune.LiftSpeed, TopSpeed = Top, TurnSetting = TurnSetting, Height = h, OnGround = false });
                if (t - last >= 1 / 45f - 1e-5f)
                {
                    float d = last < 0 ? 1 / 45f : t - last; last = t;
                    pilot(t, seen[Math.Max(0, seen.Count - 1 - (Guest ? (int)(.1f / Dt) : 0))], d, out var a, out var b, out var c);
                    sent.Enqueue((t + (Guest ? .1f : 0f), a, Guest ? Crush(b) : b, Guest ? Crush(HeadingHold.Positive(c)) : c));
                }
                while (sent.Count > 0 && sent.Peek().Item1 <= t + 1e-5f) (_, th, xa, ya) = sent.Dequeue();
                float asked = xa, firm = 1, bank = -CameraHeading.Wrap(ya - yw);
                if (HostMod) { asked = F.NoseTarget(tune, xa, th, land, true); firm = Flight.Firm(Speed, tune); bank = Flight.Bank(CameraHeading.Wrap(ya - yw), Speed, TurnSetting * firm); }
                else Speed = Speed > Top ? Math.Max(Top, Speed - 10 * Dt) : Speed + (th == 0 ? (Speed > 0 ? -.2f : 0) : th) * 10 * Dt;
                Turn(Euler(asked, ya, bank), 2 * TurnSetting * firm, 2);
                Angles(Q, out p, out yw, out var bk);
                if (HostMod) { F.Step(tune, th, p, yw, Dt); Speed = F.Speed; V = new Vector3(F.Vx, F.Vy, F.Vz); }
                else { var n = Vector3.Transform(Vector3.UnitZ, Q); V = new Vector3(n.X * Speed, Speed >= Lift ? n.Y * Speed + 2 : V.Y, n.Z * Speed); V.Y -= G * Dt; }
                P += V * Dt;
                Rows.Add(new Row { T = t + Dt, Pitch = p, Yaw = yw, Bank = bk, Speed = Speed, Vx = V.X, Vy = V.Y, Vz = V.Z, X = P.X, Y = P.Y, Z = P.Z, Stall = F.Stalled, Asked = asked });
            }
            return this;
        }
        public Row At(float t) { foreach (var r in Rows) if (r.T >= t - 1e-4f) return r; return Rows[Rows.Count - 1]; }
        public Row End => Rows[Rows.Count - 1];

        /// <summary>A pilot with the mod's own controls.</summary>
        public static Pilot Own(Func<float, float> turn, Func<float, float> climb, Func<float, float> gas, bool help = true)
        {
            var s = new PlaneSteer();
            return (float t, PlaneView v, float dt, out float th, out float x, out float y) => { th = gas(t); s.Step(v, turn(t), climb(t), th, 100, help, dt); x = s.OutPitch; y = s.OutYaw; };
        }
        /// <summary>A pilot who steers with the view, as in the game.</summary>
        public static Pilot View(Func<float, float> pitch, Func<float, float> yaw, Func<float, float> gas) =>
            (float t, PlaneView v, float dt, out float th, out float x, out float y) => { th = gas(t); x = pitch(t); y = yaw(t); };
    }
}
