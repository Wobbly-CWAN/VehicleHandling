using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>Planes on the host, through the toolkit's plane pipeline. In the air we own the movement: the toolkit switches the game's speed, lift and
    /// torque off for the step and ours follow. On the ground the game moves the plane, with our lift speed and take-off nose.</summary>
    internal static class PlaneFlight
    {
        private const float NoLift = 1e6f;

        private sealed class Slot { public Craft Craft; }
        private static readonly ConditionalWeakTable<ModVehicle, Slot> Known = new ConditionalWeakTable<ModVehicle, Slot>();
        private static ModPipelineHook _nose, _lift, _flight;

        public static void Install(PatchGroup g) => Craft.FindFields();

        /// <summary>Once, after Install worked.</summary>
        public static void Register()
        {
            _nose = ModVehiclePipeline.On(Plugin.Instance, "take-off nose", ModVehicleKind.Plane, ModVehicleStage.HostControls, Nose);
            _lift = ModVehiclePipeline.On(Plugin.Instance, "lift speed", ModVehicleKind.Plane, ModVehicleStage.ValuesBefore, Lift);
            Settings.Enabled.SettingChanged += (_, __) => Own();
            AircraftSettings.Flight.SettingChanged += (_, __) => Own();
            ModGameMode.Changed += Own;
            Own();
        }

        /// <summary>We ask for the planes only while our flight is on, so another mod can have them otherwise.</summary>
        private static void Own()
        {
            bool want = Settings.On && AircraftSettings.Flight.Value;
            if (want && _flight == null) _flight = ModVehiclePipeline.OwnMovement(Plugin.Instance, "flight", ModVehicleKind.Plane, Wants, Fly);
            else if (!want && _flight != null) { _flight.Dispose(); _flight = null; }
        }

        /// <summary>What isn't hooked, "" for nothing.</summary>
        public static string Off()
        {
            foreach (var h in new[] { _nose, _lift, _flight }) if (h != null && !h.Active) return h.Name + ": " + h.Error;
            return _nose == null || _lift == null ? "never registered" : "";
        }

        /// <summary>Who flies planes instead of us, null for nobody.</summary>
        public static string FlownBy => _flight?.LostTo;

        private static Craft Of(ModVehicle v)
        {
            if (Known.TryGetValue(v, out var slot)) return slot.Craft;
            var plane = v.Body ? v.Body.GetComponent<PlayerPlaneMovement>() : null;
            slot = new Slot { Craft = plane ? Craft.Of(plane) : null };
            Known.Add(v, slot);
            return slot.Craft;
        }

        // Who flies this step. The first of the three hooks to run decides, once per physics step.
        private static void Decide(ModVehicle v, Craft c)
        {
            float now = Time.fixedTime, dt = Time.fixedDeltaTime;
            if (now == c.DecidedAt) return;
            var m = c.Plane; var p = c.Pass;
            bool followed = now - c.DecidedAt < 1.5f * dt;
            c.DecidedAt = now;
            p.Mode = FlightMode.None;
            float speed = Craft.Speed(m), rested = p.Rested(speed, followed, dt);
            if (rested != speed) Craft.Speed(m) = speed = rested;
            if (!followed) p.Stop();                        // locked, no driver or no controls in between
            if (c.Blocked) return;
            if (!Settings.On || !AircraftSettings.Flight.Value || !c.NormalGravity()) { p.Stop(); return; }
            // Not ours to fly: another mod or the normal game was picked, or somebody holds it.
            if (_flight == null || !_flight.Active || _flight.LostTo != null || v.IsHeld || ModVehiclePipeline.IsOwnerUnknown(v, out _)) { p.Forget(); c.Ground.Forget(); return; }

            var rb = c.Body; var at = rb.position;
            if (p.Arrive(Time.time, at.x, at.y, at.z, speed, dt)) c.Ground.Forget();
            bool onGround = c.OnGround();
            c.LookBelow(onGround);
            var angles = rb.rotation.eulerAngles; var velocity = rb.velocity;
            float acceleration = Craft.Acceleration(m), top = Craft.Top(m);
            c.Tuning = Tune(c, acceleration, top, Craft.Lift(m));
            p.Choose(new PlaneNow
            {
                Dt = dt, Speed = speed, Acceleration = acceleration, Top = top, Vx = velocity.x, Vy = velocity.y, Vz = velocity.z,
                Pitch = CameraHeading.Wrap(angles.x), Yaw = angles.y, Height = c.Ground.Height, OnGround = onGround, InWater = c.InWater, Tuning = c.Tuning,
            });
            if (p.Mode == FlightMode.Fly) Craft.Speed(m) = p.Flight.Speed;
        }

        private static FlightTuning Tune(Craft c, float acceleration, float top, float lift) => FlightTuning.Of(AircraftSettings.Feel.Value, acceleration, top,
            c.GearDownTop, lift, AircraftSettings.ClimbEffect.Value, AircraftSettings.Stall.Value, AircraftSettings.LandingHelp.Value);

        private static bool Wants(ModVehicle v)
        {
            Craft c = null;
            try { c = Of(v); if (c == null) return false; Decide(v, c); return c.Pass.Mode == FlightMode.Fly; }
            catch (Exception e) { Block(c, e); return false; }
        }

        private static void Nose(ref ModVehicleContext s)
        {
            Craft c = null;
            try
            {
                c = Of(s.Vehicle); if (c == null || !s.Vehicle.HasDriver) return;
                Decide(s.Vehicle, c);
                if (c.Pass.Mode == FlightMode.Ground && s.Input.Throttle > 0f && Craft.Speed(c.Plane) >= c.Tuning.LiftSpeed)
                    s.Input.Pitch = Mathf.Min(CameraHeading.Wrap(s.Input.Pitch), -FlightTuning.TakeOffNose);
            }
            catch (Exception e) { Block(c, e); }
        }

        private static void Lift(ref ModVehicleContext s)
        {
            Craft c = null;
            try
            {
                c = Of(s.Vehicle); if (c == null || !s.Vehicle.HasDriver) return;
                Decide(s.Vehicle, c);
                float throttle = Mathf.Clamp(s.Input.Throttle, -1f, 1f);
                // Lift comes with power only, so a landed plane stays down.
                if (c.Pass.Mode == FlightMode.Ground) s.Modify(ModVehicleValue.LiftSpeed, ModModifier.Set(throttle > 0f ? c.Tuning.LiftSpeed : NoLift));
                else if (c.Pass.Mode == FlightMode.Rest) c.Pass.AtRest(throttle);
            }
            catch (Exception e) { Block(c, e); }
        }

        private static void Fly(ref ModVehicleContext s)
        {
            Craft c = null;
            try
            {
                c = Of(s.Vehicle); var rb = c.Body;
                // With other mods' changes to the plane's values; without any, the numbers Decide used.
                var t = Tune(c, s.Value(ModVehicleValue.Acceleration), s.Value(ModVehicleValue.TopSpeed), s.Value(ModVehicleValue.LiftSpeed));
                var angles = rb.rotation.eulerAngles; var push = s.Pushes;
                var set = c.Pass.Fly(t, s.Value(ModVehicleValue.TurnRate), Mathf.Clamp(s.Input.Throttle, -1f, 1f), CameraHeading.Wrap(s.Input.Pitch), s.Input.Yaw,
                    c.Ground.LandHeight, c.Ground.LandFlat, s.Speed, CameraHeading.Wrap(angles.x), angles.y, Physics.gravity.y, push.x, push.y, push.z, Time.fixedDeltaTime);
                s.Speed = set.Speed;
                s.PushesUsed = push;
                s.AddTorque(HawkMathUtils.ComputeTorque(rb, Quaternion.Euler(set.Pitch, set.Yaw, set.Bank), set.Quick * 2f, 2f));
                s.SetVelocity(new Vector3(set.Vx, set.Vy, set.Vz));
            }
            catch (Exception e) { Block(c, e); throw; }      // the toolkit then gives the plane back to the game in this same step
        }

        private static void Block(Craft c, Exception e)
        {
            if (c != null) { c.Blocked = true; c.Pass.Mode = FlightMode.None; c.Pass.Stop(); }
            Plugin.Error("a plane flies as in the normal game from here on: " + e);
        }
    }
}
