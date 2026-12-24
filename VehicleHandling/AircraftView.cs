using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>The camera of planes and helicopters flown with their own controls. It only sets the game camera's two angles; distance, walls and
    /// smoothing stay the game's. Steering with the view leaves the game's camera untouched.</summary>
    internal static class AircraftView
    {
        private const float LagTimes = 1.5f, Looked = 0.05f, ShakeEvery = 0.25f;

        private sealed class State { public readonly AircraftCamera Camera = new AircraftCamera(); public int Frame = -2; public Vector3 Position; public float Shaken; public PlayerVehicle Vehicle; public int Held = -2; }

        private static readonly ConditionalWeakTable<CameraFocusVehicle, State> States = new ConditionalWeakTable<CameraFocusVehicle, State>();
        private static AccessTools.FieldRef<CameraFocusVehicle, Vector3> _eulers;
        private static bool _noSideViews;
        public static bool Failed { get; private set; }

        public static void Install(PatchGroup g)
        {
            Craft.FindFields();
            _eulers = AccessTools.FieldRefAccess<CameraFocusVehicle, Vector3>("rotationEulers");
            // first, so its caller is compiled again afterwards and can't keep an inlined copy
            g.Harmony.Patch(g.Method(typeof(GameplayCamera), "GetButton", typeof(int)), postfix: new HarmonyMethod(typeof(AircraftView), nameof(AfterGetButton)));
            g.Harmony.Patch(g.Method(typeof(CameraFocusVehicle), "UpdateCamera", typeof(GameplayCamera)),
                prefix: new HarmonyMethod(typeof(AircraftView), nameof(Before)), finalizer: new HarmonyMethod(typeof(AircraftView), nameof(After)));
        }

        // LB and RB slide a helicopter, so they show no side view there. True only while UpdateCamera of such a helicopter's camera runs.
        private static void AfterGetButton(ref bool __result) { if (_noSideViews) __result = false; }

        private static void Before(CameraFocusVehicle __instance, GameplayCamera __0)
        {
            if (Failed) return;
            try
            {
                var c = Craft.Of(__instance);
                if (c == null || !c.Own) return;
                bool plane = c.Plane;
                var driver = plane ? c.PlaneInput.GetDriverController() : c.HelicopterInput.GetDriverController();
                if (!driver || !driver.IsLocal() || driver.GetGameplayCamera() != __0) return;       // a passenger keeps the game's camera

                var s = States.GetOrCreateValue(__instance);
                if (!s.Vehicle) s.Vehicle = c.Root.GetComponent<PlayerVehicle>();
                // Something else has the craft: another mod says it holds it, or its controls are switched off (a tornado). It tumbles, so only the player
                // turns the view until that ends. Both are asked: not every mod says so, and on a guest's PC only the controls tell.
                if (Claims.On(c.Body) || !s.Vehicle.IsVehicleEnabled()) { s.Held = Time.frameCount; return; }
                float dt = Time.deltaTime;
                if (s.Frame < Time.frameCount - 1 || (c.Root.position - s.Position).magnitude > 5f + 300f * dt) s.Camera.Reset();
                s.Frame = Time.frameCount; s.Position = c.Root.position;

                float x = __0.GetAxisDeltaX() * 5f, y = __0.GetAxisDeltaY() * 5f;
                bool side = plane && (__0.GetButton("VehicleLookLeft") || __0.GetButton("VehicleLookRight"));
                var v = c.Velocity; float speed = v.magnitude;
                float climb = speed > 3f ? Mathf.Asin(Mathf.Clamp(v.y / speed, -1f, 1f)) * Mathf.Rad2Deg : 0f;
                ref var angles = ref _eulers(__instance);
                float yaw = angles.y, pitch = angles.x;
                if (s.Held == Time.frameCount - 1) s.Camera.Take(yaw, pitch, plane);
                s.Camera.Step(ref yaw, ref pitch, c.Root.eulerAngles.y, climb, speed, c.Ground.Height, v.y, plane, Mathf.Abs(x) > Looked || Mathf.Abs(y) > Looked, side,
                    CameraHeading.SmoothTime(Settings.CameraLag.Value) * LagTimes, dt);
                angles.y = yaw; angles.x = pitch;
                _noSideViews = !plane;
                if (plane) Shake(c, s, __0);
            }
            catch (Exception e) { Failed = true; _noSideViews = false; Plugin.Error("aircraft camera: the game's own from here on: " + e); }
        }

        private static void After() => _noSideViews = false;

        private static void Shake(Craft c, State s, GameplayCamera camera)
        {
            if (!AircraftSettings.StallShake.Value || Time.time - s.Shaken < ShakeEvery) return;
            float slow = Bottom.StallWarning(c.Ground.LandHeight, c.InWater, c.Plane.GetCurrentSpeed(), c.LiftSpeed(), c.Velocity.magnitude);
            if (slow <= 0f) return;
            s.Shaken = Time.time;
            camera.Shake(new CameraShakeSettings { duration = ShakeEvery, pow = 0.03f + 0.05f * slow, buildUpTime = 0f });
        }
    }
}
