using System.Collections.Generic;

namespace VehicleHandling
{
    /// <summary>The Mods window writes every held edit in one frame, in the order they were first touched. A feel writes sliders too, so a
    /// slider moved before the feel was picked would be lost: this remembers the frame a value was last set by hand. System only.</summary>
    internal sealed class HandEdits
    {
        private readonly Dictionary<string, int> _frames = new Dictionary<string, int>();
        public void Mark(string key, int frame) => _frames[key] = frame;
        public bool Keeps(string key, int frame) => _frames.TryGetValue(key, out int f) && f == frame;
        public void Clear() => _frames.Clear();
    }
}
