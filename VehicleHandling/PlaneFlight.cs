using System;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>Planes on the host. The game's method keeps running; in the air its speed, lift and torque are switched off for the call and ours follow.
    /// Every value goes back right after the call, so there is nothing to restore when the mod is switched off or the pilot leaves.</summary>
    internal static class PlaneFlight
    {
        private const float NoLift = 1e6f, OffGroundFor = 0.5f, SittingHeight = 1.5f;

        internal struct Call { public Craft Craft; public bool Fly, Rest; public float Before, Lift, Top, Acceleration, Turn, Throttle, Yaw, Pitch; public FlightTuning Tuning; }

        public static void Install(PatchGroup g)
        {
            Craft.FindFields();
            g.Harmony.Patch(g.Method(typeof(PlayerPlaneMovement), "SimulateVehicleInput", typeof(PlaneInput)),
                prefix: new HarmonyMethod(typeof(PlaneFlight), nameof(Before)), postfix: new HarmonyMethod(typeof(PlaneFlight), nameof(After)),
                finalizer: new HarmonyMethod(typeof(PlaneFlight), nameof(GiveBack)));
        }

        private static void Before(PlayerPlaneMovement __instance, ref PlaneInput __0, out Call __state)
        {
            __state = default;
            Craft c = null;
            try
            {
                c = Craft.Of(__instance);
                if (c == null || c.Blocked) return;
                if (!Settings.Enabled.Value || !AircraftSettings.Flight.Value || !c.NormalGravity()) { c.Flying = false; return; }
                Prepare(__instance, c, ref __0, ref __state);
            }
            catch (Exception e) { Block(c, e); }
        }

        private static void Prepare(PlayerPlaneMovement m, Craft c, ref PlaneInput input, ref Call call)
        {
            var rb = c.Body;
            if (rb.isKinematic || m.IsLockedMovement()) { c.Flying = false; return; }
            float dt = Time.fixedDeltaTime, throttle = Mathf.Clamp(input.acceleration, -1f, 1f);
            if (Time.time - c.LastStep > 0.5f) { c.Flying = false; c.OffGround = 0f; c.Resting.Reset(); }      // just boarded
            c.LastStep = Time.time;
            // moved or given another speed from outside (teleport, respawn): start again from what the plane has now
            var at = rb.position; float now = Craft.Speed(m);
            if (c.Flying && ((at - c.FlownAt).magnitude > 5f + 2f * Mathf.Abs(now) * dt || Mathf.Abs(now - c.Flight.Speed) > 1f)) { c.Flying = false; c.Ground.Forget(); }
            c.FlownAt = at;

            float lift = Craft.Lift(m), top = Craft.Top(m), acceleration = Craft.Acceleration(m), turn = Craft.Turn(m), speed = Craft.Speed(m);
            var t = FlightTuning.Of(AircraftSettings.Feel.Value, acceleration, top, c.GearDownTop, lift, AircraftSettings.ClimbEffect.Value,
                AircraftSettings.Stall.Value, AircraftSettings.LandingHelp.Value);
            bool onGround = c.OnGround(), inWater = c.InWater;
            c.LookBelow(onGround);
            var angles = rb.rotation.eulerAngles;

            call = new Call { Craft = c, Lift = lift, Top = top, Acceleration = acceleration, Turn = turn, Throttle = throttle, Tuning = t, Yaw = input.yRotationAngle };
            if (onGround || inWater)
            {
                // The game's own rules. Lift comes with power only, so a landed plane stays down.
                c.Flying = false; c.OffGround = 0f; c.FromWater = inWater; c.Resting.Reset();
                Craft.Lift(m) = throttle > 0f ? t.LiftSpeed : NoLift;
                if (throttle > 0f && speed >= t.LiftSpeed) input.xRotationAngle = Mathf.Min(CameraHeading.Wrap(input.xRotationAngle), -FlightTuning.TakeOffNose);
                return;
            }
            var v = rb.velocity; var f = c.Flight; bool rested = c.Resting.On;
            c.Resting.Step(c.Flying, v.magnitude, new Vector3(f.Vx, f.Vy, f.Vz).magnitude, v.y, speed, t.LiftSpeed, dt);
            if (c.Resting.On) c.Flying = false;
            if (!c.Flying)
            {
                c.OffGround += dt;
                if (speed < t.LiftSpeed)
                {
                    if (c.OffGround < OffGroundFor) return;      // a bump while taxiing
                    if (c.Resting.On || c.Ground.Height < SittingHeight) { call.Rest = true; call.Before = speed; return; }      // standing on something the ground check misses, another vehicle for one
                }
                c.Flight.Start(speed, v.x, v.y, v.z, CameraHeading.Wrap(angles.x), angles.y, t.TopSpeed, c.Ground.Height < 5f || c.FromWater || rested);
                c.Flying = true; c.FromWater = false;
            }
            call.Fly = true;
            call.Pitch = c.Flight.NoseTarget(t, CameraHeading.Wrap(input.xRotationAngle), throttle, c.Ground.LandHeight, c.Ground.LandFlat);
            Craft.Speed(m) = c.Flight.Speed;
            Craft.Acceleration(m) = 0f; Craft.Turn(m) = 0f; Craft.Lift(m) = -NoLift; Craft.Top(m) = NoLift;
        }

        private static void After(PlayerPlaneMovement __instance, Call __state)
        {
            if (__state.Rest)
            {
                ref float speed = ref Craft.Speed(__instance);
                speed = Resting.Speed(speed, __state.Before, __state.Throttle, __state.Acceleration, __state.Top, Time.fixedDeltaTime);
                return;
            }
            if (!__state.Fly) return;
            try
            {
                var c = __state.Craft; var rb = c.Body; var f = c.Flight; var t = __state.Tuning;
                f.Speed = Mathf.Max(0f, Craft.Speed(__instance));       // the game takes speed off a plane that is stuck
                var angles = rb.rotation.eulerAngles;
                f.Step(t, __state.Throttle, CameraHeading.Wrap(angles.x), angles.y, Time.fixedDeltaTime);
                Craft.Speed(__instance) = f.Speed;

                float quick = __state.Turn * Flight.Firm(f.Speed, t);
                float bank = Flight.Bank(CameraHeading.Wrap(__state.Yaw - angles.y), f.Speed, quick);
                rb.AddTorque(HawkMathUtils.ComputeTorque(rb, Quaternion.Euler(__state.Pitch, __state.Yaw, bank), quick * 2f, 2f));
                // The physics step adds one step of gravity to whatever is set here.
                rb.velocity = new Vector3(f.Vx, f.Vy - Physics.gravity.y * Time.fixedDeltaTime, f.Vz);
            }
            catch (Exception e) { Block(__state.Craft, e); }
        }

        // A finalizer: the plane gets its own values back even if something throws. It leaves that exception alone.
        private static void GiveBack(PlayerPlaneMovement __instance, Call __state)
        {
            if (__state.Craft == null) return;
            Craft.Lift(__instance) = __state.Lift; Craft.Top(__instance) = __state.Top;
            Craft.Acceleration(__instance) = __state.Acceleration; Craft.Turn(__instance) = __state.Turn;
        }

        private static void Block(Craft c, Exception e)
        {
            if (c != null) { c.Blocked = true; c.Flying = false; }
            Plugin.Error("a plane flies as in the normal game from here on: " + e);
        }
    }
}
