using System;

namespace VehicleHandling
{
    /// <summary>The gamepad lines, with the names Rewired gives the sticks of the pads in the game.</summary>
    internal static class HintTextTests
    {
        public static void Run(Action<bool, string> check)
        {
            void Plane(string x, string y, params string[] want) { var got = HintText.Plane(x, y); check(string.Join("|", got) == string.Join("|", want), $"pad hint {x}, {y}: {string.Join("|", got)}"); }
            Plane("Left Stick X", "Left Stick Y", "Left stick: turn, up, down");
            Plane("Stick X", "Stick Y", "Stick: turn, up, down");
            Plane("Right Stick X", "Right Stick Y", "Right stick: turn, up, down");
            Plane("Left Stick X", "Right Stick Y", "Left stick: turn", "Right stick: climb, descend");
            Plane(null, "Left Stick Y", "Turn, climb, descend"); Plane("Left Stick X", "", "Turn, climb, descend"); Plane(null, null, "Turn, climb, descend");
            check(HintText.Named("Left Stick X", "turn", "Turn") == "Left stick: turn" && HintText.Named("", "turn", "Turn") == "Turn", "pad hint, helicopter turn");
            check(HintText.SameStick(null, "Left Stick Y") && !HintText.SameStick("Left Stick X", "D-Pad Up"), "pad hint, same stick");
        }
    }
}
