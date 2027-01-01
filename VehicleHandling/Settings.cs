using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    internal static class Settings
    {
        /// <summary>The feel of a new install and of "back to defaults".</summary>
        public const Preset DefaultPreset = Preset.Middle;

        /// <summary>Bumped on every change, so a driven car recomputes its force points and springs.</summary>
        public static int Revision { get; private set; }

        public static ConfigEntry<bool> Enabled, HeavySprings, HoldAngle, TruckRide, SettingsTip;
        public const string Feature = "vehicle-handling";
        /// <summary>The mod changes cars and planes now: switched on, and no game mode keeps it off. Camera and aircraft steering ask Enabled alone.</summary>
        public static bool On => Enabled.Value && ModGameMode.Allows(Feature);
        public static ConfigEntry<Preset> PresetEntry;
        public static ConfigEntry<SlideMode> Mode;
        public static ConfigEntry<float> SteeringLimit, Strength, HandbrakeRearGrip, GripReturn, LeanDepth, BrakePeak, BrakeBuild, OverallGrip, FreeHoldAngle, CameraLag;
        private static readonly HandEdits Hand = new HandEdits();
        private static bool _writing;       // the mod itself is setting values

        private static readonly List<ConfigEntryBase> All = new List<ConfigEntryBase>();

        private static ConfigEntry<T> Bind<T>(ConfigFile c, string section, string key, T value, string text, AcceptableValueBase range = null)
        {
            var e = c.Bind(section, key, value, new ConfigDescription(text, range));
            All.Add(e);
            return e;
        }

        private static ConfigEntry<float> Range(ConfigFile c, string key, float value, float min, float max, string text) =>
            Bind(c, "Tuning", key, value, text, new AcceptableValueRange<float>(min, max));

        public static void Init(ConfigFile c)
        {
            var start = HandlingMath.Of(DefaultPreset);
            Enabled = Bind(c, "General", "Enabled", true, "Change how cars, planes and helicopters handle");
            PresetEntry = Bind(c, "General", "Preset", DefaultPreset, "Light, Middle (shown as Medium) or Heavy. Picking one sets lean depth, brake peak, brake build-up and the springs");
            SteeringLimit = Range(c, "SteeringLimit", 0.90f, 0.75f, 1.1f, "How much of the grip full steering may ask for");
            Strength = Range(c, "SlideControlStrength", 100f, 75f, 150f, "Slide control strength, percent");
            Mode = Bind(c, "Tuning", "SlideControlMode", SlideMode.Growth, "Growth: against a slide that grows. Handbrake: damping around the handbrake");
            HandbrakeRearGrip = Range(c, "HandbrakeRearGrip", 0.6f, 0.4f, 1.0f, "Rear grip with the handbrake on (front: 1.0)");
            GripReturn = Range(c, "GripReturn", 0.4f, 0f, 1f, "Seconds until grip is back after the handbrake");
            LeanDepth = Range(c, "LeanDepth", start.Depth, 0.10f, 0.40f, "How far below the centre of mass the tyres push, metres");
            BrakePeak = Range(c, "BrakePeak", start.BrakePeak, 20f, 38f, "Hardest braking, m/s2");
            BrakeBuild = Range(c, "BrakeBuildUp", start.BrakeBuild, 0f, 0.6f, "Seconds until the brake is at full strength");
            OverallGrip = Range(c, "OverallGrip", 2.0f, 1.6f, 2.0f, "Scales every car's own tyre stiffness by this / 2");
            HeavySprings = Bind(c, "Tuning", "HeavySprings", start.HeavySprings, "Softer springs where the car has the travel for them (set by the preset)");
            HoldAngle = Bind(c, "Tuning", "HoldAngle", true, "Push a slide back past 35 degrees (20 in Handbrake mode)");
            FreeHoldAngle = Range(c, "FreeHoldAngle", 10f, 8f, 35f, "Without the handbrake, a slide is pushed back past this many degrees (35: only as with the handbrake)");
            TruckRide = Bind(c, "Tuning", "TruckRide", true, "The delivery truck stands a little higher, off its bump stops");
            CameraLag = Bind(c, "Camera", "Lag", 50f, "How far the camera's heading trails behind a turning car, percent. 0: the game's own camera", new AcceptableValueRange<float>(0f, 100f));
            SettingsTip = c.Bind("General", "SettingsTip", true, "Say once, at the first drive, where the settings are. Switches itself off");
            PresetEntry.SettingChanged += (_, __) => WritePreset();
            foreach (var e in new[] { LeanDepth, BrakePeak, BrakeBuild })
            {
                string key = e.Definition.Key;
                e.SettingChanged += (_, __) => { if (!_writing) Hand.Mark(key, Time.frameCount); };
            }
            c.SettingChanged += (_, change) => { if (change.ChangedSetting != CameraLag && change.ChangedSetting != SettingsTip) Revision++; };      // the camera never touches a car
        }

        private static void WritePreset()
        {
            var p = HandlingMath.Of(PresetEntry.Value);
            bool was = _writing;
            _writing = true;
            try
            {
                Write(LeanDepth, p.Depth);
                Write(BrakePeak, p.BrakePeak);
                Write(BrakeBuild, p.BrakeBuild);
                HeavySprings.Value = p.HeavySprings;
            }
            finally { _writing = was; }
            Revision++;
        }

        private static void Write(ConfigEntry<float> e, float value)
        {
            if (!Hand.Keeps(e.Definition.Key, Time.frameCount)) e.Value = value;
        }

        public static void Bump() => Revision++;

        /// <summary>The values of every vehicle whose class has none of its own.</summary>
        public static TuningValues Global() => new TuningValues
        {
            Feel = PresetEntry.Value, HeavySprings = HeavySprings.Value,
            LeanDepth = LeanDepth.Value, BrakePeak = BrakePeak.Value, BrakeBuildUp = BrakeBuild.Value,
            SteeringLimit = SteeringLimit.Value, OverallGrip = OverallGrip.Value, HandbrakeRearGrip = HandbrakeRearGrip.Value,
            GripReturn = GripReturn.Value, SlideControlMode = (float)(int)Mode.Value, SlideControlStrength = Strength.Value,
        };

        /// <summary>A feel as players read it. The config and class files keep the name Middle.</summary>
        public static string Text(Preset p) => p == Preset.Middle ? "Medium" : p.ToString();

        private static string Name(TuningValues v)
        {
            var p = HandlingMath.Of(v.Feel);
            bool changed = Math.Abs(v.LeanDepth - p.Depth) > 1e-3f || Math.Abs(v.BrakePeak - p.BrakePeak) > 1e-3f || Math.Abs(v.BrakeBuildUp - p.BrakeBuild) > 1e-3f;
            return Text(v.Feel) + (changed ? " *" : "");
        }

        public static string PresetName() => Name(Global());

        /// <summary>The feel in force for a class.</summary>
        public static string PresetName(VehicleClass c) => Name(ClassSettings.Resolve(c));

        /// <summary>Picks a preset and writes its values, also when it is the current one.</summary>
        public static void SetPreset(Preset p)
        {
            if (PresetEntry.Value != p) PresetEntry.Value = p;    // its change writes the values
            else WritePreset();
        }

        public static void ResetDefaults()
        {
            Hand.Clear();
            ClassSettings.Clear();
            _writing = true;
            try
            {
                foreach (var e in All) if (e != PresetEntry) e.BoxedValue = e.DefaultValue;
                AircraftSettings.Reset();
                SetPreset(DefaultPreset);
            }
            finally { _writing = false; }
        }
    }
}
