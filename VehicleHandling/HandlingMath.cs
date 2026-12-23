// The formulas for cars. System only (no UnityEngine): the tests link this file.
// Units: m, s, rad, kg; steering angles are degrees.
using System;

namespace VehicleHandling
{
    internal enum Preset { Light, Middle, Heavy }

    internal enum SlideMode { Growth, Handbrake, Off }

    internal struct PresetValues
    {
        public float Depth, BrakePeak, BrakeBuild;
        public bool HeavySprings;
    }

    internal static class HandlingMath
    {
        public const float Mph = 2.2369363f;
        public const float Deg = 57.2957795f;

        public const float SpringFactor = 0.8f, DamperFactor = 0.894f, ExtraTravel = 0.06f;
        public const float MaxLeanDeg = 7f, MinTravelLeft = 0.02f;
        public const float HandbrakeGripRate = 10f;
        public const float MaxUnload = 0.92f, DriverLever = 24f, MinDepth = 0.05f;     // share of the inside wheels' load; kg m; m
        public const float NarrowTrack = 1.4f, NarrowUnload = 0.65f;                   // m; the quad bikes tip over bumps otherwise
        public const float HandbrakeHold = 35f, HoldDrop = 40f;                         // deg, deg/s

        public static PresetValues Of(Preset p)
        {
            switch (p)
            {
                case Preset.Light: return new PresetValues { Depth = 0.20f, BrakePeak = 32f, BrakeBuild = 0.15f };
                case Preset.Heavy: return new PresetValues { Depth = 0.35f, BrakePeak = 24f, BrakeBuild = 0.35f, HeavySprings = true };
                default: return new PresetValues { Depth = 0.30f, BrakePeak = 28f, BrakeBuild = 0.25f };
            }
        }

        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        public static float MoveTowards(float current, float target, float maxDelta) =>
            Math.Abs(target - current) <= maxDelta ? target : current + Math.Sign(target - current) * maxDelta;

        /// <summary>Sideways grip in m/s2 at total speed v.</summary>
        public static float Grip(float mu, float gravity, float downForce, float v, float mass) => mu * (gravity + downForce * v / mass);

        /// <summary>Steering lock in degrees at total speed v (m/s).</summary>
        public static float Lock(float maxAngle, float wheelbase, float mu, float downForce, float mass, float gravity, float v, float limit)
        {
            float today = maxAngle * Clamp(1f - v * Mph / 100f, 0.2f, 1f);
            float factor = maxAngle <= 30f ? Clamp(wheelbase / 3.4f, 1f, 1.6f) : 1f;
            float grip = limit * wheelbase * Grip(mu, gravity, downForce, v, mass) / Math.Max(v * v, 1f) * Deg;
            return Math.Min(Math.Min(Math.Max(35f, maxAngle), today * factor), grip);
        }

        /// <summary>The front wheels' angle; b is the rear slip (rad), vz the forward speed.</summary>
        public static float SteerAngle(float steering, float steerLock, float maxAngle, float b, float vz)
        {
            if (steering * b > 0f && vz > 0f) steerLock = Math.Min(Math.Max(35f, maxAngle), steerLock + Math.Abs(b) * Deg);
            return steering * steerLock;
        }

        /// <summary>Slip angle at the rear axle; zr is the rear axle's z relative to the centre of mass (negative).</summary>
        public static float RearSlip(float vx, float vz, float yaw, float zr) =>
            vx * vx + vz * vz < 1f ? 0f : (float)Math.Atan2(vx + yaw * zr, vz);

        /// <summary>Radians of lean per metre of depth at full grip, before the lean itself moves the force point. sumKxx: spring
        /// rate times x squared over all wheels.</summary>
        public static float LeanPerMetre(float mass, float grip, float sumKxx) => mass * grip / sumKxx;

        /// <summary>Depth of the force point below the centre of mass. now: today's depth; preset: the lean depth. The last cap keeps
        /// weight on the inside wheels at full grip: leaning out lowers the loaded outside force points further (leanPerMetre), and the
        /// driver's weight sits high (driver: DriverLever / mass, metres).</summary>
        public static float Depth(float now, float preset, float track, float mu, float leanPerMetre, float driver)
        {
            float full = track / (2f * mu);
            float depth = Math.Min(Math.Max(now, Math.Min(preset, 0.6f * full)), 0.85f * full);
            float cap = (track < NarrowTrack ? NarrowUnload : MaxUnload) * full * (1f - leanPerMetre * track / 2f) - driver;
            return Math.Min(depth, Math.Max(cap, MinDepth));
        }

        /// <summary>Wheel substeps above 5 m/s. 15 at the normal 1/60 s step. At 1/30 s (physics precision Low) 15 would cost grip:
        /// the first substep of every step carries a damper spike that grows with step x count, and the engine cuts a wheel's load off at
        /// 3x its rest load. So take only as many as the explicit wheel spin needs to stay steady: more when slow, never under 5.
        /// slipStiffness: forward friction value / slip at the peak x stiffness.</summary>
        public static int SubstepsAbove(float dt, float v, float mass, float gravity, float downForce, int wheels, float slipStiffness, float wheelMass)
        {
            if (dt <= 0.02f) return 15;
            float load = 1.7f * mass * (gravity + downForce * v / mass) / wheels;      // the most loaded wheel in a hard turn
            float rate = 2f * slipStiffness * load / (wheelMass * Math.Max(v, 1f));   // 1/s; unstable once rate x substep passes 2
            return (int)Clamp((float)Math.Ceiling(0.75f * rate * dt), 5f, 15f);
        }

        /// <summary>Today's depth from the snapshot values; y: wheel centre relative to the centre of mass.</summary>
        public static float DepthNow(float y, float rest, float radius, float forceApp) => -(y - rest - radius + forceApp);

        public static float ForceApp(float depth, float y, float rest, float radius) => -depth - (y - rest - radius);

        public static float HeavyTarget(float target, float travel) => (target * travel + ExtraTravel) / (travel + ExtraTravel);

        /// <summary>Whether the soft springs leave enough travel and not too much lean at 0.9 of the grip. v: m/s.
        /// Per wheel: depth, x (from the centre of mass), stock spring k, travel and target position.</summary>
        public static bool HeavyAllowed(float mass, float downForce, float mu, float gravity, float v,
            float[] depth, float[] x, float[] k, float[] travel, float[] target)
        {
            float meanDepth = 0f, sumK = 0f, sumKxx = 0f, half = 0f;
            for (int i = 0; i < depth.Length; i++)
            {
                float soft = k[i] * SpringFactor;
                meanDepth += depth[i] / depth.Length;
                sumK += soft;
                sumKxx += soft * x[i] * x[i];
                half = Math.Max(half, Math.Abs(x[i]));
            }
            float lean = mass * 0.9f * Grip(mu, gravity, downForce, v, mass) * meanDepth / sumKxx;   // rad
            float feedback = 1f - lean / meanDepth * half;      // leaning out lowers the outside force points, which adds lean
            if (feedback <= 0.1f || lean / feedback * Deg > MaxLeanDeg) return false;
            float down = downForce * v / sumK;
            for (int i = 0; i < depth.Length; i++)
            {
                float soft = travel[i] + ExtraTravel;
                float left = soft * (1f - HeavyTarget(target[i], travel[i])) - lean * Math.Abs(x[i]) - down;
                if (left < MinTravelLeft) return false;
            }
            return true;
        }

        /// <summary>Front and rear tyre stiffness with the handbrake on and on release; k: the car's full stiffness.</summary>
        public static void HandbrakeGrip(ref float front, ref float rear, float k, bool handbrake, float rearGrip, float returnTime, float dt)
        {
            if (handbrake)
            {
                front = MoveTowards(front, k / 2f, HandbrakeGripRate * dt);
                rear = MoveTowards(rear, rearGrip * k / 2f, HandbrakeGripRate * dt);
            }
            else if (returnTime <= 0f) front = rear = k;
            else
            {
                front = MoveTowards(front, k, k / returnTime * dt);
                rear = MoveTowards(rear, k, k / returnTime * dt);
            }
        }

        public static float BrakeLevel(float level, float dt, float build) => build <= dt ? 1f : Math.Min(1f, level + dt / build);

        public static float BrakeTorque(float game, float level, float sprungMass, float radius, float peak, float mu, float gravity) =>
            Math.Min(game, level * sprungMass * radius * Math.Min(peak, 0.82f * mu * gravity));
    }

    /// <summary>The yaw acceleration against a slide (rad/s2; positive turns the car right).</summary>
    internal sealed class Stabiliser
    {
        private float _b0, _b1, _b2;       // the last three rear slips, _b2 newest
        private int _samples;
        private SlideMode _mode = SlideMode.Growth;
        private float _hold = HandlingMath.HandbrakeHold;

        public void Clear() => _samples = 0;

        public float Step(SlideMode mode, float strength, bool holdAngle, float dt,
            float b, float v, float vz, float yaw, float grounded, bool handbrakeOrReturning, float freeHold)
        {
            // where the push back starts: 35 degrees while the handbrake is used, then down to freeHold
            _hold = handbrakeOrReturning ? HandlingMath.HandbrakeHold : Math.Max(freeHold, _hold - HandlingMath.HoldDrop * dt);
            if (mode != _mode) { _mode = mode; Clear(); }
            _b0 = _b1; _b1 = _b2; _b2 = b;
            if (_samples < 3) _samples++;
            if (grounded < 0.5f) { Clear(); return 0f; }
            float fade = vz > 0f ? HandlingMath.Clamp((v - 3f) / 3f, 0f, 1f) * grounded : 0f;
            if (fade == 0f || mode == SlideMode.Off) return 0f;

            float a = 0f, hold;
            float deg = Math.Abs(b) * HandlingMath.Deg;
            if (mode == SlideMode.Growth)
            {
                if (_samples >= 3)
                {
                    float rate = (_b2 - _b0) / (2f * dt);
                    float k = strength * (1f + 11f * HandlingMath.Clamp((deg - 10f) / 25f, 0f, 1f));
                    if (rate * b > 0f) a = Math.Sign(rate) * k * Math.Max(0f, Math.Abs(rate) - 2f / HandlingMath.Deg);
                }
                hold = _hold;
            }
            else
            {
                if (handbrakeOrReturning) a = -2f * strength * yaw;
                hold = 20f;
            }
            if (holdAngle && deg > hold) a += Math.Sign(b) * 16f * strength * (deg - hold) / HandlingMath.Deg;
            return HandlingMath.Clamp(a, -12f, 12f) * fade;
        }
    }
}
