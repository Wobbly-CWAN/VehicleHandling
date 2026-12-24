using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>One driven car: the snapshot of what it had, the values computed from it, the per-step work, the restore.</summary>
    internal sealed class CarSession
    {
        private const float TruckTarget = 0.5f;

        private static AccessTools.FieldRef<PlayerVehicleRoadMovement, float> _maxAngle, _brakeTorque, _downForce, _wheelStiffness, _defaultTop, _maxTorque, _topSpeedMph, _damageSpeedMul;
        private static AccessTools.FieldRef<Scooter, float> _rollForce;

        public static void FindFields()
        {
            _maxAngle = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("maxAngle");
            _brakeTorque = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("brakeTorque");
            _downForce = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("downForce");
            _wheelStiffness = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("wheelStiffness");
            _defaultTop = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("defaultTopSpeedMph");
            _maxTorque = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("maxTorque");
            _topSpeedMph = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("topSpeedMph");
            _damageSpeedMul = AccessTools.FieldRefAccess<PlayerVehicleRoadMovement, float>("damageSpeedMul");
            _rollForce = AccessTools.FieldRefAccess<Scooter, float>("force");
        }

        public static float MaxAngle(PlayerVehicleRoadMovement move) => _maxAngle(move);
        public static float DefaultTopSpeed(PlayerVehicleRoadMovement move) => _defaultTop(move);

        private sealed class Wheel
        {
            public WheelCollider Collider;
            public bool Steering, HandbrakeAxle;
            public float Scale, Radius, Mass;         // world units, kg
            public Vector3 FromCom;
            public float RestLoad;                    // kg standing still; bikes and three-wheelers only
            // what the car had
            public float ForceApp, Travel;
            public JointSpring Spring;
            public WheelFrictionCurve Side, Forward;
        }

        private readonly PlayerVehicleRoadMovement _move;
        private readonly Rigidbody _rb;
        private readonly List<Wheel> _wheels = new List<Wheel>();
        private readonly float _wheelbase, _track, _zr;
        private readonly bool _truck;
        private readonly VehicleClass _class;
        private TuningValues _t;             // the class's values, read again when a setting changes
        private readonly Stabiliser _stabiliser = new Stabiliser();
        private int _revision = -1;
        private float _front, _rear, _level, _sinceHandbrake = float.MaxValue;
        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        // bikes and three-wheelers
        private readonly bool _bike, _three, _rocket, _smallScooter;
        private readonly Scooter _scooter;
        private readonly float _scooterForce, _tipHalf;
        private float _arm, _lean, _ease, _air, _slideFrom = NarrowMath.SlideStart;
        private readonly HandBack _handBack = new HandBack();

        // the last step's values, for tests
        public float RearSlipDeg { get; private set; }
        public float LockDeg { get; private set; }
        public float StabiliserAccel { get; private set; }
        public float HelpShare => _handBack.Share;
        public CarSession(PlayerVehicleRoadMovement move, VehicleClass c)
        {
            _class = c;
            _t = ClassSettings.Resolve(c);
            _move = move;
            _rb = move.GetComponent<Rigidbody>();
            _truck = move.name.StartsWith("Vehicle_DeliveryTruck", StringComparison.Ordinal);
            float frontZ = float.MinValue, minZ = float.MaxValue, rearZ = 0f, track = float.MaxValue;
            int rearAxles = 0;
            float game = _wheelStiffness(move);
            _bike = c == VehicleClass.Bikes;
            _three = c == VehicleClass.ThreeWheeler;
            if (_bike || _three)
            {
                Wheel front = null, rearLeft = null, rearRight = null;
                foreach (var a in move.GetAxleInfos())
                {
                    var left = Scope.Used(a.leftWheel) ? Take(a.leftWheel, a, game) : null;
                    var right = a.rightWheel != a.leftWheel && Scope.Used(a.rightWheel) ? Take(a.rightWheel, a, game) : null;
                    if (a.bSteering) front = left ?? right;
                    else { rearLeft = left ?? right; rearRight = left != null ? right : null; }
                }
                float zf = front.FromCom.z, zr = rearRight != null ? (rearLeft.FromCom.z + rearRight.FromCom.z) / 2f : rearLeft.FromCom.z;
                front.RestLoad = NarrowMath.FrontLoad(_rb.mass, zf, zr);
                float back = _rb.mass - front.RestLoad;
                if (rearRight == null) rearLeft.RestLoad = back;
                else
                {
                    rearRight.RestLoad = back * -rearLeft.FromCom.x / (rearRight.FromCom.x - rearLeft.FromCom.x);
                    rearLeft.RestLoad = back - rearRight.RestLoad;
                }
                if (_three) _tipHalf = NarrowMath.TipHalf(front.FromCom.x, zf, rearLeft.FromCom.x, rearLeft.FromCom.z, rearRight.FromCom.x, rearRight.FromCom.z);
                if (_bike)
                {
                    _scooter = move.GetComponent<Scooter>();
                    if (_scooter) _scooterForce = _rollForce(_scooter);
                    _rocket = move.name.StartsWith("Vehicle_RocketBike", StringComparison.Ordinal);
                    _smallScooter = move.name.StartsWith("Vehicle_Scooter", StringComparison.Ordinal);
                }
                _wheelbase = zf - zr;
                _zr = zr;
                _front = _rear = FullStiffness();
                return;
            }
            foreach (var a in move.GetAxleInfos())
            {
                var left = Take(a.leftWheel, a, game);
                var right = Take(a.rightWheel, a, game);
                float z = (left.FromCom.z + right.FromCom.z) / 2f;
                track = Mathf.Min(track, Mathf.Abs(left.FromCom.x - right.FromCom.x));
                minZ = Mathf.Min(minZ, z);
                if (a.bSteering) frontZ = Mathf.Max(frontZ, z);
                else { rearZ += z; rearAxles++; }
            }
            _track = track;
            _wheelbase = frontZ - (rearAxles > 0 ? rearZ / rearAxles : minZ);
            _zr = rearAxles > 0 ? rearZ / rearAxles : 0f;
            _front = _rear = FullStiffness();
        }

        private Wheel Take(WheelCollider c, AxleInfo axle, float gameStiffness)
        {
            float scale = Mathf.Abs(c.transform.lossyScale.y);
            var w = new Wheel
            {
                Collider = c, Steering = axle.bSteering, HandbrakeAxle = axle.bHandbrake,
                Scale = scale, Radius = c.radius * scale, Mass = c.mass, FromCom = Scope.WheelFromCom(_rb, c),
                ForceApp = c.forceAppPointDistance, Travel = c.suspensionDistance, Spring = c.suspensionSpring,
                Side = c.sidewaysFriction, Forward = c.forwardFriction,
            };
            // the car may have been left with the handbrake on
            w.Side.stiffness = w.Forward.stiffness = gameStiffness;
            _wheels.Add(w);
            return w;
        }

        private float FullStiffness() => _wheelStiffness(_move) * _t.OverallGrip / 2f;

        private float Mu() => FullStiffness() * _wheels[0].Side.extremumValue;

        /// <summary>Force points, springs and travel, always from the snapshot.</summary>
        private void ApplyStatics()
        {
            if (_bike || _three) { ApplyNarrowStatics(); return; }
            int n = _wheels.Count;
            float mu = Mu(), preset = _t.LeanDepth;
            var depth = new float[n]; var x = new float[n]; var k = new float[n]; var travel = new float[n]; var target = new float[n];
            float sumKxx = 0f;
            foreach (var w in _wheels) sumKxx += w.Spring.spring * w.FromCom.x * w.FromCom.x;
            float speed = Mathf.Min(60f, DefaultTopSpeed(_move)) / HandlingMath.Mph;
            float lean = HandlingMath.LeanPerMetre(_rb.mass, HandlingMath.Grip(mu, Mathf.Abs(Physics.gravity.y), _downForce(_move), speed, _rb.mass), sumKxx);
            for (int i = 0; i < n; i++)
            {
                var w = _wheels[i];
                float rest = (1f - w.Spring.targetPosition) * w.Travel * w.Scale;
                depth[i] = HandlingMath.Depth(HandlingMath.DepthNow(w.FromCom.y, rest, w.Radius, w.ForceApp), preset, _track, mu,
                    lean, HandlingMath.DriverLever / _rb.mass);
                x[i] = w.FromCom.x;
                k[i] = w.Spring.spring;
                travel[i] = w.Travel * w.Scale;
                target[i] = _truck && Settings.TruckRide.Value ? TruckTarget : w.Spring.targetPosition;
            }
            bool soft = _t.HeavySprings && _track >= HandlingMath.NarrowTrack && HandlingMath.HeavyAllowed(_rb.mass, _downForce(_move), mu, Mathf.Abs(Physics.gravity.y),
                speed, depth, x, k, travel, target);
            for (int i = 0; i < n; i++)
            {
                var w = _wheels[i];
                if (!w.Collider) continue;
                var spring = w.Spring;
                spring.targetPosition = target[i];
                float distance = travel[i];
                if (soft)
                {
                    spring.spring *= HandlingMath.SpringFactor;
                    spring.damper *= HandlingMath.DamperFactor;
                    spring.targetPosition = HandlingMath.HeavyTarget(target[i], travel[i]);
                    distance += HandlingMath.ExtraTravel;
                }
                w.Collider.suspensionSpring = spring;
                w.Collider.suspensionDistance = soft ? distance / w.Scale : w.Travel;
                w.Collider.forceAppPointDistance = HandlingMath.ForceApp(depth[i], w.FromCom.y, (1f - spring.targetPosition) * distance, w.Radius);
            }
        }

        /// <summary>Bikes and three-wheelers: the car's own springs and travel, never soft; only the force points move.</summary>
        private void ApplyNarrowStatics()
        {
            float sum = 0f;
            foreach (var w in _wheels)
            {
                float rest = (1f - w.Spring.targetPosition) * w.Travel * w.Scale;
                float depth = _bike ? 0f : Mathf.Min(HandlingMath.DepthNow(w.FromCom.y, rest, w.Radius, w.ForceApp), NarrowMath.ForceDepth);
                sum += depth;
                if (!w.Collider) continue;
                w.Collider.suspensionSpring = w.Spring;
                w.Collider.suspensionDistance = w.Travel;
                w.Collider.forceAppPointDistance = HandlingMath.ForceApp(depth, w.FromCom.y, rest, w.Radius);
            }
            _arm = sum / _wheels.Count;
        }

        private void Substeps(float threshold, int below, int above)
        {
            foreach (var w in _wheels)
                if (w.Collider && w.Collider.enabled) { w.Collider.ConfigureVehicleSubsteps(threshold, below, above); return; }
        }

        /// <summary>After the game has written its values, for the next physics step.</summary>
        public void Step(float acceleration, float steering, bool handbrake)
        {
            if (_revision != Settings.Revision) { _revision = Settings.Revision; _t = ClassSettings.Resolve(_class); ApplyStatics(); }
            float dt = Time.fixedDeltaTime, gravity = Mathf.Abs(Physics.gravity.y);
            var rotation = _rb.rotation;
            var local = Quaternion.Inverse(rotation) * _rb.velocity;
            float vx = local.x, vz = local.z, v = Mathf.Sqrt(vx * vx + vz * vz);
            var up = rotation * Vector3.up;
            float yaw = Vector3.Dot(_rb.angularVelocity, up);
            float b = HandlingMath.RearSlip(vx, vz, yaw, _zr);
            float full = FullStiffness(), mu = Mu(), game = _wheelStiffness(_move), maxAngle = _maxAngle(_move);
            var first = _wheels[0];
            Substeps(5f, 12, HandlingMath.SubstepsAbove(dt, v, _rb.mass, gravity, _downForce(_move), _wheels.Count,
                full * first.Forward.extremumValue / first.Forward.extremumSlip, first.Mass));      // every step: Unity resets them whenever wheels are re-enabled

            HandlingMath.HandbrakeGrip(ref _front, ref _rear, full, handbrake, _t.HandbrakeRearGrip, _t.GripReturn, dt);
            _sinceHandbrake = handbrake ? 0f : _sinceHandbrake + dt;

            float grip = 0f, steerLock, angle;
            if (_bike || _three)
            {
                grip = HandlingMath.Grip(mu, gravity, _downForce(_move), v, _rb.mass);
                var side3 = rotation * Vector3.right;
                float tilt = Mathf.Atan2(side3.y, up.y) * Mathf.Rad2Deg;
                float ask = _bike ? _t.SteeringLimit * grip
                    : _t.TipLimit * NarrowMath.TiltEase(tilt, steering) * _tipHalf / _arm * (grip / mu);
                steerLock = NarrowMath.Lock(maxAngle, _wheelbase, v, ask);
                if (_bike)
                {
                    _slideFrom = NarrowMath.SlideFrom(_slideFrom, handbrake, dt);
                    steerLock *= NarrowMath.SlideEase(steering, b, vz, _slideFrom);
                }
                angle = _bike ? HandlingMath.SteerAngle(steering, steerLock, maxAngle, b, vz) : steering * steerLock;
            }
            else
            {
                steerLock = HandlingMath.Lock(maxAngle, _wheelbase, mu, _downForce(_move), _rb.mass, gravity, v, _t.SteeringLimit);
                angle = HandlingMath.SteerAngle(steering, steerLock, maxAngle, b, vz);
            }

            int grounded = 0;
            bool braking = false, writeGrip = _front != game || _rear != game;
            foreach (var w in _wheels)
            {
                var c = w.Collider;
                if (!c) continue;
                if (c.isGrounded) grounded++;
                if (w.Steering) c.steerAngle = angle;
                if (writeGrip)
                {
                    float s = w.Steering ? _front : _rear;
                    var side = c.sidewaysFriction; side.stiffness = s; c.sidewaysFriction = side;
                    var forward = c.forwardFriction; forward.stiffness = s; c.forwardFriction = forward;
                }
                if (c.brakeTorque > 0f && !(handbrake && w.HandbrakeAxle)) braking = true;
            }

            float turn = 0f;
            if (_bike || _three)
            {
                turn = NarrowMath.TurnAsked(v, angle, _wheelbase, grip);
                _ease = _bike ? NarrowMath.Ease(_ease, turn, yaw, v, grip, b, dt) : 0f;
            }

            if (!braking) _level = 0f;
            else if (v < 1f) _level = 1f;            // parking: the game's value stays
            else
            {
                _level = HandlingMath.BrakeLevel(_level, dt, _t.BrakeBuildUp);
                foreach (var w in _wheels)
                {
                    var c = w.Collider;
                    if (!c || c.brakeTorque <= 0f || (handbrake && w.HandbrakeAxle)) continue;
                    c.brakeTorque = _bike || _three
                        ? NarrowMath.BrakeTorque(c.brakeTorque, _level, w.RestLoad, _rb.mass, w.Radius, _t.BrakePeak, _t.TurnBraking / 100f, _ease, !w.Steering, mu, gravity)
                        : HandlingMath.BrakeTorque(c.brakeTorque, _level, c.sprungMass, w.Radius, _t.BrakePeak, mu, gravity);
                }
            }

            var position = _rb.position;
            if (_hasLastPosition && (position - _lastPosition).sqrMagnitude > 25f) { _stabiliser.Clear(); _lean = _ease = 0f; }     // teleport or respawn
            _lastPosition = position; _hasLastPosition = true;
            // Another mod holds it (a tornado): nothing of ours turns or pushes the body. Steering, grip and brakes only work through a tyre on the ground.
            bool held = Claims.On(_rb);
            float help = _handBack.Step(held, dt);
            if (held)
            {
                _stabiliser.Clear(); _lean = _ease = _air = 0f;
                RearSlipDeg = b * HandlingMath.Deg; LockDeg = steerLock; StabiliserAccel = 0f;
                return;
            }
            float a = _stabiliser.Step((SlideMode)(int)_t.SlideControlMode, _t.SlideControlStrength / 100f, Settings.HoldAngle.Value, dt,
                b, v, vz, yaw, (float)grounded / _wheels.Count, handbrake || _sinceHandbrake < Mathf.Max(0.4f, _t.GripReturn), Settings.FreeHoldAngle.Value);
            if (_bike)
            {
                _air = grounded == 0 ? _air + dt : 0f;
                if (_air > NarrowMath.AirWait && up.y > 0.5f && _sinceHandbrake >= 0.4f) a += NarrowMath.AirYaw(vx, vz, yaw);
            }
            a *= help;
            if (a != 0f) _rb.AddTorque(up * a, ForceMode.Acceleration);

            if (_bike || _three)
            {
                // roll, last
                var fwd = rotation * Vector3.forward;
                var right = rotation * Vector3.right;
                float roll = Mathf.Atan2(right.y, up.y) * Mathf.Rad2Deg, rate = Vector3.Dot(_rb.angularVelocity, fwd);
                if (_bike)
                {
                    float most = _rocket ? _t.LeanAngle * NarrowMath.RocketBikeLean / NarrowMath.FullLean : _smallScooter ? _t.LeanAngle * NarrowMath.ScooterLean / NarrowMath.FullLean : _t.LeanAngle;
                    float want = grounded * 2 >= _wheels.Count ? NarrowMath.LeanTarget(turn, gravity, most) : 0f;
                    _lean = HandlingMath.MoveTowards(_lean, want, NarrowMath.LeanRate(_t.Feel) * dt);
                    float spring = _scooter && _scooter.enabled ? _scooterForce : 0f;
                    _rb.AddTorque(fwd * (NarrowMath.RollAccel(roll, _lean, rate, spring, fwd.y) * help), ForceMode.Acceleration);
                    // the game pushes a tilted vehicle for hill starts; a lean alone is no hill
                    float push = NarrowMath.FalseHillPush(_move.GetCurrentSpeed(), _maxTorque(_move) * acceleration * _damageSpeedMul(_move), handbrake,
                        _topSpeedMph(_move), Vector3.Angle(Vector3.up, up), fwd.y);
                    if (push != 0f) _rb.AddForce(fwd * -push, ForceMode.Acceleration);
                }
                else if (grounded > 0) _rb.AddTorque(fwd * (-NarrowMath.ThreeRollDamping * rate * help), ForceMode.Acceleration);
            }

            RearSlipDeg = b * HandlingMath.Deg;
            LockDeg = steerLock;
            StabiliserAccel = a;
        }

        /// <summary>Puts back what the car had. Steering, motor and brake torque are the game's, rewritten by it.</summary>
        public void Restore()
        {
            foreach (var w in _wheels)
            {
                var c = w.Collider;
                if (!c) continue;
                c.forceAppPointDistance = w.ForceApp;
                c.suspensionSpring = w.Spring;
                c.suspensionDistance = w.Travel;
                c.sidewaysFriction = w.Side;
                c.forwardFriction = w.Forward;
            }
            Substeps(5f, 5, 1);    // Unity's default
        }
    }
}
