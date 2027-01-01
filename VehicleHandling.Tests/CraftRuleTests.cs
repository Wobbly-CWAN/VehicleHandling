using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VehicleHandling
{
    /// <summary>The rule over all 120 vehicles of the game's list and all 51 planes and helicopters anywhere in its files.</summary>
    internal static class CraftRuleTests
    {
        public static void Run(Action<bool, string> check, string json)
        {
            using var d = JsonDocument.Parse(File.ReadAllText(json));
            var known = new HashSet<string> { "Vehicle_YellowPlane", "Vehicle_WobblyPlane", "Vehicle_Glider", "Vehicle_SeaPlane", "Vehicle_LargePlane", "Vehicle_FighterJet", "Vehicle_FighterPlane",
                "Vehicle_Helicopter", "Vehicle_Helicopter_Police", "Vehicle_HelicopterBig", "Vehicle_RescueHelicopter" };
            string[] movements = { "PlayerPlaneMovement", "PlayerSeaPlaneMovement", "PlayerHelicopterMovement" };
            int all = 0, picked = 0, space = 0;
            var craft = d.RootElement.GetProperty("craft").EnumerateArray().ToList();
            float F(JsonElement e, string n) => e.TryGetProperty(n, out var v) ? v.GetSingle() : 0f;
            CraftKind Kind(JsonElement e, float scaleMass = 1f, string cls = null)
            {
                string type = cls ?? e.GetProperty("type").GetString(); float top = F(e, "forwardMaxSpeed"), down = F(e, "gearDown"), m = F(e, "mass") * scaleMass;
                return type.Contains("Helicopter") ? CraftRule.OfHelicopter(type, e.GetProperty("drone").GetBoolean(), m, F(e, "speed"), F(e, "sideSpeed"), F(e, "rotationTargetFrequency"), F(e, "rotationSpeed"))
                    : CraftRule.OfPlane(type, m, down > 0 ? down : top, down > 0 ? F(e, "gearUp") : top, F(e, "liftSpeed"), F(e, "accerationSpeed"), F(e, "rotationSpeed"));
            }
            foreach (var v in d.RootElement.GetProperty("vehicles").EnumerateArray())
            {
                all++;
                string name = v.GetProperty("name").GetString(); var classes = v.GetProperty("classes").EnumerateArray().Select(x => x.GetString()).ToList();
                bool ours = false;
                foreach (var c in classes.Where(movements.Contains))
                {
                    var e = craft.FirstOrDefault(x => x.GetProperty("name").GetString() == name && x.GetProperty("type").GetString() == c);
                    check(e.ValueKind == JsonValueKind.Object, name + ": values found"); if (e.ValueKind == JsonValueKind.Object) ours |= Kind(e) != CraftKind.None;
                }
                check(ours == known.Contains(name), $"{name}: {(ours ? "changed" : "left alone")}");
                if (ours) picked++;
                if (name.Contains("Space") || name.Contains("UFO") || name.Contains("Hover") || name.Contains("Asteroid")) { space++; check(!ours, name + " is left alone"); }
            }
            check(all == 120 && picked == 11 && space >= 20, $"counts: {all} vehicles, {picked} changed, {space} space and hover craft");
            foreach (var e in craft) check(Kind(e) == (e.GetProperty("drone").GetBoolean() ? CraftKind.None : e.GetProperty("type").GetString().Contains("Helicopter") ? CraftKind.Helicopter : CraftKind.Plane), "placed: " + e.GetProperty("name").GetString());
            check(craft.Count == 51, "51 placed or listed");
            foreach (var e in craft)
            {
                check(Kind(e, 1.1f) == CraftKind.None, "an unknown mass is left alone");
                check(Kind(e, 1f, e.GetProperty("type").GetString() + "2") == CraftKind.None, "a derived class is left alone");
            }
            check(CraftRule.OfPlane("PlayerPlaneMovement", float.NaN, 50, 50, 20, 10, 1) == CraftKind.None, "no mass: left alone");
            check(CraftRule.Normal(0, -19.62f, 0), "island gravity");
            foreach (var g in new[] { -9.82f, -9.81f, -4f, -7.81f, -18f, -4.91f, 0f, 19.62f }) check(!CraftRule.Normal(0, g, 0), "gravity " + g + ": step aside");
            check(!CraftRule.Normal(19.62f, 0, 0), "sideways gravity: step aside");
            foreach (bool allowed in new[] { false, true })
                foreach (bool authority in new[] { false, true })
                    foreach (bool hostHasMod in new[] { false, true })
                        check(CraftRule.HostLifts(allowed, authority, hostHasMod) == (allowed && (authority || hostHasMod)), $"host lifts: allowed {allowed}, authority {authority}, host has mod {hostHasMod}");
        }
    }
}
