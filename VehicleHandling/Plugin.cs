using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

// Lets the self-test project read the internal members below.
[assembly: InternalsVisibleTo("VehicleHandlingSelfTest")]
[assembly: InternalsVisibleTo("ModesJointTest")]

namespace VehicleHandling
{
    /// <summary>
    /// Car handling: less steering at speed, a force point that makes cars lean out, a softer brake, a handbrake
    /// that cuts mainly the rear, and help against a slide that keeps growing. The host's game decides.
    /// Also a less stiff camera behind those cars, on each player's own screen.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    [ModNetwork(NetworkSide.Host)]
    [TestedGameVersions("1.2.0.0")]
    public class Plugin : ToolkitMod
    {
        internal static Plugin Instance { get; private set; }

        /// <summary>True once the game's members and the hook were found on this game version.</summary>
        internal static bool On { get; private set; }

        /// <summary>One vehicle with a driver: from the first step the hook sees it until nobody drives it.</summary>
        internal sealed class Seat
        {
            public PlayerVehicleRoadMovement Move;
            public PlayerVehicleRoad Road;
            public PlayerController Driver;
            public string Refusal;            // why the mod leaves this car alone; null when it doesn't
            public bool Blocked;              // after an exception, until re-seated
            public VehicleClass Class;
            public CarSession Session;
        }

        internal static readonly Dictionary<PlayerVehicleRoadMovement, Seat> Seats = new Dictionary<PlayerVehicleRoadMovement, Seat>();
        private static readonly HashSet<int> Logged = new HashSet<int>();

        private void Awake() => Instance = this;

        private static readonly List<PatchGroup> Parts = new List<PatchGroup>();
        private static PatchGroup Part(PatchGroup g) { Parts.Add(g); return g; }

        /// <summary>For the self-test: the patch groups that are missing or off, "" for none.</summary>
        internal static string PartsOff()
        {
            var off = string.Join("; ", new[] { "aircraft camera", "plane steering", "helicopter steering", "plane flight", "cars", "car camera" }
                .Where(n => !Parts.Any(g => g.Name == n && g.Active)).Select(n => n + " (" + (Parts.FirstOrDefault(g => g.Name == n)?.Error ?? "never installed") + ")").ToArray());
            var hooks = PlaneFlight.Off();
            if (hooks.Length > 0) off += (off.Length > 0 ? "; " : "") + "plane hooks (" + hooks + ")";
            return off;
        }

        protected override bool AutoPatch => false;

        protected override void OnModLoaded()
        {
            Settings.Init(Config);
            ClassSettings.Init();
            AircraftSettings.Init(Config);
            // Aircraft first, so a missing car member doesn't take them along. Own steering only with its camera: they go together.
            if (Part(ModPatches.Group(this, "aircraft camera", AircraftView.Install)).Active)
            {
                Part(ModPatches.Group(this, "plane steering", AircraftInput.InstallPlanes));
                Part(ModPatches.Group(this, "helicopter steering", AircraftInput.InstallHelicopters));
            }
            if (Part(ModPatches.Group(this, "plane flight", PlaneFlight.Install)).Active)
            {
                PlaneFlight.Register();
                if (PlaneFlight.Off().Length > 0) Log.LogError("Planes fly as in the normal game: " + PlaneFlight.Off());
            }
            ModWorld.Unloading += _ => { AircraftInput.Clear(); AircraftView.WorldGone(); Craft.WorldGone(); };
            PageRebuild.Find();
            HandlingPage.SteeringStopped = g => AircraftView.Failed || (g == AircraftSettings.PlanesGroup ? AircraftInput.PlanesFailed : AircraftInput.HelicoptersFailed);
            HandlingPage.Add(this);
            var group = ModPatches.Group(this, "cars", g =>
            {
                CarSession.FindFields();
                g.Patch(g.Method(typeof(PlayerVehicleRoadMovement), "UpdateWheels", typeof(float), typeof(float), typeof(bool)),
                    postfix: new HarmonyMethod(typeof(Plugin), nameof(UpdateWheelsPostfix)));
            });
            Part(group);
            if (!group.Active) { Log.LogError("Vehicle Handling is off: this game version lacks what it hooks. Cars drive as in the normal game."); return; }
            On = true;
            Part(ModPatches.Group(this, "car camera", VehicleCamera.Install));      // its own group: without it, handling still works
            ModWorld.Unloading += _ => { ReleaseAll(); VehicleCamera.Clear(); };
        }

        private static void UpdateWheelsPostfix(PlayerVehicleRoadMovement __instance, float __0, float __1, bool __2)
        {
            Seat seat = null;
            try
            {
                if (!Net.IsAuthority) return;
                if (!Seats.TryGetValue(__instance, out seat))
                {
                    var road = __instance.GetPlayerVehicleRoad();
                    if (!road) return;
                    var first = road.GetDriverPlayerController();
                    if (!first) return;          // all an NPC car or a trailer ever costs
                    seat = new Seat { Move = __instance, Road = road };
                    Seats.Add(__instance, seat);
                    seat.Refusal = Scope.Check(__instance);
                    if (seat.Refusal == null) seat.Class = Scope.ClassOf(__instance);
                    if (seat.Refusal != null && Logged.Add(__instance.GetInstanceID()))
                        Instance.Log.LogInfo($"{__instance.name}: left alone ({seat.Refusal})");
                }
                var driver = seat.Road.GetDriverPlayerController();
                if (!driver) return;             // FixedUpdate releases it
                seat.Driver = driver;
                if (!Settings.On || seat.Blocked || seat.Refusal != null) return;
                if (Scope.IsTowing(__instance)) return;
                if (seat.Session == null) seat.Session = new CarSession(__instance, seat.Class);
                seat.Session.Step(__0, __1, __2);
            }
            catch (Exception e)
            {
                if (seat != null)
                {
                    if (!seat.Blocked) Instance.Log.LogError($"{(__instance ? __instance.name : "car")}: released until re-seated: {e}");
                    seat.Blocked = true;
                    Release(seat);
                }
                else Instance.Log.LogError("hook: " + e);
            }
        }

        private static void Release(Seat seat)
        {
            var session = seat.Session;
            seat.Session = null;
            try { session?.Restore(); }
            catch (Exception e) { Instance.Log.LogError("restoring a car: " + e); }
        }

        /// <summary>Before the next physics step: give back every car that shouldn't be changed any more.</summary>
        private void FixedUpdate()
        {
            if (Seats.Count == 0) return;
            foreach (var pair in Seats.ToList())
            {
                var seat = pair.Value;
                try
                {
                    var driver = seat.Move && seat.Road ? seat.Road.GetDriverPlayerController() : null;
                    if (!driver)
                    {
                        Release(seat);
                        Seats.Remove(pair.Key);
                        continue;
                    }
                    if (seat.Session == null) continue;
                    if (!Settings.On || !Net.IsAuthority) Release(seat);
                    else if (Scope.IsTowing(seat.Move))
                    {
                        Release(seat);
                        if (driver.IsLocal()) Say(driver, "Off while towing");
                    }
                }
                catch (Exception e)
                {
                    Log.LogError("release check: " + e);
                    seat.Blocked = true;
                    Release(seat);
                }
            }
        }

        private void Update()
        {
            AircraftInput.Tick();
            ClassSettings.SaveIfChanged();
            PageRebuild.Tick();
            if (!On) return;
            if (Settings.SettingsTip.Value && Seats.Count > 0) Tip();
        }

        /// <summary>Once per install: the mod is there, and where its settings are.</summary>
        private static void Tip()
        {
            if (!Settings.On) return;
            var seat = Seats.Values.FirstOrDefault(s => s.Refusal == null && s.Driver && s.Driver.IsLocal());
            if (seat == null) return;
            Settings.SettingsTip.Value = false;
            var player = Net.PlayerFor(seat.Driver);
            if (player != null) ModNotify.Show(Instance, player, ModNotifyPlace.UpperCenter, "Vehicle Handling is on. Settings: pause, Mods, All worlds", new ModNotifyOptions { Seconds = 7f });
        }

        /// <summary>The groups of the cars local players are driving, for the settings page. Empty for none, or as a guest.</summary>
        internal static string DrivenGroups() => string.Join(", ", Seats.Values.Where(s => s.Refusal == null && s.Driver && s.Driver.IsLocal())
            .Select(s => s.Class).Distinct().OrderBy(c => c).Select(c => HandlingPage.Groups[(int)c + 1]).ToArray());

        private static void Say(PlayerController driver, string text)
        {
            var player = driver ? Net.PlayerFor(driver) : Net.LocalPlayers.FirstOrDefault();
            if (player != null) ModNotify.Show(Instance, player, ModNotifyPlace.UpperCenter, text, new ModNotifyOptions { Seconds = 2f });
        }

        internal static void ReleaseAll()
        {
            foreach (var seat in Seats.Values.ToList())
            {
                Release(seat);
            }
            Seats.Clear();
            Logged.Clear();
        }

        internal static void Warn(string text) => Instance.Log.LogWarning(text);
        internal static void Error(string text) => Instance.Log.LogError(text);

        private void OnDestroy() { ReleaseAll(); if (On) ClassSettings.SaveIfChanged(); }
    }
}
