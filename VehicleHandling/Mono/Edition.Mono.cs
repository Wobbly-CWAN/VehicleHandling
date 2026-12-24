// Steam build of what differs between the editions. Il2Cpp/Edition.Il2Cpp.cs has the same names for PC Game Pass.
using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>The game's private fields by name, listed in compat/reflect.txt. Both throw when a field is gone, which switches the patch group off.</summary>
    internal static class GameFields
    {
        public static AccessTools.FieldRef<TOwner, T> Ref<TOwner, T>(string name) where TOwner : class where T : unmanaged => AccessTools.FieldRefAccess<TOwner, T>(name);

        /// <summary>A field that holds an object, read only.</summary>
        public static Func<TOwner, T> Get<TOwner, T>(string name) where TOwner : class where T : class
        {
            var field = AccessTools.FieldRefAccess<TOwner, T>(name);
            return o => field(o);
        }
    }

    /// <summary>Sends the pilot's input as the game does. EnqueueInput is protected on Steam.</summary>
    internal static class GameSend
    {
        private delegate void Send<TComponent, TInput>(TComponent c, TInput input, bool always);
        private static Send<InputBufferMonoBehaviour<PlaneInput>, PlaneInput> _plane;
        private static Send<InputBufferMonoBehaviour<HelicopterInput>, HelicopterInput> _helicopter;

        public static void FindPlane() => _plane = Sender<PlaneInput>();
        public static void FindHelicopter() => _helicopter = Sender<HelicopterInput>();
        public static void Plane(PlayerPlaneInput c, PlaneInput input, bool always) => _plane(c, input, always);
        public static void Helicopter(PlayerHelicopterInput c, HelicopterInput input, bool always) => _helicopter(c, input, always);

        private static Send<InputBufferMonoBehaviour<T>, T> Sender<T>() where T : struct, IInput =>
            (Send<InputBufferMonoBehaviour<T>, T>)Delegate.CreateDelegate(typeof(Send<InputBufferMonoBehaviour<T>, T>),
                AccessTools.DeclaredMethod(typeof(InputBufferMonoBehaviour<T>), "EnqueueInput", new[] { typeof(T), typeof(bool) }));
    }

    internal static class GameKeys
    {
        public static Controller LastActive(Player player) => player.controllers.GetLastActiveController();
        public static ActionElementMap Map(Player player, Controller from, int action, Pole? way) => InputGlyphs.GetActionElementMap(player, from, action, way);
    }

    internal static class GamePhysics
    {
        public static int RaycastNonAlloc(Vector3 from, Vector3 way, RaycastHit[] into, float far, int mask, QueryTriggerInteraction triggers) =>
            Physics.RaycastNonAlloc(from, way, into, far, mask, triggers);
    }

    /// <summary>Something of ours per game component, for as long as the component lives.</summary>
    internal sealed class PerObject<TKey, TValue> where TKey : Component where TValue : class, new()
    {
        private readonly ConditionalWeakTable<TKey, TValue> _all = new ConditionalWeakTable<TKey, TValue>();
        public bool TryGetValue(TKey key, out TValue value) => _all.TryGetValue(key, out value);
        public void Add(TKey key, TValue value) => _all.Add(key, value);
        public TValue GetOrCreateValue(TKey key) => _all.GetOrCreateValue(key);
        /// <summary>When a world unloads. Nothing to do here: the entries go with their components.</summary>
        public void WorldGone() { }
    }
}
