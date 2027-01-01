using ModdingToolkit;

namespace VehicleHandling
{
    /// <summary>The mod's page in the Mods window: general rows, a row that picks a group of vehicles, and that group's rows.</summary>
    internal static class HandlingPage
    {
        public const string Title = "Vehicle Handling", Selector = "Settings for";
        public static readonly string[] Groups = { "All vehicles", "Small vehicles", "Cars", "Heavy vehicles", "Motorcycles", "Three-wheeler", "Planes", "Helicopters" };
        private static readonly int[] Indices = { 0, 1, 2, 3, 4, 5, 6, 7 };
        private static readonly Preset[] Feels = { Preset.Light, Preset.Middle, Preset.Heavy };
        private static readonly SlideMode[] SlideModes = { SlideMode.Growth, SlideMode.Handbrake, SlideMode.Off };

        /// <summary>The group on show: 0 is all vehicles, then VehicleClass + 1. Kept until the game closes.</summary>
        public static int Shown;

        /// <summary>Own controls of this group switched themselves off after an error.</summary>
        public static System.Func<int, bool> SteeringStopped = _ => false;

        public static void Add(Plugin mod)
        {
            if (PageRebuild.Available) ModSettings.AddPage(mod, Title, Build);
            else AddSeparate(mod);
        }

        /// <summary>A toolkit whose window can't switch: a page for each group, as before.</summary>
        public static void AddSeparate(Plugin mod)
        {
            ModSettings.AddPage(mod, Title, page => { General(page); page.Header("Feel and fine tuning"); Group(page, 0); });
            for (int i = 1; i < Groups.Length; i++) { int g = i; ModSettings.AddPage(mod, "Handling: " + Groups[g], page => Group(page, g)); }
        }

        private static void Build(SettingsPage page)
        {
            General(page);
            page.Header("Feel and fine tuning");
            // a new entry each time, with the group on show as its default, so Default leaves the group alone
            page.Choice(Selector, ClassSettings.Fresh("Page", "Group", Shown), Indices, i => Groups[i]);
            PageRebuild.Expect(Selector, i => Shown = i);
            Group(page, Shown);
        }

        private static void General(SettingsPage page)
        {
            if (Net.IsOnlineClient) page.Note("The host's game decides how cars handle and planes fly. The camera and an aircraft's steering are yours.");
            var off = Settings.Enabled.Value ? ModGameMode.WhyOff(Settings.Feature) : null;
            if (off != null) page.Note(off + " The camera and aircraft steering still work.");
            page.Toggle("Vehicle handling", Settings.Enabled);
            page.Slider("Camera lag (%)", Settings.CameraLag, 0f, 100f);
        }

        private static void Group(SettingsPage page, int group)
        {
            if (group >= AircraftSettings.PlanesGroup)
            {
                page.Note(group == AircraftSettings.PlanesGroup ? "Planes: the host's game decides how they fly. Steering and camera are yours."
                    : "Helicopters: they fly as in the game. Only steering and camera change.");
                if (group == AircraftSettings.PlanesGroup && PlaneFlight.FlownBy != null)
                    page.Note("Planes are flown by " + PlaneFlight.FlownBy + " now. Change it in Mods > Modding Toolkit > Plane flight.");
                page.Note("Apply saves every group. Default resets what this page shows.");
                if (SteeringStopped(group))
                    page.Note("Own controls stopped after an error, so steering is with the view until the game restarts. The log says why.");
                AircraftSettings.Rows(page, group);
                return;
            }
            string driven = Plugin.DrivenGroups();
            page.Note(Text(group) + (driven.Length > 0 ? " Driving now: " + driven + "." : ""));
            page.Note("Apply saves every group. Default resets what this page shows.");
            if (group == 0) AllRows(page); else ClassSettings.Rows(page, (VehicleClass)(group - 1));
        }

        private static string Text(int group)
        {
            const string follows = " Follows All vehicles until you change something. * marks a change.";
            switch (group)
            {
                case 0: return "All vehicles: used wherever a group has no setting of its own. A feel also sets the three rows below it.";
                case 1: return "Small vehicles: quad bikes, go-kart, golf cart, clown car." + follows;
                case 2: return "Cars: saloon, Jeep, taxi, pickup, sports and race cars." + follows;
                case 3: return "Heavy vehicles: trucks, buses, vans, fire truck, limo, monster truck." + follows;
                case 4: return "Motorcycles: motorbike, scooter, rocket bike, sewer bike. Braking in turns, lean, steering limit and rear grip are their own. * marks a change.";
                default: return "Three-wheeler: the tipping limit is its own, and higher lifts a wheel sooner. The rest follows All vehicles. * marks a change.";
            }
        }

        private static void AllRows(SettingsPage page)
        {
            page.Choice("Feel", Settings.PresetEntry, Feels, p => p == Settings.PresetEntry.Value ? Settings.PresetName() : Settings.Text(p));
            page.Slider("Lean in turns (m)", Settings.LeanDepth, 0.10f, 0.40f);
            page.Slider("Hardest braking (m/s2)", Settings.BrakePeak, 20f, 38f);
            page.Slider("Brake build-up (s)", Settings.BrakeBuild, 0f, 0.6f);
            page.Slider("Steering limit", Settings.SteeringLimit, 0.75f, 1.1f);
            page.Slider("Tyre grip", Settings.OverallGrip, 1.6f, 2.0f);
            page.Slider("Rear grip, handbrake on", Settings.HandbrakeRearGrip, 0.4f, 1.0f);
            page.Slider("Grip return (s)", Settings.GripReturn, 0f, 1f);
            page.Choice("Slide help", Settings.Mode, SlideModes);
            page.Slider("Slide help strength (%)", Settings.Strength, 75f, 150f);
        }
    }
}
