using UnityEngine;

namespace VehicleHandling
{
    internal enum VehicleKind { Car, Bike, ThreeWheeler }

    /// <summary>Which vehicles the mod changes.</summary>
    internal static class Scope
    {
        private const float MinTrack = 0.9f, MaxSlowTopMph = 35f;

        /// <summary>A wheel collider's centre in the body frame, relative to the centre of mass, world units.</summary>
        public static Vector3 WheelFromCom(Rigidbody rb, WheelCollider w)
        {
            var t = rb.transform;
            return Quaternion.Inverse(t.rotation) * (w.transform.TransformPoint(w.center) - t.position) - rb.centerOfMass;
        }

        /// <summary>A wheel that is there: bikes carry a switched off right wheel. Not `enabled`, which is false in an empty vehicle.</summary>
        public static bool Used(WheelCollider w) => w && w.gameObject.activeInHierarchy;

        /// <summary>Bikes and three-wheelers; everything else is a car.</summary>
        public static VehicleKind KindOf(PlayerVehicleRoadMovement move)
        {
            var axles = move.GetAxleInfos();
            var rb = move.GetComponent<Rigidbody>();
            if (!rb || axles == null || axles.Count != 2) return VehicleKind.Car;
            var a = axles[0];
            var b = axles[1];
            if (move.GetComponent<Scooter>() && OneUsed(a) && OneUsed(b)) return VehicleKind.Bike;
            if (a.bSteering == b.bSteering) return VehicleKind.Car;
            var front = a.bSteering ? a : b;
            var rear = a.bSteering ? b : a;
            if (Used(front.leftWheel) && front.leftWheel == front.rightWheel && Used(rear.leftWheel) && Used(rear.rightWheel)
                && Mathf.Abs(WheelFromCom(rb, rear.leftWheel).x - WheelFromCom(rb, rear.rightWheel).x) >= MinTrack) return VehicleKind.ThreeWheeler;
            return VehicleKind.Car;
        }

        private static bool OneUsed(AxleInfo a) => Used(a.leftWheel) != Used(a.rightWheel);

        /// <summary>The axle's z from the centre of mass: left and right averaged, for bikes and three-wheelers only the used ones.</summary>
        private static float AxleZ(Rigidbody rb, AxleInfo a, VehicleKind kind)
        {
            if (kind != VehicleKind.Car)
            {
                if (!Used(a.leftWheel)) return WheelFromCom(rb, a.rightWheel).z;
                if (!Used(a.rightWheel)) return WheelFromCom(rb, a.leftWheel).z;
            }
            return (WheelFromCom(rb, a.leftWheel).z + WheelFromCom(rb, a.rightWheel).z) / 2f;
        }

        /// <summary>Null when the mod drives this car, else why not.</summary>
        public static string Check(PlayerVehicleRoadMovement move)
        {
            if (move.GetType() != typeof(PlayerVehicleRoadMovement)) return "its own movement class";
            var rb = move.GetComponent<Rigidbody>();
            var axles = move.GetAxleInfos();
            if (!rb || axles == null || axles.Count < 2) return "fewer than 4 wheels";
            var kind = KindOf(move);
            bool steersAhead = false;
            foreach (var a in axles)
            {
                if (!a.leftWheel || !a.rightWheel) return "fewer than 4 wheels";
                if (kind == VehicleKind.Car && Mathf.Abs(WheelFromCom(rb, a.leftWheel).x - WheelFromCom(rb, a.rightWheel).x) < MinTrack) return "an axle narrower than 0.9 m";
                if (a.bInvertSteering) return "inverted steering";
                if (a.bSteering && AxleZ(rb, a, kind) > 0f) steersAhead = true;
            }
            if (!steersAhead) return "no steering axle ahead of the centre of mass";
            if (CarSession.DefaultTopSpeed(move) <= MaxSlowTopMph) return "top speed of 35 mph or less";
            if (move.GetComponentInChildren<PlayerTank>()) return "a tank";
            if (move.GetComponentInChildren<PlayerVehicleDreamSofa>()) return "the dream sofa";
            if (move.GetComponentInChildren<PlayerVehicleTrailerControl>()) return "a trailer";
            return null;
        }

        /// <summary>The class of a car Check let through. Wheelbase as in CarSession.</summary>
        public static VehicleClass ClassOf(PlayerVehicleRoadMovement move)
        {
            var kind = KindOf(move);
            if (kind == VehicleKind.Bike) return VehicleClass.Bikes;
            if (kind == VehicleKind.ThreeWheeler) return VehicleClass.ThreeWheeler;
            var rb = move.GetComponent<Rigidbody>();
            float front = float.MinValue, least = float.MaxValue, rear = 0f;
            int rears = 0;
            foreach (var a in move.GetAxleInfos())
            {
                float z = AxleZ(rb, a, kind);
                least = Mathf.Min(least, z);
                if (a.bSteering) front = Mathf.Max(front, z); else { rear += z; rears++; }
            }
            return ClassTuning.Of(rb.mass, front - (rears > 0 ? rear / rears : least), CarSession.MaxAngle(move));
        }

        public static bool IsTowing(PlayerVehicleRoadMovement move)
        {
            var connector = move.GetComponentInChildren<PlayerVehicleTrailerConnector>();
            return connector && connector.GetConnectedVehicle() != null;
        }
    }
}
