using System;
using System.Collections.Generic;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>
    /// A less stiff camera behind the cars the mod handles: only the heading trails, the game does the rest (distance, walls, side
    /// views, looking around). Local to each player's screen, and it never writes to the car. Runs every frame per player:
    /// no allocations after a camera's first frame.
    /// </summary>
    internal static class VehicleCamera
    {
        private const float FollowAfterMoving = 1f, FollowAfterLooking = 2f, Looked = 0.05f;      // the game's own (CameraFocusVehicle)
        private const float LookSpeed = 5f;                                                        // its default rotationSpeed

        private static AccessTools.FieldRef<CameraFocusVehicle, Vector3> _eulers;
        private static AccessTools.FieldRef<CameraFocusVehicle, bool> _lock;
        private static AccessTools.FieldRef<CameraFocusVehicle, float> _moved, _looked;

        private sealed class State
        {
            public PlayerVehicleRoad Road;      // null: not a car of ours
            public Rigidbody Body;
            public readonly CameraHeading Heading = new CameraHeading();
            public int Frame = -1;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Written;
            public float Smooth = 1f;           // share of the lag time
        }

        private static readonly Dictionary<CameraFocusVehicle, State> States = new Dictionary<CameraFocusVehicle, State>();
        private static bool _failed;

        public static void Install(PatchGroup g)
        {
            _eulers = AccessTools.FieldRefAccess<CameraFocusVehicle, Vector3>("rotationEulers");
            _lock = AccessTools.FieldRefAccess<CameraFocusVehicle, bool>("bCameraLockSystem");
            _moved = AccessTools.FieldRefAccess<CameraFocusVehicle, float>("timeSinceMoved");
            _looked = AccessTools.FieldRefAccess<CameraFocusVehicle, float>("timeSinceMouseDeltaMoved");
            g.Harmony.Patch(g.Method(typeof(CameraFocusVehicle), "UpdateCamera", typeof(GameplayCamera)),
                prefix: new HarmonyMethod(typeof(VehicleCamera), nameof(Before)),
                finalizer: new HarmonyMethod(typeof(VehicleCamera), nameof(After)));
        }

        public static void Clear() => States.Clear();

        // __state: the game's own centring was switched off for this call
        private static void Before(CameraFocusVehicle __instance, GameplayCamera __0, out bool __state)
        {
            __state = false;
            if (_failed) return;
            try
            {
                float lag = Settings.CameraLag.Value;
                if (lag <= 0f || !_lock(__instance)) return;
                if (!Follow(__instance, __0, CameraHeading.SmoothTime(lag))) return;
                _lock(__instance) = false;
                __state = true;
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Error("camera: off until the game restarts, the game's own camera stays: " + e);
            }
        }

        // A finalizer, so the switch comes back even if the game's own code throws. It leaves that exception alone.
        private static void After(CameraFocusVehicle __instance, bool __state)
        {
            if (__state) _lock(__instance) = true;
        }

        /// <summary>Moves the heading for this frame. False: the game does it, or nobody.</summary>
        private static bool Follow(CameraFocusVehicle focus, GameplayCamera camera, float smoothTime)
        {
            if (!States.TryGetValue(focus, out var s)) States.Add(focus, s = Make(focus));
            if (!s.Road || !s.Body || !s.Road.GetDriverPlayerController()) return false;

            var t = focus.transform;
            var position = t.position; var rotation = t.rotation;
            float now = Time.time, dt = Time.deltaTime, target = rotation.eulerAngles.y;
            bool running = s.Frame == Time.frameCount - 1;       // else: just entered, or the lag was off
            bool jumped = running && ((position - s.Position).magnitude > 5f + 2f * s.Body.velocity.magnitude * dt
                || Quaternion.Angle(rotation, s.Rotation) > 30f + 360f * dt);
            s.Frame = Time.frameCount; s.Position = position; s.Rotation = rotation;
            if (dt <= 0f) return false;

            ref var eulers = ref _eulers(focus);
            if (!running) { s.Heading.Reset(); s.Written = eulers.y; }
            if (jumped)      // teleport or respawn
            {
                s.Heading.Reset();
                eulers.y = s.Written = target;
                return true;
            }
            // The game notices looking one way only; with the lag, its centring would fight the player the other way.
            if (Mathf.Abs(camera.GetAxisDeltaX() * LookSpeed) > Looked || Mathf.Abs(camera.GetAxisDeltaY() * LookSpeed) > Looked) _looked(focus) = now;
            if (now - _moved(focus) < FollowAfterMoving || now - _looked(focus) < FollowAfterLooking)
            {
                s.Heading.Reset();
                s.Written = eulers.y;
                return false;
            }
            if (Mathf.Abs(CameraHeading.Wrap(eulers.y - s.Written)) > 0.1f) s.Heading.Stop();     // a side view, or something else set it
            eulers.y = s.Written = s.Heading.Step(eulers.y, target, smoothTime * s.Smooth, dt);
            return true;
        }

        private static State Make(CameraFocusVehicle focus)
        {
            var s = new State();
            var move = focus.GetComponentInParent<PlayerVehicleRoadMovement>();
            if (!move || Scope.Check(move) != null) return s;
            if (move.GetComponentInChildren<PlayerVehicleWrecklingBallInput>(true)) return s;      // the camera aims it
            s.Smooth = Scope.KindOf(move) == VehicleKind.Bike ? 0.6f : 1f;      // bikes turn fast
            s.Road = move.GetPlayerVehicleRoad();
            s.Body = move.GetComponent<Rigidbody>();
            return s;
        }
    }
}
