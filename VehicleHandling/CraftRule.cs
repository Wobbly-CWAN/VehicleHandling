using System;

namespace VehicleHandling
{
    internal enum CraftKind { None, Plane, Helicopter }

    /// <summary>
    /// Which aircraft the mod changes: a list of the ones it knows, by exact class and by the values they ship with. Anything else, now or in a later
    /// game version, keeps the game's own flight, steering and camera: space ships, UFOs, drones, the flying car, balloons, hover craft, other mods' craft.
    /// System only, unit tested over every vehicle in the game data (VehicleHandling.Tests/data/flight-crafts.json).
    /// </summary>
    internal static class CraftRule
    {
        // kg, top speed (gear down), top speed (gear up), lift speed, acceleration, turn setting
        private static readonly float[][] Planes =
        {
            new[] { 300f, 50f, 50f, 20f, 10f, 1f },       // YellowPlane, WobblyPlane
            new[] { 250f, 50f, 50f, 20f, 10f, 1f },       // Glider
            new[] { 1000f, 40f, 40f, 20f, 10f, 1f },      // LargePlane
            new[] { 500f, 50f, 100f, 20f, 10f, 1f },      // FighterJet
            new[] { 1000f, 50f, 70f, 35f, 10f, 2f },      // FighterPlane, "Plane2" in the world
        };
        private static readonly float[] SeaPlane = { 350f, 50f, 50f, 20f, 10f, 1f };
        // kg, forward, sideways, attitude frequency, easing
        private static readonly float[][] Helicopters =
        {
            new[] { 800f, 0.8f, 0.45f, 5f, 1f },          // Helicopter, Police
            new[] { 1000f, 1f, 0.5f, 5f, 1f },            // HelicopterBig
            new[] { 1000f, 0.6f, 0.3f, 3f, 1f },          // RescueHelicopter
        };

        /// <summary>Whether the host flies this plane with the mod's lift speed: its own game, or a host that has the mod, and no game mode keeps it off.</summary>
        public static bool HostLifts(bool allowed, bool authority, bool hostHasMod) => allowed && (authority || hostHasMod);

        public const float Gravity = 19.62f;

        /// <param name="movementClass">The exact class name, so a class derived from it doesn't count.</param>
        public static CraftKind OfPlane(string movementClass, float mass, float gearDownTop, float gearUpTop, float lift, float acceleration, float turn)
        {
            var v = new[] { mass, gearDownTop, gearUpTop, lift, acceleration, turn };
            if (movementClass == "PlayerSeaPlaneMovement") return Same(v, SeaPlane) ? CraftKind.Plane : CraftKind.None;
            return movementClass == "PlayerPlaneMovement" && Any(v, Planes) ? CraftKind.Plane : CraftKind.None;
        }

        public static CraftKind OfHelicopter(string movementClass, bool drone, float mass, float forward, float side, float frequency, float easing) =>
            movementClass == "PlayerHelicopterMovement" && !drone && Any(new[] { mass, forward, side, frequency, easing }, Helicopters) ? CraftKind.Helicopter : CraftKind.None;

        /// <summary>The island's gravity, straight down. The flight model steps aside under any other.</summary>
        public static bool Normal(float x, float y, float z) => Math.Abs(x) < 0.1f && Math.Abs(y + Gravity) < 0.1f && Math.Abs(z) < 0.1f;

        private static bool Any(float[] v, float[][] list) { foreach (var k in list) if (Same(v, k)) return true; return false; }
        private static bool Same(float[] v, float[] k) { for (int i = 0; i < k.Length; i++) if (!(Math.Abs(v[i] - k[i]) <= 0.001f * Math.Max(1f, k[i]))) return false; return true; }
    }
}
