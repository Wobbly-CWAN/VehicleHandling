// PC Game Pass build of what differs between the editions. Mono/Edition.Mono.cs has the same names for Steam.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ModdingToolkit;
using Rewired;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>The game's private fields by name. The interop turns each into a property of the same name and type; that is checked first. Both throw when it is gone.</summary>
    internal static class GameFields
    {
        /// <summary>The field itself, in the game's own object: no call into the game per read or write.</summary>
        public static AccessTools.FieldRef<TOwner, T> Ref<TOwner, T>(string name) where TOwner : Il2CppObjectBase where T : unmanaged
        {
            Property(typeof(TOwner), name, typeof(T));
            var field = IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<TOwner>.NativeClassPtr, name);
            if (field == IntPtr.Zero) throw new MissingFieldException(typeof(TOwner).Name, name);
            int offset = (int)IL2CPP.il2cpp_field_get_offset(field);
            return o => ref At<T>(IL2CPP.Il2CppObjectBaseToPtrNotNull(o), offset);
        }

        private static unsafe ref T At<T>(IntPtr at, int offset) where T : unmanaged => ref Unsafe.AsRef<T>((void*)(at + offset));

        /// <summary>A field that holds an object, read only.</summary>
        public static Func<TOwner, T> Get<TOwner, T>(string name) where TOwner : Il2CppObjectBase where T : class =>
            (Func<TOwner, T>)Property(typeof(TOwner), name, typeof(T)).GetGetMethod(true).CreateDelegate(typeof(Func<TOwner, T>));

        private static PropertyInfo Property(Type owner, string name, Type type)
        {
            var p = owner.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return p != null && p.PropertyType == type ? p : throw new MissingFieldException(owner.Name, name);
        }
    }

    /// <summary>Sends the pilot's input as the game does. The interop makes EnqueueInput public.</summary>
    internal static class GameSend
    {
        public static void FindPlane() { }
        public static void FindHelicopter() { }
        public static void Plane(PlayerPlaneInput c, PlaneInput input, bool always) => c.EnqueueInput(input, always);
        public static void Helicopter(PlayerHelicopterInput c, HelicopterInput input, bool always) => c.EnqueueInput(input, always);
    }

    internal static class GameKeys
    {
        private static readonly ControllerType[] Types = { ControllerType.Keyboard, ControllerType.Mouse, ControllerType.Joystick, ControllerType.Custom };
        // Its last parameter is nullable, which only ModInterop.Call can pass here.
        private static readonly MethodInfo Glyph = ModInterop.Method(typeof(InputGlyphs), "GetActionElementMap", typeof(Player), typeof(Controller), typeof(int), typeof(Pole?));

        /// <summary>GetLastActiveController() has no code of its own in this build and throws; the one that takes a type has.</summary>
        public static Controller LastActive(Player player)
        {
            Controller last = null;
            double at = 0;
            foreach (var type in Types)
            {
                var c = player.controllers.GetLastActiveController(type);
                if (c == null) continue;
                double t = c.GetLastTimeActive();
                if (last == null || t > at) { last = c; at = t; }
            }
            return last;
        }

        public static ActionElementMap Map(Player player, Controller from, int action, Pole? way) =>
            ModInterop.As<ActionElementMap>(ModInterop.Call(Glyph, null, player, from, action, way));
    }

    internal static class GamePhysics
    {
        private static Il2CppStructArray<RaycastHit> _hits;

        /// <summary>Unity fills an array of the game's own kind; a C# array handed over directly comes back empty.</summary>
        public static int RaycastNonAlloc(Vector3 from, Vector3 way, RaycastHit[] into, float far, int mask, QueryTriggerInteraction triggers)
        {
            if (_hits == null || _hits.Length != into.Length) _hits = new Il2CppStructArray<RaycastHit>(into.Length);
            int n = Physics.RaycastNonAlloc(from, way, _hits, far, mask, triggers);
            for (int i = 0; i < n; i++) into[i] = _hits[i];
            return n;
        }
    }

    /// <summary>Something of ours per game component. Not weak: the game doesn't hold the C# object that stands for a component, so a weak table
    /// would lose a plane's state at any garbage collection.</summary>
    internal sealed class PerObject<TKey, TValue> where TKey : Component where TValue : class, new()
    {
        private readonly Dictionary<int, TValue> _all = new Dictionary<int, TValue>();
        public bool TryGetValue(TKey key, out TValue value) => _all.TryGetValue(key.GetInstanceID(), out value);
        public void Add(TKey key, TValue value) => _all.Add(key.GetInstanceID(), value);
        public TValue GetOrCreateValue(TKey key)
        {
            if (!TryGetValue(key, out var value)) Add(key, value = new TValue());
            return value;
        }
        /// <summary>When a world unloads.</summary>
        public void WorldGone() => _all.Clear();
    }
}
