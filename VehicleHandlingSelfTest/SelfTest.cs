using System.Collections;
using BepInEx;
using ModdingToolkit.Testing;
using VehicleHandling;

namespace VehicleHandlingSelfTest
{
    // Never released. The toolkit's runner starts the game, loads a save slot, runs WorldChecks and quits. A smoke test: the mod
    // loaded and hooked this game version. How vehicles handle is covered by VehicleHandling.Tests and by driving.
    [BepInPlugin("cwan.vehiclehandlingselftest", "VehicleHandlingSelfTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    // Soft, so a mod that failed to load is a FAIL line below instead of a silent skip of the whole test.
    [BepInDependency("cwan.vehiclehandling", BepInDependency.DependencyFlags.SoftDependency)]
    public class SelfTest : SelfTestPlugin
    {
        protected override IEnumerator WorldChecks()
        {
            bool loaded = PluginLoaded("cwan.vehiclehandling");
            Check("Vehicle Handling is loaded", loaded);
            if (!loaded) yield break;
            string off = Plugin.PartsOff();
            Check("every part hooked the game", off.Length == 0, off);
            Check("car handling is on", Plugin.On);
        }
    }
}
