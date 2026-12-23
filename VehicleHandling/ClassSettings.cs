using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>The five classes' rows in the Mods window and the file behind them.</summary>
    internal static class ClassSettings
    {
        private static readonly ClassTuning Tuning = new ClassTuning();
        private static readonly ClassFeel[] Feels = { ClassFeel.AsAll, ClassFeel.Light, ClassFeel.Middle, ClassFeel.Heavy };
        private static readonly SlideMode[] SlideModes = { SlideMode.Growth, SlideMode.Handbrake, SlideMode.Off };

        // Rows need config entries. These live in memory only: default = the value the class follows, value = the one in force.
        private static ConfigFile _rows;
        private static readonly ConfigEntry<ClassFeel>[] FeelRows = new ConfigEntry<ClassFeel>[ClassTuning.Classes];
        private static readonly ConfigEntryBase[,] TuneRows = new ConfigEntryBase[ClassTuning.Classes, ClassTuning.Tunes];
        private static string _path;
        private static bool _saveFailed, _dirty;

        public static void Init()
        {
            _path = Path.Combine(Paths.ConfigPath, "cwan.vehiclehandling.classes.cfg");
            _rows = new ConfigFile(Path.Combine(Paths.ConfigPath, "cwan.vehiclehandling.rows.never-written"), false) { SaveOnConfigSet = false };
            try
            {
                if (!File.Exists(_path)) return;
                var ignored = Tuning.Load(File.ReadAllText(_path));
                if (ignored.Count > 0) Plugin.Warn("class settings, ignored: " + string.Join("; ", ignored));
            }
            catch (Exception e) { Plugin.Warn("class settings could not be read, every class follows the global values: " + e.Message); }
        }

        public static TuningValues Resolve(VehicleClass c) => Tuning.Resolve(c, Settings.Global());
        public static ClassFeel Feel(VehicleClass c) => Tuning.Feel(c);

        public static void Set(VehicleClass c, Tune t, float? value) { Tuning.Set(c, t, value, Time.frameCount); Changed(); }

        public static void Clear() { Tuning.Clear(); Changed(); }

        private static void Changed() { _dirty = true; Settings.Bump(); }

        /// <summary>Once a frame at most, so one Apply writes one file.</summary>
        public static void SaveIfChanged()
        {
            if (!_dirty) return;
            _dirty = false;
            try
            {
                string temp = _path + ".tmp";
                File.WriteAllText(temp, Tuning.Save());
                if (File.Exists(_path)) File.Replace(temp, _path, null); else File.Move(temp, _path);
            }
            catch (Exception e)
            {
                if (!_saveFailed) Plugin.Warn("class settings could not be saved, they hold until the game closes: " + e.Message);
                _saveFailed = true;
            }
        }

        // ------------------------------------------------------------------ rows

        /// <summary>An entry that lives in memory only, new each time.</summary>
        public static ConfigEntry<T> Fresh<T>(string section, string key, T value)
        {
            var at = new ConfigDefinition(section, key);
            _rows.Remove(at);
            return _rows.Bind(at, value);
        }

        public static void Rows(SettingsPage page, VehicleClass c)
        {
            if (c == VehicleClass.Bikes)
            {
                page.Choice("Feel", FeelRow(c), Feels, f => FeelText(c, f));
                Slider(page, "Hardest braking (m/s2)", c, Tune.BrakePeak);
                Slider(page, "Braking in turns (%)", c, Tune.TurnBraking);
                Slider(page, "Brake build-up (s)", c, Tune.BrakeBuildUp);
                Slider(page, "Lean in turns (deg)", c, Tune.LeanAngle);
                Slider(page, "Steering limit", c, Tune.SteeringLimit);
                Slider(page, "Tyre grip", c, Tune.OverallGrip);
                Slider(page, "Rear grip, handbrake on", c, Tune.HandbrakeRearGrip);
            }
            else if (c == VehicleClass.ThreeWheeler)
            {
                page.Choice("Feel", FeelRow(c), Feels, f => FeelText(c, f));
                Slider(page, "Tipping limit", c, Tune.TipLimit);
                Slider(page, "Hardest braking (m/s2)", c, Tune.BrakePeak);
                Slider(page, "Brake build-up (s)", c, Tune.BrakeBuildUp);
                Slider(page, "Tyre grip", c, Tune.OverallGrip);
                Slider(page, "Rear grip, handbrake on", c, Tune.HandbrakeRearGrip);
            }
            else
            {
                page.Choice("Feel", FeelRow(c), Feels, f => FeelText(c, f));
                Slider(page, "Lean in turns (m)", c, Tune.LeanDepth);
                Slider(page, "Hardest braking (m/s2)", c, Tune.BrakePeak);
                Slider(page, "Brake build-up (s)", c, Tune.BrakeBuildUp);
                Slider(page, "Steering limit", c, Tune.SteeringLimit);
                Slider(page, "Tyre grip", c, Tune.OverallGrip);
                Slider(page, "Rear grip, handbrake on", c, Tune.HandbrakeRearGrip);
            }
            Slider(page, "Grip return (s)", c, Tune.GripReturn);
            page.Choice(Label("Slide help", c, Tune.SlideControlMode), Row(c, Tune.SlideControlMode, v => (SlideMode)(int)v, m => (float)(int)m), SlideModes);
            Slider(page, "Slide help strength (%)", c, Tune.SlideControlStrength);
        }

        private static string FeelText(VehicleClass c, ClassFeel f)
        {
            bool changed = Tuning.Own(c, Tune.LeanDepth) != null || Tuning.Own(c, Tune.BrakePeak) != null || Tuning.Own(c, Tune.BrakeBuildUp) != null;
            string star = f == Tuning.Feel(c) && changed ? " *" : "";
            if (f != ClassFeel.AsAll) return Settings.Text((Preset)((int)f - 1)) + star;
            return star.Length > 0 ? "As all *" : "As all: " + Settings.Text(Settings.PresetEntry.Value);       // both would not fit
        }

        private static string Label(string title, VehicleClass c, Tune t) => Tuning.Own(c, t) != null ? title + " *" : title;

        private static void Slider(SettingsPage page, string title, VehicleClass c, Tune t) =>
            page.Slider(Label(title, c, t), Row(c, t, v => v, v => v), ClassTuning.Least(t), ClassTuning.Most(t));

        private static ConfigEntry<ClassFeel> FeelRow(VehicleClass c)
        {
            var e = FeelRows[(int)c];
            if (e != null && e.Value == Tuning.Feel(c)) return e;
            var key = new ConfigDefinition(c.ToString(), "Feel");
            if (e != null) _rows.Remove(key);
            e = FeelRows[(int)c] = _rows.Bind(key, ClassFeel.AsAll);
            e.Value = Tuning.Feel(c);
            e.SettingChanged += (_, __) => { Tuning.SetFeel(c, e.Value, Time.frameCount); Changed(); };
            return e;
        }

        /// <summary>A new entry only when the followed value or the value in force changed: the window holds unapplied edits per entry.</summary>
        private static ConfigEntry<T> Row<T>(VehicleClass c, Tune t, Func<float, T> read, Func<T, float> number)
        {
            float follows = Tuning.Inherited(c, Settings.Global())[t], value = Resolve(c)[t];
            var e = (ConfigEntry<T>)TuneRows[(int)c, (int)t];
            if (e != null && ClassTuning.Same(number((T)e.DefaultValue), follows) && ClassTuning.Same(number(e.Value), value)) return e;
            var key = new ConfigDefinition(c.ToString(), t.ToString());
            if (e != null) _rows.Remove(key);
            e = _rows.Bind(key, read(follows));
            TuneRows[(int)c, (int)t] = e;
            e.Value = read(value);
            // compared with the row's default, not the live global value: a feel may be applied in the same go
            e.SettingChanged += (_, __) =>
            {
                float now = number(e.Value);
                Set(c, t, ClassTuning.Same(now, number((T)e.DefaultValue)) ? (float?)null : now);
            };
            return e;
        }
    }
}
