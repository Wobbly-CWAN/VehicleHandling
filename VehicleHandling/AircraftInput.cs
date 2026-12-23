using System;
using HarmonyLib;
using ModdingToolkit;
using Rewired;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>The pilot's own PC: stick and keys instead of the view. Sends the same message as the game, so it works on any host.</summary>
    internal static class AircraftInput
    {
        private delegate void Send<TComponent, TInput>(TComponent c, TInput input, bool always);
        private static Send<InputBufferMonoBehaviour<PlaneInput>, PlaneInput> _sendPlane;
        private static Send<InputBufferMonoBehaviour<HelicopterInput>, HelicopterInput> _sendHelicopter;
        private static bool _planeActions, _helicopterActions;      // looked up
        private static int _throttle, _steer, _height, _vertical, _shift, _left, _right;
        private static readonly System.Collections.Generic.List<Craft> Flown = new System.Collections.Generic.List<Craft>();      // planes steered from here, for Tick
        public static bool PlanesFailed { get; private set; }
        public static bool HelicoptersFailed { get; private set; }

        public static void InstallPlanes(PatchGroup g)
        {
            Craft.FindFields();
            _sendPlane = Sender<PlaneInput>();
            g.Harmony.Patch(g.Method(typeof(PlayerPlaneInput), "HandleInput"), prefix: new HarmonyMethod(typeof(AircraftInput), nameof(BeforePlane)));
        }

        public static void InstallHelicopters(PatchGroup g)
        {
            Craft.FindFields();
            _sendHelicopter = Sender<HelicopterInput>();
            g.Harmony.Patch(g.Method(typeof(PlayerHelicopterInput), "HandleInput"), prefix: new HarmonyMethod(typeof(AircraftInput), nameof(BeforeHelicopter)));
        }

        private static Send<InputBufferMonoBehaviour<T>, T> Sender<T>() where T : struct, IInput =>
            (Send<InputBufferMonoBehaviour<T>, T>)Delegate.CreateDelegate(typeof(Send<InputBufferMonoBehaviour<T>, T>),
                AccessTools.DeclaredMethod(typeof(InputBufferMonoBehaviour<T>), "EnqueueInput", new[] { typeof(T), typeof(bool) }));

        /// <summary>The game's input actions, at the first use in each world: Rewired starts after the plugins, so there is nothing to ask at load.
        /// False: Rewired isn't running, ask again next time. Throws if the game lacks an action.</summary>
        internal static bool FindActions(bool plane)
        {
            if (plane ? _planeActions : _helicopterActions) return true;
            if (!ReInput.isReady) return false;
            _steer = Action("SteerAxis"); _height = Action("VehicleHeight"); _vertical = Action("Vertical");
            if (plane) { _throttle = Action("Acceleration"); _planeActions = true; return true; }
            _shift = Action("VehicleBoost"); _left = Action("VehicleLookLeft"); _right = Action("VehicleLookRight");
            return _helicopterActions = true;
        }

        private static int Action(string name)
        {
            int id = ReInput.mapping.GetActionId(name);
            return id >= 0 ? id : throw new MissingMemberException("the game has no input action " + name);
        }

        /// <summary>An action's value from the keyboard only, or from a gamepad only: E/Q shares its action with the triggers, W/S one with the stick.</summary>
        private static float From(Player p, int action, bool pad) => p.IsCurrentInputSource(action, ControllerType.Joystick) == pad ? p.GetAxis(action) : 0f;

        private static Player PlayerOf(PlayerController driver)
        {
            if (!driver || !driver.IsLocal() || !driver.GetPlayerCharacter()) return null;
            var manager = driver.GetPlayerControllerInputManager();
            return manager ? manager.GetRewiredPlayer() : null;
        }

        private static bool BeforePlane(PlayerPlaneInput __instance)
        {
            if (PlanesFailed) return true;
            try
            {
                var c = Craft.Of(__instance);
                if (c == null || !FindActions(true)) return true;
                var player = __instance.IsNetworkReady() ? PlayerOf(__instance.GetDriverController()) : null;
                if (player == null) return true;
                float dt = c.Tick();
                if (!c.Own) return true;
                float stick = From(player, _vertical, true);
                float climb = From(player, _height, false) + (AircraftSettings.Invert.Value ? stick : -stick);
                if (!Flown.Contains(c)) Flown.Add(c);
                AircraftHints.Show(c, __instance.GetDriverController(), player);
                Fly(c, dt, player.GetAxis(_steer), climb, player.GetAxis(_throttle), false);
                return false;
            }
            catch (Exception e) { PlanesFailed = true; Plugin.Error("plane steering: the game's own from here on: " + e); return true; }
        }

        /// <summary>Every frame: with a menu or the chat open the game sends nothing more, so a plane left in a climb would stay in it. This levels it.</summary>
        public static void Tick()
        {
            AircraftHints.Tick();
            for (int i = Flown.Count - 1; i >= 0; i--)
            {
                var c = Flown[i];
                try
                {
                    var driver = c.PlaneInput ? c.PlaneInput.GetDriverController() : null;
                    if (PlanesFailed || !driver || !driver.IsLocal()) { Flown.RemoveAt(i); continue; }
                    if (!c.Own || c.PlaneInput.IsControlsEnabled() || Time.time - c.Last < 1f / 45f) continue;
                    Fly(c, c.Tick(), 0f, 0f, 0f, true);
                }
                catch (Exception e) { PlanesFailed = true; Plugin.Error("plane steering: the game's own from here on: " + e); }
            }
        }

        private static void Fly(Craft c, float dt, float turn, float climb, float throttle, bool always)
        {
            bool onGround = c.OnGround();
            c.LookBelow(onGround);
            var a = c.Root.eulerAngles;
            var view = new PlaneView
            {
                Yaw = a.y, Pitch = CameraHeading.Wrap(a.x), Speed = Mathf.Abs(c.Plane.GetCurrentSpeed()), Vy = c.Velocity.y, Y = c.Root.position.y,
                TurnSetting = Craft.Turn(c.Plane), LiftSpeed = c.LiftSpeed(), Height = c.Ground.IsFlat ? c.Ground.Height : float.MaxValue, OnGround = onGround,
                LandHeight = c.Ground.LandFlat ? c.Ground.LandHeight : float.MaxValue, InWater = c.InWater,
            };
            c.PlaneSteer.Step(view, turn, climb, throttle, AircraftSettings.PlaneTurn.Value, AircraftSettings.LandingHelp.Value, dt);
            _sendPlane(c.PlaneInput, new PlaneInput { acceleration = throttle, xRotationAngle = c.PlaneSteer.OutPitch, yRotationAngle = c.PlaneSteer.OutYaw }, always);
        }

        private static bool BeforeHelicopter(PlayerHelicopterInput __instance)
        {
            if (HelicoptersFailed) return true;
            try
            {
                var c = Craft.Of(__instance);
                if (c == null || !FindActions(false)) return true;
                var driver = __instance.GetDriverController();
                var player = PlayerOf(driver);
                if (player == null || !(driver.GetCurrentCameraFocus() is CameraFocusVehicle)) return true;
                float dt = c.Tick();
                if (!c.Own) return true;
                AircraftHints.Show(c, driver, player);
                var m = c.Helicopter;
                float steer = player.GetAxis(_steer);
                bool shift = player.GetButton(_shift) && !player.IsCurrentInputSource(_shift, ControllerType.Joystick);
                float slide = (shift ? steer : 0f) + (player.GetButton(_right) ? 1f : 0f) - (player.GetButton(_left) ? 1f : 0f);
                c.LookBelow(false);
                var flat = c.Velocity; flat.y = 0f;
                c.HelicopterSteer.Step(c.Root.eulerAngles.y, flat.magnitude, m.GetCurrentPropellerSpeed() >= 1400f, shift ? 0f : steer, slide,
                    AircraftSettings.HelicopterTurn.Value, Craft.Easing(m), Craft.Frequency(m), dt);
                _sendHelicopter(__instance, new HelicopterInput
                {
                    acceleration = player.GetAxis(_vertical), heightInput = player.GetAxis(_height), sideInput = c.HelicopterSteer.OutSide,
                    xRotationAngle = 0f, yRotationAngle = c.HelicopterSteer.OutYaw,
                }, false);
                return false;
            }
            catch (Exception e) { HelicoptersFailed = true; Plugin.Error("helicopter steering: the game's own from here on: " + e); return true; }
        }

        public static void Clear() { _planeActions = _helicopterActions = false; Flown.Clear(); AircraftHints.Clear(); }
    }
}
