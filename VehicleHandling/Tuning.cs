using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VehicleHandling
{
    internal enum VehicleClass { Small, Cars, Heavy, Bikes, ThreeWheeler }

    /// <summary>The feel of one class; AsAll follows the global one.</summary>
    internal enum ClassFeel { AsAll, Light, Middle, Heavy }

    /// <summary>What a class can change. The names are the keys in the file; the first three are set by a feel.</summary>
    internal enum Tune { LeanDepth, BrakePeak, BrakeBuildUp, SteeringLimit, OverallGrip, HandbrakeRearGrip, GripReturn, SlideControlMode, SlideControlStrength, LeanAngle, TurnBraking, TipLimit }

    /// <summary>The values one car drives with. The slide mode is stored as its number.</summary>
    internal struct TuningValues
    {
        public Preset Feel;
        public bool HeavySprings;
        public float LeanDepth, BrakePeak, BrakeBuildUp, SteeringLimit, OverallGrip, HandbrakeRearGrip, GripReturn, SlideControlMode, SlideControlStrength, LeanAngle, TurnBraking, TipLimit;

        public float this[Tune t]
        {
            get
            {
                switch (t)
                {
                    case Tune.LeanDepth: return LeanDepth;
                    case Tune.BrakePeak: return BrakePeak;
                    case Tune.BrakeBuildUp: return BrakeBuildUp;
                    case Tune.SteeringLimit: return SteeringLimit;
                    case Tune.OverallGrip: return OverallGrip;
                    case Tune.HandbrakeRearGrip: return HandbrakeRearGrip;
                    case Tune.GripReturn: return GripReturn;
                    case Tune.SlideControlMode: return SlideControlMode;
                    case Tune.SlideControlStrength: return SlideControlStrength;
                    case Tune.LeanAngle: return LeanAngle;
                    case Tune.TurnBraking: return TurnBraking;
                    default: return TipLimit;
                }
            }
            set
            {
                switch (t)
                {
                    case Tune.LeanDepth: LeanDepth = value; break;
                    case Tune.BrakePeak: BrakePeak = value; break;
                    case Tune.BrakeBuildUp: BrakeBuildUp = value; break;
                    case Tune.SteeringLimit: SteeringLimit = value; break;
                    case Tune.OverallGrip: OverallGrip = value; break;
                    case Tune.HandbrakeRearGrip: HandbrakeRearGrip = value; break;
                    case Tune.GripReturn: GripReturn = value; break;
                    case Tune.SlideControlMode: SlideControlMode = value; break;
                    case Tune.SlideControlStrength: SlideControlStrength = value; break;
                    case Tune.LeanAngle: LeanAngle = value; break;
                    case Tune.TurnBraking: TurnBraking = value; break;
                    default: TipLimit = value; break;
                }
            }
        }
    }

    /// <summary>Values per vehicle class on top of the global ones, and their file. Only what differs is stored. System only, unit tested.</summary>
    internal sealed class ClassTuning
    {
        public const int Classes = 5, Tunes = 12;
        private static readonly float[] Min = { 0.10f, 20f, 0f, 0.75f, 1.6f, 0.4f, 0f, 0f, 75f, 0f, 20f, 0.6f }, Max = { 0.40f, 38f, 0.6f, 1.1f, 2.0f, 1.0f, 1f, 2f, 150f, 28f, 100f, 1.4f };

        private readonly ClassFeel[] _feel = new ClassFeel[Classes];
        private readonly float?[,] _value = new float?[Classes, Tunes];
        private readonly HandEdits _hand = new HandEdits();

        private sealed class Section { public string Name; public readonly List<string> Lines = new List<string>(); }
        private readonly List<Section> _sections = new List<Section>();      // the file's own lines we don't know, in order

        public static float Least(Tune t) => Min[(int)t];
        public static float Most(Tune t) => Max[(int)t];
        public static bool Same(float a, float b) => Math.Abs(a - b) < 5e-4f;

        /// <summary>First match wins. Mass in kg, wheelbase in metres as the mod reads it, the largest steering angle in degrees.</summary>
        public static VehicleClass Of(float mass, float wheelbase, float maxAngle)
        {
            if (!(mass > 0f) || !(wheelbase > 0f)) return VehicleClass.Cars;
            if (mass >= 1200f || (mass >= 1000f && wheelbase >= 4.9f && maxAngle <= 30f)) return VehicleClass.Heavy;
            if (wheelbase <= 2.6f || (mass <= 700f && wheelbase <= 3.3f)) return VehicleClass.Small;
            return VehicleClass.Cars;
        }

        public ClassFeel Feel(VehicleClass c) => _feel[(int)c];
        public float? Own(VehicleClass c, Tune t) => _value[(int)c, (int)t];

        /// <summary>What the class would have without its own sliders: its own feel, else the global values.</summary>
        public TuningValues Inherited(VehicleClass c, TuningValues global)
        {
            var own = _feel[(int)c];
            if (own != ClassFeel.AsAll)
            {
                global.Feel = (Preset)((int)own - 1);
                var p = HandlingMath.Of(global.Feel);
                global.LeanDepth = p.Depth; global.BrakePeak = p.BrakePeak; global.BrakeBuildUp = p.BrakeBuild; global.HeavySprings = p.HeavySprings;
            }
            // the classes' own starting values; they have no global setting
            global.LeanAngle = 22f; global.TurnBraking = 40f; global.TipLimit = 1.2f;
            // and these two of the bikes don't follow the global page
            if (c == VehicleClass.Bikes) { global.SteeringLimit = 0.8f; global.HandbrakeRearGrip = 0.8f; }
            return global;
        }

        public TuningValues Resolve(VehicleClass c, TuningValues global)
        {
            var v = Inherited(c, global);
            for (int i = 0; i < Tunes; i++) if (_value[(int)c, i] is float own) v[(Tune)i] = own;
            return v;
        }

        /// <summary>Picking a feel clears the class's first three sliders, except ones moved in the same frame.</summary>
        public void SetFeel(VehicleClass c, ClassFeel feel, int frame)
        {
            _feel[(int)c] = feel;
            for (int i = 0; i < 3; i++) if (!_hand.Keeps(c + "/" + i, frame)) _value[(int)c, i] = null;
        }

        /// <summary>null: follow the global value (or the class's feel) again.</summary>
        public void Set(VehicleClass c, Tune t, float? value, int frame)
        {
            _value[(int)c, (int)t] = value;
            _hand.Mark(c + "/" + (int)t, frame);
        }

        public void Clear()
        {
            Array.Clear(_feel, 0, Classes);
            Array.Clear(_value, 0, _value.Length);
            _hand.Clear();
        }

        // ------------------------------------------------------------------ the file

        private static bool ClassNamed(string section, out int c)
        {
            for (c = 0; c < Classes; c++) if (string.Equals(section, "class " + (VehicleClass)c, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Reads the file's text. Returns what it ignored, for one warning. Sections and keys it doesn't know are kept.</summary>
        public List<string> Load(string text)
        {
            Clear();
            _sections.Clear();
            var ignored = new List<string>();
            var at = new Section();
            _sections.Add(at);
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    var name = line.Substring(1, line.Length - 2).Trim();
                    at = _sections.Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (at == null) _sections.Add(at = new Section { Name = name });
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq > 0 && line[0] != '#' && at.Name != null && ClassNamed(at.Name, out int c))
                {
                    string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                    if (key == "Feel")
                    {
                        if (Array.IndexOf(Enum.GetNames(typeof(ClassFeel)), value) >= 0) _feel[c] = (ClassFeel)Enum.Parse(typeof(ClassFeel), value);
                        else ignored.Add($"[{at.Name}] {line}");
                        continue;
                    }
                    int t = Array.IndexOf(Enum.GetNames(typeof(Tune)), key);
                    if (t >= 0)
                    {
                        if (Read((Tune)t, value, out float v)) _value[c, t] = v; else ignored.Add($"[{at.Name}] {line}");
                        continue;
                    }
                }
                if (line.Length > 0) at.Lines.Add(raw);
            }
            return ignored;
        }

        private static bool Read(Tune t, string text, out float value)
        {
            if (t == Tune.SlideControlMode)
            {
                value = Array.IndexOf(Enum.GetNames(typeof(SlideMode)), text) >= 0 ? (float)(int)(SlideMode)Enum.Parse(typeof(SlideMode), text) : -1f;
                return value >= 0f;
            }
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || float.IsNaN(value) || float.IsInfinity(value)) return false;
            value = Math.Min(Most(t), Math.Max(Least(t), value));
            return true;
        }

        public string Save()
        {
            var b = new StringBuilder();
            if (_sections.Count == 0) _sections.Add(new Section());
            if (_sections[0].Lines.Count == 0) _sections[0].Lines.Add("# Vehicle Handling: what a class of vehicles does differently. Everything else follows cwan.vehiclehandling.cfg.");
            for (int c = 0; c < Classes; c++)
            {
                var name = "class " + (VehicleClass)c;
                if (!_sections.Exists(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))) _sections.Add(new Section { Name = name });
            }
            foreach (var s in _sections)
            {
                var lines = new List<string>(s.Lines);
                if (s.Name != null && ClassNamed(s.Name, out int c))
                {
                    if (_feel[c] != ClassFeel.AsAll) lines.Add("Feel = " + _feel[c]);
                    for (int t = 0; t < Tunes; t++)
                        if (_value[c, t] is float v)
                            lines.Add((Tune)t + " = " + ((Tune)t == Tune.SlideControlMode ? ((SlideMode)(int)v).ToString() : v.ToString("0.####", CultureInfo.InvariantCulture)));
                    if (lines.Count == 0) continue;
                }
                if (s.Name != null) b.Append("\n[").Append(s.Name).Append("]\n");
                foreach (var l in lines) b.Append(l).Append('\n');
            }
            return b.ToString();
        }
    }
}
