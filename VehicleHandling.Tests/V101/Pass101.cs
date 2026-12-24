// Frozen. 1.0.1's flight; never change it to make a test pass.
// Before, Prepare, After and GiveBack of VehicleHandling/PlaneFlight.cs at v1.0.1, line by line, without Unity. The settings, gravity and error
// checks are left out: the test never takes them.
using System;
using VehicleHandling;

namespace V101
{
    /// <summary>The game's fields of one plane, and what the step did to its body.</summary>
    internal sealed class Game
    {
        public float Speed, Lift, Top, Reverse, Acceleration, Turn;
        // the body and what is around it, as the step finds them
        public float X, Y, Z, Vx, Vy, Vz, EulerX, EulerY;
        public bool OnGround, InWater, Kinematic, Locked;
        public float RayHeight, RayLandHeight;
        public bool RayLandFlat;
        // what AddTorque asked for
        public bool Torqued;
        public float TorquePitch, TorqueYaw, TorqueBank, TorqueFrequency;
    }

    /// <summary>GroundBelow: looked for ten times a second.</summary>
    internal sealed class Ground
    {
        private float _next;
        public float Height = float.MaxValue, LandHeight = float.MaxValue;
        public bool LandFlat;

        public void Forget() => _next = 0f;

        public void Look(float time, float height, float landHeight, bool landFlat)
        {
            if (time < _next) return;
            _next = time + 0.1f;
            Height = height; LandHeight = landHeight; LandFlat = landFlat;
        }
    }

    internal sealed class Craft101
    {
        public readonly Ground Ground = new Ground();
        public float GearDownTop;
        public readonly Flight Flight = new Flight();
        public readonly Resting Resting = new Resting();
        public bool Flying, Blocked, FromWater;
        public float FlownX, FlownY, FlownZ;
        public float LastStep = -10f, OffGround;
    }

    internal struct Input { public float acceleration, xRotationAngle, yRotationAngle; }

    internal sealed class Pass101
    {
        private const float NoLift = 1e6f, OffGroundFor = 0.5f, SittingHeight = 1.5f;

        internal struct Call { public Craft101 Craft; public bool Fly, Rest; public float Before, Lift, Top, Acceleration, Turn, Throttle, Yaw, Pitch; public FlightTuning Tuning; }

        // the settings and the clock
        public FlightFeel Feel;
        public StallKind Stall;
        public bool LandingHelp;
        public float ClimbEffect = 100f, Time, FixedDeltaTime, GravityY = -19.62f;

        public readonly Craft101 Craft = new Craft101();

        public void Before(Game m, ref Input input, out Call state)
        {
            state = default;
            Craft101 c = Craft;
            if (c.Blocked) return;
            Prepare(m, c, ref input, ref state);
        }

        private void Prepare(Game m, Craft101 c, ref Input input, ref Call call)
        {
            if (m.Kinematic || m.Locked) { c.Flying = false; return; }
            float dt = FixedDeltaTime, throttle = Clamp(input.acceleration, -1f, 1f);
            if (Time - c.LastStep > 0.5f) { c.Flying = false; c.OffGround = 0f; c.Resting.Reset(); }      // just boarded
            c.LastStep = Time;
            // moved or given another speed from outside (teleport, respawn): start again from what the plane has now
            float now = m.Speed;
            if (c.Flying && (Magnitude(m.X - c.FlownX, m.Y - c.FlownY, m.Z - c.FlownZ) > 5f + 2f * Math.Abs(now) * dt || Math.Abs(now - c.Flight.Speed) > 1f)) { c.Flying = false; c.Ground.Forget(); }
            c.FlownX = m.X; c.FlownY = m.Y; c.FlownZ = m.Z;

            float lift = m.Lift, top = m.Top, acceleration = m.Acceleration, turn = m.Turn, speed = m.Speed;
            var t = FlightTuning.Of(Feel, acceleration, top, c.GearDownTop, lift, ClimbEffect,
                Stall, LandingHelp);
            bool onGround = m.OnGround, inWater = m.InWater;
            c.Ground.Look(Time, m.RayHeight, m.RayLandHeight, m.RayLandFlat);

            call = new Call { Craft = c, Lift = lift, Top = top, Acceleration = acceleration, Turn = turn, Throttle = throttle, Tuning = t, Yaw = input.yRotationAngle };
            if (onGround || inWater)
            {
                // The game's own rules. Lift comes with power only, so a landed plane stays down.
                c.Flying = false; c.OffGround = 0f; c.FromWater = inWater; c.Resting.Reset();
                m.Lift = throttle > 0f ? t.LiftSpeed : NoLift;
                if (throttle > 0f && speed >= t.LiftSpeed) input.xRotationAngle = Math.Min(CameraHeading.Wrap(input.xRotationAngle), -FlightTuning.TakeOffNose);
                return;
            }
            var f = c.Flight; bool rested = c.Resting.On;
            c.Resting.Step(c.Flying, Magnitude(m.Vx, m.Vy, m.Vz), Magnitude(f.Vx, f.Vy, f.Vz), m.Vy, speed, t.LiftSpeed, dt);
            if (c.Resting.On) c.Flying = false;
            if (!c.Flying)
            {
                c.OffGround += dt;
                if (speed < t.LiftSpeed)
                {
                    if (c.OffGround < OffGroundFor) return;      // a bump while taxiing
                    if (c.Resting.On || c.Ground.Height < SittingHeight) { call.Rest = true; call.Before = speed; return; }      // standing on something the ground check misses, another vehicle for one
                }
                c.Flight.Start(speed, m.Vx, m.Vy, m.Vz, CameraHeading.Wrap(m.EulerX), m.EulerY, t.TopSpeed, c.Ground.Height < 5f || c.FromWater || rested);
                c.Flying = true; c.FromWater = false;
            }
            call.Fly = true;
            call.Pitch = c.Flight.NoseTarget(t, CameraHeading.Wrap(input.xRotationAngle), throttle, c.Ground.LandHeight, c.Ground.LandFlat);
            m.Speed = c.Flight.Speed;
            m.Acceleration = 0f; m.Turn = 0f; m.Lift = -NoLift; m.Top = NoLift;
        }

        public void After(Game m, Call state)
        {
            if (state.Rest)
            {
                m.Speed = Resting.Speed(m.Speed, state.Before, state.Throttle, state.Acceleration, state.Top, FixedDeltaTime);
                return;
            }
            if (!state.Fly) return;
            var c = state.Craft; var f = c.Flight; var t = state.Tuning;
            f.Speed = Math.Max(0f, m.Speed);       // the game takes speed off a plane that is stuck
            f.Step(t, state.Throttle, CameraHeading.Wrap(m.EulerX), m.EulerY, FixedDeltaTime);
            m.Speed = f.Speed;

            float quick = state.Turn * Flight.Firm(f.Speed, t);
            float bank = Flight.Bank(CameraHeading.Wrap(state.Yaw - m.EulerY), f.Speed, quick);
            m.Torqued = true; m.TorquePitch = state.Pitch; m.TorqueYaw = state.Yaw; m.TorqueBank = bank; m.TorqueFrequency = quick * 2f;
            // The physics step adds one step of gravity to whatever is set here.
            m.Vx = f.Vx; m.Vy = f.Vy - GravityY * FixedDeltaTime; m.Vz = f.Vz;
        }

        public void GiveBack(Game m, Call state)
        {
            if (state.Craft == null) return;
            m.Lift = state.Lift; m.Top = state.Top;
            m.Acceleration = state.Acceleration; m.Turn = state.Turn;
        }

        private static float Clamp(float x, float a, float b) => x < a ? a : x > b ? b : x;
        private static float Magnitude(float x, float y, float z) => (float)Math.Sqrt(x * x + y * y + z * z);
    }
}
