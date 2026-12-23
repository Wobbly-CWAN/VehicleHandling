using BepInEx.Configuration;
using ModdingToolkit;

namespace VehicleHandling
{
    internal enum SteerWith { OwnControls, View }

    /// <summary>Planes and helicopters: their own config sections and rows. The host's values decide the flight, the pilot's the steering and camera.</summary>
    internal static class AircraftSettings
    {
        public const int PlanesGroup = 6, HelicoptersGroup = 7;      // places in HandlingPage.Groups

        public static ConfigEntry<bool> Flight, Invert, LandingHelp, StallShake;
        public static ConfigEntry<FlightFeel> Feel;
        public static ConfigEntry<StallKind> Stall;
        public static ConfigEntry<SteerWith> PlaneSteering, HelicopterSteering;
        public static ConfigEntry<int> PlaneHints, HelicopterHints;      // not reset: they say how often the hints were shown
        public static ConfigEntry<float> PlaneTurn, HelicopterTurn, ClimbEffect;

        private static readonly FlightFeel[] Feels = { FlightFeel.Light, FlightFeel.Middle, FlightFeel.Heavy };
        private static readonly StallKind[] Stalls = { StallKind.Gentle, StallKind.Never };
        private static readonly SteerWith[] Ways = { SteerWith.OwnControls, SteerWith.View };

        public static void Init(ConfigFile c)
        {
            ConfigEntry<float> Range(string s, string k, float v, float lo, float hi, string text) => c.Bind(s, k, v, new ConfigDescription(text, new AcceptableValueRange<float>(lo, hi)));
            Flight = c.Bind("Planes", "Flight", true, "Planes slow down in a climb, speed up in a dive and sink gently when slow. The host decides");
            Feel = c.Bind("Planes", "Feel", FlightFeel.Middle, "Light, Middle (shown as Medium) or Heavy. The host decides");
            PlaneSteering = c.Bind("Planes", "Steering", SteerWith.OwnControls, "OwnControls: A/D and E/Q, or the left stick; looking around doesn't steer. View: the plane follows the view, the game's own way");
            Invert = c.Bind("Planes", "InvertClimbStick", false, "Gamepad: pushing the stick forward climbs");
            PlaneTurn = Range("Planes", "TurnSpeed", 100f, 50f, 150f, "How quickly planes turn, percent");
            ClimbEffect = Range("Planes", "ClimbEffect", 100f, 0f, 150f, "How much climbing slows and diving speeds up a plane, percent. The host decides");
            Stall = c.Bind("Planes", "Stall", StallKind.Gentle, "Gentle: too slow sinks. Never: planes hold their height at any speed. The host decides");
            LandingHelp = c.Bind("Planes", "LandingHelp", false, "Eases the descent just above flat ground");
            StallShake = c.Bind("Planes", "StallShake", true, "The view shakes a little when a plane gets too slow");
            PlaneHints = c.Bind("Planes", "HintsLeft", 3, "For how many more flights the list of keys shows how to turn, climb and descend");
            HelicopterHints = c.Bind("Helicopters", "HintsLeft", 3, "For how many more flights the list of keys shows how to turn and slide");
            HelicopterSteering = c.Bind("Helicopters", "Steering", SteerWith.OwnControls, "OwnControls: A/D or the left stick turns, Shift + A/D or LB/RB slides. View: the helicopter follows the view, the game's own way");
            HelicopterTurn = Range("Helicopters", "TurnSpeed", 100f, 50f, 150f, "How quickly helicopters turn, percent");
        }

        /// <summary>Back to defaults, from Settings.ResetDefaults.</summary>
        public static void Reset()
        {
            foreach (var e in new ConfigEntryBase[] { Flight, Feel, PlaneSteering, Invert, PlaneTurn, ClimbEffect, Stall, LandingHelp, StallShake, HelicopterSteering, HelicopterTurn })
                e.BoxedValue = e.DefaultValue;
        }

        public static void Rows(SettingsPage page, int group)
        {
            if (group == HelicoptersGroup)
            {
                page.Choice("Steering", HelicopterSteering, Ways, Text);
                page.Slider("Turn speed (%)", HelicopterTurn, 50f, 150f);
                return;
            }
            page.Toggle("Flight changes", Flight);
            page.Choice("Feel", Feel, Feels, f => f == FlightFeel.Middle ? "Medium" : f.ToString());
            page.Choice("Steering", PlaneSteering, Ways, Text);
            page.Toggle("Invert climb stick", Invert);
            page.Slider("Turn speed (%)", PlaneTurn, 50f, 150f);
            page.Slider("Climb and dive effect (%)", ClimbEffect, 0f, 150f);
            page.Choice("Stall", Stall, Stalls);
            page.Toggle("Landing help", LandingHelp);
            page.Toggle("Shake when too slow", StallShake);
        }

        private static string Text(SteerWith s) => s == SteerWith.View ? "With the view" : "Own controls";
    }
}
