namespace VehicleHandling
{
    /// <summary>What the hint lines say on a gamepad, from the names Rewired has for its controls ("Left Stick X").</summary>
    internal static class HintText
    {
        /// <summary>"Left stick" for "Left Stick X"; null without a name.</summary>
        public static string Stick(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name.EndsWith(" X") || name.EndsWith(" Y")) name = name.Substring(0, name.Length - 2);
            return name.Replace(" Stick", " stick");
        }

        /// <summary>Also with a name missing: then one line without names is right.</summary>
        public static bool SameStick(string x, string y) => Stick(x) == null || Stick(y) == null || Stick(x) == Stick(y);

        public static string Named(string name, string what, string without) => Stick(name) == null ? without : Stick(name) + ": " + what;

        /// <summary>One line, or two when the player has put climbing on another control. "Up, down" and not "climb, descend": that doesn't fit the game's list.</summary>
        public static string[] Plane(string x, string y) =>
            !SameStick(x, y) ? new[] { Named(x, "turn", "Turn"), Named(y, "climb, descend", "Climb, descend") }
            : new[] { Stick(y) == null ? "Turn, climb, descend" : Named(x, "turn, up, down", "Turn, climb, descend") };
    }
}
