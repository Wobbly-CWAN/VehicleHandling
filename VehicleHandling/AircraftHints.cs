using System.Collections.Generic;
using BepInEx.Configuration;
using ModdingToolkit;
using Rewired;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>The new keys in the game's own hint list, for the first three flights with own controls.</summary>
    internal static class AircraftHints
    {
        private sealed class Shown { public Craft Craft; public PlayerController Driver; public bool Pad, Stale; public Controller Source; public string[] Actions = new string[0]; }

        private static readonly List<Shown> All = new List<Shown>();

        /// <summary>At every input read of a craft flown with own controls.</summary>
        public static void Show(Craft c, PlayerController driver, Player player)
        {
            Shown s = null;
            foreach (var x in All) if (x.Craft == c) { s = x; break; }
            var last = player.controllers.GetLastActiveController();
            // Nothing touched yet, or the pad just dropped out: the game has no picture for any line then and shows its placeholder, a D-pad pointing down.
            // So no new lines until a device is known; then ours go in again, which makes the game sort its own lines anew too.
            if (last == null) { if (s != null) s.Stale = true; return; }
            var source = last.type == ControllerType.Joystick ? last : null;
            if (s == null || s.Driver != driver || s.Stale || s.Source != source) Change(s, c, driver, source);
        }

        private static void Change(Shown s, Craft c, PlayerController driver, Controller source)
        {
            bool pad = source != null;
            if (s != null) { s.Stale = false; s.Source = source; }
            ModSafe.Run(Plugin.Instance, "aircraft hints", () =>
            {
                if (s != null && s.Driver != driver) { Remove(s); All.Remove(s); s = null; }
                if (s == null)
                {
                    ConfigEntry<int> left = c.Plane ? AircraftSettings.PlaneHints : AircraftSettings.HelicopterHints;
                    s = new Shown { Craft = c, Driver = driver, Source = source };
                    All.Add(s);                 // also with none left, so this is asked once per flight
                    s.Pad = pad;
                    if (left.Value <= 0) return;
                    left.Value--;
                    s.Actions = null;
                }
                else if (s.Actions.Length == 0) { s.Pad = pad; return; }
                Remove(s);
                s.Pad = pad;
                Add(s, driver);
            });
        }

        // Of two lines with the same picture the game drops the one with the higher number, and a dropped line's button is dead. Ours have no button, so they go
        // first: a jet's gear and a helicopter's door keep working on pads whose D-pad gets the picture of the left stick.
        private const int Behind = 10;

        private static void Add(Shown s, PlayerController driver)
        {
            var hint = driver.GetPlayerControllerInputHint();
            s.Actions = new string[0];
            if (!hint) return;
            // The list has five places and drops a line whose picture is already there, so each picture gets one line: at most three of ours, beside the game's own (helicopter up and down, a jet's gear).
            var player = driver.GetPlayerControllerInputManager().GetRewiredPlayer();
            string[] actions, texts;
            if (s.Pad)
            {
                // The text names the control: for a pad the game has no pictures of (a PS3 or Switch pad) it shows an Xbox one, often of another button.
                string x = Key(player, "SteerAxis", null), y = Key(player, "Vertical", null);
                actions = !s.Craft.Plane ? new[] { "SteerAxis", "VehicleLookLeft" } : HintText.SameStick(x, y) ? new[] { "SteerAxis" } : new[] { "SteerAxis", "Vertical" };
                texts = s.Craft.Plane ? HintText.Plane(x, y) : new[] { HintText.Named(x, "turn", "Turn"), Keys(player, "VehicleLookLeft", null, "VehicleLookRight", null, " / ", "slide", "Slide") };
            }
            else
            {
                string turn = Keys(player, "SteerAxis", Pole.Negative, "SteerAxis", Pole.Positive, " / ", "turn", "Turn");
                string shift = Key(player, "VehicleBoost", null);
                actions = s.Craft.Plane ? new[] { "SteerAxis:N", "VehicleHeight:P", "VehicleHeight:N" } : new[] { "SteerAxis:N", "VehicleBoost" };
                texts = s.Craft.Plane ? new[] { turn, "Climb", "Descend" }
                    : new[] { turn, shift == null || turn == "Turn" ? "Hold: slide" : shift + " + " + Keys(player, "SteerAxis", Pole.Negative, "SteerAxis", Pole.Positive, " / ", "slide", "slide") };
            }
            for (int i = 0; i < actions.Length; i++) hint.AddHint(Handle(s.Craft), actions[i], texts[i], null, Behind);
            s.Actions = actions;
        }

        /// <summary>"A / D: turn", with the names of the keys the player has set.</summary>
        private static string Keys(Player player, string first, Pole? firstWay, string second, Pole? secondWay, string between, string what, string without)
        {
            string a = Key(player, first, firstWay), b = Key(player, second, secondWay);
            return a == null || b == null ? without : a + between + b + ": " + what;
        }

        private static string Key(Player player, string action, Pole? way)
        {
            var last = player.controllers.GetLastActiveController();
            var from = last != null && last.type == ControllerType.Joystick ? last : player.controllers.GetController(ControllerType.Keyboard, 0);
            var map = from == null ? null : InputGlyphs.GetActionElementMap(player, from, ReInput.mapping.GetActionId(action), way);
            string name = map?.elementIdentifierName;
            if (string.IsNullOrEmpty(name)) return null;
            switch (name)
            {
                case "Left Shoulder": case "Left Bumper": return "LB";
                case "Right Shoulder": case "Right Bumper": return "RB";
                case "Left Shift": case "Right Shift": return "Shift";
                default: return name;
            }
        }

        // The game casts every handle to UnityEngine.Object each frame, so it has to be one. Not the movement: helicopters use that for their own hints.
        private static Component Handle(Craft c) => c.Plane ? (Component)c.PlaneInput : c.HelicopterInput;

        private static void Remove(Shown s)
        {
            if (s.Actions == null || s.Actions.Length == 0 || !s.Driver) return;
            var hint = s.Driver.GetPlayerControllerInputHint();
            var handle = Handle(s.Craft);
            if (hint && handle) foreach (var a in s.Actions) hint.RemoveHint(handle, a);
        }

        /// <summary>Every frame: takes them away when the pilot leaves or own controls go off.</summary>
        public static void Tick()
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var s = All[i]; var c = s.Craft;
                var driver = c.PlaneInput ? c.PlaneInput.GetDriverController() : c.HelicopterInput ? c.HelicopterInput.GetDriverController() : null;
                if (driver && driver == s.Driver && c.Own) continue;
                All.RemoveAt(i);
                ModSafe.Run(Plugin.Instance, "aircraft hints", () => Remove(s));
            }
        }

        public static void Clear() => All.Clear();
    }
}
