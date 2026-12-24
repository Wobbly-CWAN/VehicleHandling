using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace VehicleHandling
{
    /// <summary>
    /// A row in the Mods window that switches the rows below it. Toolkit 0.4.7 to 0.4.9 can't do that for a mod, so this asks its window to
    /// build the shown page again, through two private members that are looked up at load. To be replaced by the toolkit's own row once it has
    /// one: this file goes, and HandlingPage.Build calls that instead.
    /// </summary>
    internal static class PageRebuild
    {
        private static FieldInfo _window;
        private static MethodInfo _buildRows;
        private static UIOptionsMenuSettingSelection _row;
        private static string _label;
        private static Action<int> _pick;
        private static bool _built;         // the page was built: find its row
        private static int _picked = -1;    // the row was changed: build the page again

        /// <summary>False: this toolkit's window is different, each group needs a page of its own.</summary>
        public static bool Available { get; private set; }

        public static void Find()
        {
            var toolkit = typeof(ModdingToolkit.ModSettings).Assembly;
            var window = toolkit.GetType("ModdingToolkit.ModsWindow");
            var type = toolkit.GetType("ModdingToolkit.ModsWindowView");
            _window = window == null ? null : AccessTools.DeclaredField(window, "view");
            _buildRows = type == null ? null : AccessTools.DeclaredMethod(type, "BuildRows", Type.EmptyTypes);
            Available = _window != null && _buildRows != null && typeof(UICanvas).IsAssignableFrom(type) && _window.FieldType == type;
        }

        /// <summary>While a page is built: its row with this label calls pick with the new index, and the page is built again.</summary>
        public static void Expect(string label, Action<int> pick) { _label = label; _pick = pick; _built = true; _picked = -1; }

        /// <summary>Every frame. Never from the row's own callback: the game's event system would pass the same press on to the new row.</summary>
        public static void Tick()
        {
            if (!_built && _picked < 0) return;
            try
            {
                var view = _window.GetValue(null) as UICanvas;
                if (_picked >= 0)
                {
                    int index = _picked;
                    _picked = -1;
                    if (view && _row && _row.gameObject.activeInHierarchy) { Rebuild(view, index); return; }
                }
                if (_built) { _built = false; Attach(view); }
            }
            catch (Exception e)
            {
                _built = false; _picked = -1;
                Available = false;
                Plugin.Error("the settings page could not switch groups, each group gets its own page: " + e);
                HandlingPage.AddSeparate(Plugin.Instance);
            }
        }

        private static void Attach(UICanvas view)
        {
            _row = null;
            if (!view) return;
            foreach (var row in view.GetComponentsInChildren<UIOptionsMenuSettingSelection>(false))
                if (row.name == "Row: " + _label) { _row = row; break; }
            Action<int> changed = i => _picked = i;
            if (_row) _row.AddOnChangedDelegate(changed);      // none: the page was built but isn't on screen
        }

        private static void Rebuild(UICanvas view, int index)
        {
            float before = _row.transform.position.y;
            bool pad = view.GetActiveControllerType() == Rewired.ControllerType.Joystick;
            _pick(index);
            _buildRows.Invoke(view, null);      // held edits stay: the window keeps them per entry
            _built = false;
            Attach(view);
            if (!_row) throw new InvalidOperationException("the new page has no row '" + _label + "'");
            // the row stays where it was, so the arrow is still under the mouse
            var scroll = _row.GetComponentInParent<ScrollRect>();
            if (scroll && scroll.content)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                Canvas.ForceUpdateCanvases();
                scroll.StopMovement();
                scroll.content.position += new Vector3(0f, before - _row.transform.position.y, 0f);
            }
            if (pad) view.SetSelected(_row.gameObject);
        }
    }
}
