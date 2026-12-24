using System;

namespace VehicleHandling
{
    internal enum FlightMode { None, Ground, Bump, Rest, Fly }

    /// <summary>A plane at the start of a physics step, with the game's own values.</summary>
    internal struct PlaneNow
    {
        public float Dt, Speed, Acceleration, Top;      // Speed: the game's currentSpeed
        public float Vx, Vy, Vz, Pitch, Yaw, Height;    // Pitch from -180 to 180
        public bool OnGround, InWater;
        public FlightTuning Tuning;
    }

    /// <summary>What one flown step sets.</summary>
    internal struct PlaneSet { public float Pitch, Yaw, Bank, Quick, Speed, Vx, Vy, Vz; }

    /// <summary>One plane on the host: who flies this step, and our step. No game types, so the tests run it as it is.</summary>
    internal sealed class PlanePass
    {
        public const float OffGroundFor = 0.5f, SittingHeight = 1.5f;

        public readonly Flight Flight = new Flight();
        public readonly Resting Resting = new Resting();
        public readonly Drift Drift = new Drift();
        public FlightMode Mode;
        public bool Flying, FromWater;
        public float OffGround;
        private float _last = -10f, _x, _y, _z;
        private bool _rest;
        private float _before, _throttle, _acceleration, _top;

        /// <summary>Ours stops here; the next flown step starts from what the plane has then.</summary>
        public void Stop() { Flying = false; Drift.Clear(); }

        /// <summary>Somebody else has the plane.</summary>
        public void Forget() { Stop(); OffGround = 0f; FromWater = false; Resting.Reset(); }

        /// <summary>First in each step: the speed, put right after a step at rest. The game has taken some off by then.</summary>
        /// <param name="followed">The last step was the one before.</param>
        public float Rested(float speed, bool followed, float dt)
        {
            if (!_rest) return speed;
            _rest = false;
            return followed ? Resting.Speed(speed, _before, _throttle, _acceleration, _top, dt) : speed;
        }

        /// <summary>For a step at rest: the throttle it is flown with.</summary>
        public void AtRest(float throttle) { _throttle = throttle; _rest = true; }

        /// <summary>True when the plane was moved or given another speed from outside (teleport, respawn).</summary>
        public bool Arrive(float time, float x, float y, float z, float speed, float dt)
        {
            if (time - _last > 0.5f) { Stop(); OffGround = 0f; Resting.Reset(); }      // just boarded
            _last = time;
            float dx = x - _x, dy = y - _y, dz = z - _z;
            bool moved = Flying && ((float)Math.Sqrt(dx * dx + dy * dy + dz * dz) > 5f + 2f * Math.Abs(speed) * dt || Math.Abs(speed - Flight.Speed) > 1f);
            if (moved) Stop();
            _x = x; _y = y; _z = z;
            return moved;
        }

        public void Choose(in PlaneNow n)
        {
            var t = n.Tuning;
            if (n.OnGround || n.InWater)
            {
                // The game's own rules, with our lift speed and take-off nose.
                Stop(); OffGround = 0f; FromWater = n.InWater; Resting.Reset();
                Mode = FlightMode.Ground;
                return;
            }
            bool rested = Resting.On;
            Resting.Step(Flying, Length(n.Vx, n.Vy, n.Vz), Length(Flight.Vx + Drift.X, Flight.Vy + Drift.Y, Flight.Vz + Drift.Z), n.Vy, n.Speed, t.LiftSpeed, n.Dt);
            if (Resting.On) Stop();
            if (!Flying)
            {
                OffGround += n.Dt;
                if (n.Speed < t.LiftSpeed)
                {
                    if (OffGround < OffGroundFor) { Mode = FlightMode.Bump; return; }      // a bump while taxiing
                    if (Resting.On || n.Height < SittingHeight)      // standing on something the ground check misses, another vehicle for one
                    {
                        Mode = FlightMode.Rest; _before = n.Speed; _acceleration = n.Acceleration; _top = n.Top;
                        return;
                    }
                }
                Flight.Start(n.Speed, n.Vx, n.Vy, n.Vz, n.Pitch, n.Yaw, t.TopSpeed, n.Height < 5f || FromWater || rested);
                Flying = true; FromWater = false;
            }
            Mode = FlightMode.Fly;
        }

        /// <param name="speed">The game's speed after its own code: it takes some off a plane that is stuck.</param>
        /// <param name="gravity">The world's, negative.</param>
        public PlaneSet Fly(in FlightTuning t, float turn, float throttle, float askedPitch, float askedYaw, float landHeight, bool landFlat,
            float speed, float nosePitch, float noseYaw, float gravity, float pushX, float pushY, float pushZ, float dt)
        {
            var set = new PlaneSet { Yaw = askedYaw };
            // Before the speed and the step: the nose follows what the last step left.
            set.Pitch = Flight.NoseTarget(t, askedPitch, throttle, landHeight, landFlat);
            Flight.Speed = Math.Max(0f, speed);
            Flight.Step(t, throttle, nosePitch, noseYaw, dt);
            set.Speed = Flight.Speed;
            set.Quick = turn * Flight.Firm(Flight.Speed, t);
            set.Bank = Flight.Bank(CameraHeading.Wrap(askedYaw - noseYaw), Flight.Speed, set.Quick);
            Drift.Step(pushX, pushY, pushZ, dt);
            // The physics step adds one step of gravity to whatever is set here.
            set.Vx = Flight.Vx; set.Vy = Flight.Vy - gravity * dt; set.Vz = Flight.Vz;
            if (Drift.Any) { set.Vx += Drift.X; set.Vy += Drift.Y; set.Vz += Drift.Z; }
            return set;
        }

        private static float Length(float x, float y, float z) => (float)Math.Sqrt(x * x + y * y + z * z);
    }
}
