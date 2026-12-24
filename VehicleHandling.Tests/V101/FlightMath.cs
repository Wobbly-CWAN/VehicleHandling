// Frozen. 1.0.1's flight; never change it to make a test pass.
using System;

namespace V101
{
    // System only, unit tested. Angles as in Unity: degrees, pitch positive with the nose down, bank positive to the left.

    internal enum FlightFeel { Light, Middle, Heavy }
    internal enum StallKind { Gentle, Never }

    /// <summary>How one plane flies. Built from the plane's own values, so modded planes work too.</summary>
    internal struct FlightTuning
    {
        public float Push;              // m/s2 at full throttle (the game's acceleration)
        public float TopSpeed;          // m/s, level at full throttle (the game's, follows the gear)
        public float LiftSpeed;         // m/s, below about this the plane sinks
        public float ClimbCost;         // height against speed, as a multiple of Push
        public float PathLag;           // s the flight path trails the nose
        public StallKind Stall;
        public bool LandingHelp;

        public const float IdlePower = 0.55f;       // of full power with the throttle released
        public const float AirBrake = 5f;           // m/s2 extra while S is held
        public const float LiftShareOfTop = 0.45f;  // lift speed is never more than this share of the top speed with the gear down
        public const float GearRate = 15f;          // m/s per second the top speed moves when the gear does
        public const float StallStarts = 1.15f, StallFull = 0.75f;     // times LiftSpeed
        public const float StallSink = 7f;          // m/s
        public const float StallNose = 15f;         // degrees down
        public const float SinkBuild = 1f, SinkEnd = 0.5f;             // s
        public const float BankShare = 0.6f, BankLimit = 55f;   // of the bank a real turn needs
        public const float FirmSlow = 0.65f, FirmFast = 1.15f;
        public const float FlareSink = 4f, FlarePerMetre = 0.35f, HelpHeight = 40f;   // landing help: most sink at the ground, more per metre of height, and from where
        public const float TakeOffNose = 5f, TakeOffHold = 2f;         // degrees up, s

        /// <param name="gearDownTop">The top speed with the gear down; the same as top for planes without a gear.</param>
        public static FlightTuning Of(FlightFeel feel, float push, float top, float gearDownTop, float lift, float climbPercent = 100f,
            StallKind stall = StallKind.Gentle, bool landingHelp = true)
        {
            float cost = feel == FlightFeel.Light ? 1f : feel == FlightFeel.Heavy ? 1.8f : 1.6f;
            return new FlightTuning
            {
                Push = push, TopSpeed = top, LiftSpeed = Math.Min(lift, LiftShareOfTop * gearDownTop), ClimbCost = cost * climbPercent / 100f,
                PathLag = feel == FlightFeel.Light ? 0.2f : feel == FlightFeel.Heavy ? 0.5f : 0.35f, Stall = stall, LandingHelp = landingHelp,
            };
        }
    }

    /// <summary>What is below a plane. Water is no ground: only a plane that floats can land on it. Over land every answer is the ground's own.</summary>
    internal static class Bottom
    {
        public const float Standing = 3f;       // m/s
        public const float NoWarning = 5f;      // m, below this a slow plane is landing or taking off

        /// <summary>Metres above what this plane can land on.</summary>
        /// <param name="ground">Metres above solid ground; float.MaxValue for none.</param>
        /// <param name="water">Metres above the water surface; float.MaxValue for none.</param>
        public static float Land(float ground, float water, bool floats, bool inWater) => !floats ? ground : inWater ? 0f : Math.Min(ground, Math.Max(0f, water));

        /// <summary>That is flat enough to land on. Water always is.</summary>
        public static bool Flat(bool groundFlat, float ground, float water, bool floats, bool inWater) => floats && (inWater || water < ground) || groundFlat;

        /// <summary>How hard the view shakes because the plane is too slow, 0..1.</summary>
        /// <param name="height">From Land.</param>
        /// <param name="moves">How fast it really moves, m/s: a plane that stands doesn't stall, whatever it stands on.</param>
        public static float StallWarning(float height, bool inWater, float speed, float lift, float moves = float.MaxValue) =>
            inWater || height < NoWarning || moves < Standing ? 0f : Flight.Clamp((1.3f * lift - speed) / (0.4f * lift), 0f, 1f);
    }

    /// <summary>A plane that something holds although no look at the ground finds it, like the edge of a lorry's bed under one wheel. Flown on, its own stall
    /// would press it down there and it could never leave.</summary>
    internal sealed class Resting
    {
        public const float Still = 0.7f, Asked = 2f, After = 0.3f, Falls = 3f;      // m/s it moves, m/s it should move, s, m/s down that end it
        private float _held;
        public bool On { get; private set; }

        public void Reset() { On = false; _held = 0f; }

        /// <summary>Once per physics step, before anything else is decided.</summary>
        public void Step(bool flying, float moves, float asked, float vy, float speed, float lift, float dt)
        {
            _held = flying && moves < Still && asked > Asked ? _held + dt : 0f;
            if (_held >= After) On = true;
            if (On && (speed >= lift || vy < -Falls)) Reset();
        }

        /// <summary>The speed after a step at rest. The game takes speed off a plane that hardly moves and sees no ground; with power it has to grow as on the ground.</summary>
        public static float Speed(float now, float before, float throttle, float acceleration, float top, float dt) =>
            throttle > 0f ? Math.Max(now, Math.Min(top, before + throttle * acceleration * dt)) : now;
    }

    /// <summary>A plane in the air, stepped by the host once per physics step.</summary>
    internal sealed class Flight
    {
        private const float Deg = (float)(Math.PI / 180);

        public float Speed, Sink;                       // m/s
        public float PathX, PathY, PathZ;               // unit vector
        public float Vx, Vy, Vz;                        // the velocity to set
        public float Stalled;                           // 0..1
        private float _top, _sinceTakeOff;

        /// <summary>Takes over a plane that is already moving, without a jump.</summary>
        public void Start(float speed, float vx, float vy, float vz, float nosePitch, float noseYaw, float topSpeed, bool tookOff)
        {
            Speed = Math.Max(0f, speed);
            Nose(nosePitch, noseYaw, out float nx, out float ny, out float nz);
            float m = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
            bool alongNose = m > 1f && (vx * nx + vy * ny + vz * nz) / m > 0.8f;
            PathX = alongNose ? vx / m : nx; PathY = alongNose ? vy / m : ny; PathZ = alongNose ? vz / m : nz;
            Sink = alongNose ? 0f : Math.Max(0f, ny * Speed - vy);
            _top = topSpeed;
            _sinceTakeOff = tookOff ? 0f : 1000f;
            Vx = vx; Vy = vy; Vz = vz;
        }

        public static float Smooth(float x) { x = Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
        public static float Clamp(float x, float a, float b) => x < a ? a : x > b ? b : x;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        public static void Nose(float pitch, float yaw, out float x, out float y, out float z)
        {
            float c = (float)Math.Cos(pitch * Deg);
            x = (float)Math.Sin(yaw * Deg) * c; y = -(float)Math.Sin(pitch * Deg); z = (float)Math.Cos(yaw * Deg) * c;
        }

        public static float StallOf(float speed, in FlightTuning t) => t.Stall == StallKind.Never ? 0f
            : Smooth((FlightTuning.StallStarts * t.LiftSpeed - speed) / ((FlightTuning.StallStarts - FlightTuning.StallFull) * t.LiftSpeed));

        /// <summary>Share of full power: released is IdlePower, S held is none.</summary>
        public static float Power(float throttle) => throttle >= 0f
            ? Lerp(FlightTuning.IdlePower, 1f, Math.Min(1f, throttle)) : FlightTuning.IdlePower * (1f + Math.Max(-1f, throttle));

        /// <summary>Speed, path and velocity after dt. nosePitch and noseYaw are where the plane points now.</summary>
        public void Step(in FlightTuning t, float throttle, float nosePitch, float noseYaw, float dt)
        {
            _sinceTakeOff += dt;
            float gear = FlightTuning.GearRate * dt;
            _top += Clamp(t.TopSpeed - _top, -gear, gear);
            float r = Speed / Math.Max(1f, _top), stall = StallOf(Speed, t);
            float brake = Math.Max(0f, -throttle) * FlightTuning.AirBrake * (1f - stall);
            Speed += (t.Push * (Power(throttle) - r * r - t.ClimbCost * PathY) - brake) * dt;
            Speed = Math.Max(t.Stall == StallKind.Never ? t.LiftSpeed : 0f, Speed);
            Stalled = StallOf(Speed, t);

            Nose(nosePitch, noseYaw, out float nx, out float ny, out float nz);
            float k = t.PathLag <= 0f ? 1f : 1f - (float)Math.Exp(-dt / t.PathLag);
            PathX += (nx - PathX) * k; PathY += (ny - PathY) * k; PathZ += (nz - PathZ) * k;
            float m = (float)Math.Sqrt(PathX * PathX + PathY * PathY + PathZ * PathZ);
            if (m < 0.01f) { PathX = nx; PathY = ny; PathZ = nz; } else { PathX /= m; PathY /= m; PathZ /= m; }

            float sink = FlightTuning.StallSink * Stalled;
            Sink += (sink - Sink) * (1f - (float)Math.Exp(-dt / (sink > Sink ? FlightTuning.SinkBuild : FlightTuning.SinkEnd)));
            Vx = PathX * Speed; Vy = PathY * Speed - Sink; Vz = PathZ * Speed;
        }

        /// <summary>The nose angle to steer to, from the one the pilot asks for.</summary>
        /// <param name="height">Metres above what the plane can land on, straight below; float.MaxValue for none or unknown.</param>
        /// <param name="flat">That is flat enough to land on.</param>
        public float NoseTarget(in FlightTuning t, float asked, float throttle, float height, bool flat)
        {
            float p = Clamp(asked, -85f, 85f);
            float s = Stalled * Clamp((height - 3f) / 6f, 0f, 1f);
            if (p < FlightTuning.StallNose) p = Lerp(p, FlightTuning.StallNose, s);
            if (throttle > 0f && _sinceTakeOff < FlightTuning.TakeOffHold) p = Math.Min(p, -FlightTuning.TakeOffNose);
            return t.LandingHelp && flat && height < FlightTuning.HelpHeight ? Math.Min(p, SteepestNose(Speed, Sink, height)) : p;
        }

        /// <summary>Landing help: the steepest nose angle that keeps the sink rate landable at this height.</summary>
        public static float SteepestNose(float speed, float sink, float height)
        {
            float most = FlightTuning.FlareSink + FlightTuning.FlarePerMetre * Math.Max(0f, height) - sink;
            float x = most / Math.Max(1f, speed);
            return x >= 1f ? 90f : (float)Math.Asin(Math.Max(0f, x)) / Deg;
        }

        /// <summary>Bank for a heading still to turn: to the right (positive) gives a negative angle. A share of what a real turn at that rate needs.</summary>
        /// <param name="quickness">The plane's rotationSpeed times Firm.</param>
        public static float Bank(float yawToGo, float speed, float quickness)
        {
            float rate = yawToGo * 2f * quickness * Deg;
            float bank = (float)Math.Atan(FlightTuning.BankShare * speed * rate / 19.62f) / Deg;
            return -Clamp(bank, -FlightTuning.BankLimit, FlightTuning.BankLimit);
        }

        /// <summary>Share of the game's own firmness.</summary>
        public static float Firm(float speed, in FlightTuning t)
        {
            float slow = t.LiftSpeed, full = Math.Max(slow + 5f, 0.7f * t.TopSpeed);
            return speed < full ? Lerp(FlightTuning.FirmSlow, 1f, Clamp((speed - slow) / (full - slow), 0f, 1f))
                : Lerp(1f, FlightTuning.FirmFast, Clamp((speed - full) / (0.6f * t.TopSpeed), 0f, 1f));
        }
    }
}
