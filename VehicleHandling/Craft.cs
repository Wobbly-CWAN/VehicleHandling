using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>One plane or helicopter the mod knows (CraftRule). Every hook asks here first; for all other vehicles the answer is null and the hook does nothing.</summary>
    internal sealed class Craft
    {
        public PlayerPlaneMovement Plane; public PlayerHelicopterMovement Helicopter;
        public PlayerPlaneInput PlaneInput; public PlayerHelicopterInput HelicopterInput;
        public Transform Root; public Rigidbody Body;
        public readonly GroundBelow Ground = new GroundBelow();
        public float GearDownTop;
        public bool Floats;             // it can land on water

        // flown from this PC
        public readonly PlaneSteer PlaneSteer = new PlaneSteer();
        public readonly HelicopterSteer HelicopterSteer = new HelicopterSteer();
        public Vector3 Velocity;
        public float Last = -10f;
        private bool _steer;            // decided when the pilot sits down
        private Vector3 _position;

        // flown on this PC as the host
        public readonly Flight Flight = new Flight();
        public readonly Resting Resting = new Resting();
        public bool Flying, Blocked, FromWater;
        public Vector3 FlownAt;
        public float LastStep = -10f, OffGround;

        internal static AccessTools.FieldRef<PlayerPlaneMovement, float> Speed, Lift, Top, Acceleration, Turn, GroundRadius;
        internal static AccessTools.FieldRef<PlayerHelicopterMovement, float> Forward, Side, Frequency, Easing;
        private static AccessTools.FieldRef<PlayerPlaneMovement, Transform> _groundAt;
        private static AccessTools.FieldRef<PlayerPlaneMovement, LayerMask> _groundMask;
        private static AccessTools.FieldRef<PlayerPlaneJet, float> _gearDownTop, _gearUpTop;
        private static bool _found;

        private sealed class Slot { public Craft Craft; }
        private static readonly ConditionalWeakTable<Component, Slot> Slots = new ConditionalWeakTable<Component, Slot>();

        public static void FindFields()
        {
            if (_found) return;
            Speed = AccessTools.FieldRefAccess<PlayerPlaneMovement, float>("currentSpeed");
            Lift = AccessTools.FieldRefAccess<PlayerPlaneMovement, float>("liftSpeed");
            Top = AccessTools.FieldRefAccess<PlayerPlaneMovement, float>("forwardMaxSpeed");
            Acceleration = AccessTools.FieldRefAccess<PlayerPlaneMovement, float>("accerationSpeed");
            Turn = AccessTools.FieldRefAccess<PlayerPlaneMovement, float>("rotationSpeed");
            GroundRadius = AccessTools.FieldRefAccess<PlayerPlaneMovement, float>("groundedRadius");
            _groundAt = AccessTools.FieldRefAccess<PlayerPlaneMovement, Transform>("groundedOverrideTransform");
            _groundMask = AccessTools.FieldRefAccess<PlayerPlaneMovement, LayerMask>("layerMask");
            _gearDownTop = AccessTools.FieldRefAccess<PlayerPlaneJet, float>("gearDownForwardMaxSpeed");
            _gearUpTop = AccessTools.FieldRefAccess<PlayerPlaneJet, float>("gearUpForwardMaxSpeed");
            Forward = AccessTools.FieldRefAccess<PlayerHelicopterMovement, float>("speed");
            Side = AccessTools.FieldRefAccess<PlayerHelicopterMovement, float>("sideSpeed");
            Frequency = AccessTools.FieldRefAccess<PlayerHelicopterMovement, float>("rotationTargetFrequency");
            Easing = AccessTools.FieldRefAccess<PlayerHelicopterMovement, float>("rotationSpeed");
            _found = true;
        }

        /// <summary>The craft a component belongs to, or null. Asked once per component, then remembered.</summary>
        public static Craft Of(Component part)
        {
            if (Slots.TryGetValue(part, out var slot)) return slot.Craft;
            slot = new Slot();
            var root = part.GetComponentInParent<PlayerVehicleAirMovement>();
            if (root && root != part) slot.Craft = Of(root);
            else if (root) slot.Craft = Make(root);
            Slots.Add(part, slot);
            return slot.Craft;
        }

        private static Craft Make(PlayerVehicleAirMovement root)
        {
            var body = root.GetComponent<Rigidbody>();
            if (!body) return null;
            var c = new Craft { Root = root.transform, Body = body };
            if (root is PlayerPlaneMovement p)
            {
                var jet = p.GetComponent<PlayerPlaneJet>();
                float down = jet ? _gearDownTop(jet) : Top(p), up = jet ? _gearUpTop(jet) : Top(p);
                if (!p.GetComponent<PlayerPlane>() || CraftRule.OfPlane(p.GetType().Name, body.mass, down, up, Lift(p), Acceleration(p), Turn(p)) != CraftKind.Plane) return null;
                c.Plane = p; c.PlaneInput = p.GetComponent<PlayerPlaneInput>(); c.GearDownTop = down; c.Floats = p is PlayerSeaPlaneMovement;
                return c.PlaneInput ? c : null;
            }
            if (root is PlayerHelicopterMovement h)
            {
                bool drone = h.GetComponentInChildren<PlayerWeatherDrone>(true);
                if (!h.GetComponent<PlayerHelicopter>() || CraftRule.OfHelicopter(h.GetType().Name, drone, body.mass, Forward(h), Side(h), Frequency(h), Easing(h)) != CraftKind.Helicopter) return null;
                c.Helicopter = h; c.HelicopterInput = h.GetComponent<PlayerHelicopterInput>();
                return c.HelicopterInput ? c : null;
            }
            return null;
        }

        /// <summary>Island gravity here: the world's own, and no gravity zone with another around the craft.</summary>
        public bool NormalGravity()
        {
            var g = Physics.gravity;
            if (!Body.useGravity || !CraftRule.Normal(g.x, g.y, g.z)) return false;
            if (!Body.TryGetComponent<GravityRigidbody>(out var zone)) return true;
            g = zone.GetCurrentGravity();
            return CraftRule.Normal(g.x, g.y, g.z);
        }

        /// <summary>The game's own ground check without triggers: a zone's trigger in the air counts as ground there.</summary>
        public bool OnGround()
        {
            var at = _groundAt(Plane) ? _groundAt(Plane) : Root;
            return Physics.CheckSphere(at.position, GroundRadius(Plane), _groundMask(Plane), QueryTriggerInteraction.Ignore);
        }

        /// <summary>In the water, afloat or under it. The host tells the other PCs when a plane enters or leaves it, so a guest needs no trigger of its own.</summary>
        public bool InWater => Plane && (Plane.IsInWater() || Plane.GetDeepInWater() >= 0.5f || !Net.IsAuthority && Plane.IsOnWater());

        public void LookBelow(bool onGround) => Ground.Look(Root, At, onGround, Floats, Floats && InWater);

        /// <summary>Own controls and camera for this craft: the setting, and the gravity when the pilot sat down.</summary>
        public bool Own => _steer && Wanted && !AircraftView.Failed;      // view and steering go together
        private bool Wanted => Settings.Enabled.Value && (Plane ? !AircraftInput.PlanesFailed && AircraftSettings.PlaneSteering.Value == SteerWith.OwnControls
            : !AircraftInput.HelicoptersFailed && AircraftSettings.HelicopterSteering.Value == SteerWith.OwnControls);

        /// <summary>Where it is now. The body moves at once when something puts the craft elsewhere, the transform only with the next physics step.</summary>
        public Vector3 At => Net.IsAuthority ? Body.position : Root.position;

        /// <summary>On the pilot's PC, before steering. Seconds since the last call, 0 after a pause (just seated, a teleport).</summary>
        public float Tick()
        {
            float dt = Time.time - Last; Last = Time.time;
            var at = Root.position;
            if (dt > 0.5f || dt <= 0f || (at - _position).magnitude > 20f + 200f * dt)
            {
                if (dt > 0.5f) _steer = NormalGravity();
                PlaneSteer.Reset(); HelicopterSteer.Reset(); Ground.Forget(); Velocity = Vector3.zero; dt = 0f;
            }
            else if (Net.IsAuthority) Velocity = Body.velocity;
            else Velocity = Vector3.Lerp(Velocity, (at - _position) / dt, 1f - Mathf.Exp(-dt / 0.1f));      // a guest's copy has no velocity
            _position = at;
            return dt;
        }

        /// <summary>Lift speed as the host flies this plane.</summary>
        public float LiftSpeed() => Net.IsAuthority || Net.HostHasMod(MyPluginInfo.PLUGIN_GUID) ? Mathf.Min(Lift(Plane), FlightTuning.LiftShareOfTop * GearDownTop) : Lift(Plane);
    }

    /// <summary>What is below a craft, looked for ten times a second.</summary>
    internal sealed class GroundBelow
    {
        private const float Far = 150f, Every = 0.1f, Flat = 0.95f, From = 3f;     // From: a parked plane's origin lies below the ground, a ray from there misses it [measured]
        private static readonly RaycastHit[] Hits = new RaycastHit[64];
        private static int _mask, _water;
        private float _next, _rest = From;
        public float Height { get; private set; } = float.MaxValue;
        public bool IsFlat { get; private set; }
        /// <summary>The same two for landing: a plane that floats can land on water as well (Bottom).</summary>
        public float LandHeight { get; private set; } = float.MaxValue;
        public bool LandFlat { get; private set; }

        public void Forget() => _next = 0f;

        public void Look(Transform craft, Vector3 at, bool onGround, bool floats, bool inWater)
        {
            if (Time.time < _next) return;
            _next = Time.time + Every;
            if (_mask == 0) _mask = ~LayerMask.GetMask("Ragdoll", "DynamicObject");
            int n = Physics.RaycastNonAlloc(at + Vector3.up * From, Vector3.down, Hits, Far, _mask, QueryTriggerInteraction.Ignore);      // other vehicles too: a plane can stand on one
            bool hit = false; RaycastHit h = default;
            for (int i = 0; i < n; i++)
                if ((!hit || Hits[i].distance < h.distance) && !Hits[i].transform.IsChildOf(craft)) { h = Hits[i]; hit = true; }
            if (hit && onGround && h.distance < 6f) _rest = h.distance;
            Height = onGround ? 0f : hit ? Mathf.Max(0f, h.distance - _rest) : float.MaxValue;      // on a prop the ground check is right and the ray looks past it
            IsFlat = hit && h.normal.y >= Flat;
            float water = floats && !inWater ? AboveWater(at) : float.MaxValue;
            LandHeight = Bottom.Land(Height, water, floats, inWater);
            LandFlat = Bottom.Flat(IsFlat, Height, water, floats, inWater);
        }

        /// <summary>Metres above the nearest water surface straight below. The game's water is a box of triggers, so the ray above never sees it. A ray that starts under the surface finds nothing.</summary>
        private static float AboveWater(Vector3 at)
        {
            if (_water == 0) _water = LayerMask.GetMask("Water");
            int n = Physics.RaycastNonAlloc(at + Vector3.up * From, Vector3.down, Hits, Far, _water, QueryTriggerInteraction.Collide);
            float d = float.MaxValue;
            for (int i = 0; i < n; i++)
                if (Hits[i].distance < d && Hits[i].collider.isTrigger && Hits[i].collider.GetComponentInParent<Water>()) d = Hits[i].distance;
            return d == float.MaxValue ? d : d - From;
        }
    }
}
