// Formulas for bikes and the three-wheeler. System only (no UnityEngine): the tests link this file.
// Units: m, s, rad, kg; steering, roll and lean are degrees. Roll as Unity's z angle: positive = top to the left.
using System;

namespace VehicleHandling
{
    internal static class NarrowMath
    {
        // bikes
        public const float RollSpring = 5f, RollDamping = 16f;      // rad/s2 per degree, 1/s; the spring includes the game's own (Scooter.cs)
        public const float LeanShare = 0.45f;                        // of the lean a real bike needs for the turn asked for
        public const float RocketBikeLean = 6f, FullLean = 22f;      // its fins touch the ground at 12 degrees
        public const float MaxRollError = 45f;
        // three-wheeler
        public const float ForceDepth = 0.60f, ThreeRollDamping = 2f;
        public const float TiltStart = 8f, TiltFull = 14f, TiltShare = 0.2f;     // degrees leaning out; share of the steering left
        // the scooter's rider sits level with its middle, so its rear wheel is light: at 22 degrees a full flick spins it
        public const float ScooterLean = 16f;
        // steering further into a slide: all of it up to SlideStart degrees of rear slip, SlideSteer of it from SlideRange further on.
        // Quick left-right-left at top speed takes load off the rear wheel at every change, and the swing grew until the bike spun
        public const float SlideStart = 8f, SlideRange = 8f, SlideSteerDefault = 0.2f;
        public const float SlideHandbrake = 35f, SlideReturn = 40f;  // degrees; degrees per second: a handbrake slide keeps its steering
        public static float SlideSteer = SlideSteerDefault;          // only the test plugin changes it: 1 is the behaviour before
        // both wheels in the air for AirWait seconds: the nose turns back to the way the bike flies. It took off turning, went on turning in the
        // air and landed sideways, which spun it. Small hops are shorter than AirWait, and a turn on the ground never gets here
        public const float AirWait = 0.055f, AirFull = 4f, AirRate = 10f, AirMost = 12f;      // s; degrees at which it works fully; 1/s; rad/s2
        public static bool AirHelp = true;                           // only the test plugin changes it
        // brakes, both
        public const float Rider = 24f;                              // kg
        public const float EaseFull = 0.5f, EaseReturn = 3f, EaseSlip = 8f;      // share of the grip; 1/s; degrees
        public const float RearShareTurning = 0.3f;
        // the game pushes any vehicle tilted 5 degrees or more, under 25 mph, with 10 m/s2 (a hill start)
        public const float HillTilt = 5f, HillMph = 25f, HillPush = 10f;

        private static float ToRad(float deg) => deg / HandlingMath.Deg;

        /// <summary>Steering angle limits. today: the game's lock at this speed; accel: the sideways acceleration full steering may ask for.</summary>
        public static float Lock(float maxAngle, float wheelbase, float v, float accel) =>
            Math.Min(maxAngle * HandlingMath.Clamp(1f - v * HandlingMath.Mph / 100f, 0.2f, 1f), wheelbase * accel / Math.Max(v * v, 1f) * HandlingMath.Deg);

        /// <summary>Three-wheeler: steering asks for less once the car leans out of the turn, so a lifted wheel comes down again. roll: + = top to the left.</summary>
        public static float TiltEase(float roll, float steering)
        {
            float outward = steering > 0f ? roll : steering < 0f ? -roll : 0f;
            return 1f - (1f - TiltShare) * HandlingMath.Clamp((outward - TiltStart) / (TiltFull - TiltStart), 0f, 1f);
        }

        /// <summary>From how many degrees of rear slip steering further into the slide eases off.</summary>
        public static float SlideFrom(float from, bool handbrake, float dt) => handbrake ? SlideHandbrake : Math.Max(SlideStart, from - SlideReturn * dt);

        /// <summary>Bikes: share of the steering left. b: rear slip (rad), + = the rear slides to the right, which left steering makes worse.</summary>
        public static float SlideEase(float steering, float b, float vz, float from)
        {
            if (steering * b >= 0f || vz <= 0f) return 1f;
            return 1f - (1f - SlideSteer) * HandlingMath.Clamp((Math.Abs(b) * HandlingMath.Deg - from) / SlideRange, 0f, 1f);
        }

        /// <summary>Bikes in the air: yaw acceleration (rad/s2) that brings the nose back to the way it flies. vx, vz: speed across and along the bike.</summary>
        public static float AirYaw(float vx, float vz, float yaw)
        {
            float v = (float)Math.Sqrt(vx * vx + vz * vz);
            if (!AirHelp || vz <= 0f || v <= 3f) return 0f;
            float off = (float)Math.Atan2(vx, vz), share = Math.Min(1f, Math.Abs(off) * HandlingMath.Deg / AirFull);
            return HandlingMath.Clamp(share * (AirRate * AirRate * off - 2f * AirRate * yaw), -AirMost, AirMost) * Math.Min(1f, (v - 3f) / 3f);
        }

        /// <summary>Sideways acceleration of the turn the front wheel asks for, + = right, never more than the grip.</summary>
        public static float TurnAsked(float v, float steerDeg, float wheelbase, float grip) =>
            HandlingMath.Clamp(v * v * (float)Math.Tan(ToRad(steerDeg)) / wheelbase, -grip, grip);

        /// <summary>The roll to lean into that turn.</summary>
        public static float LeanTarget(float turnAsked, float gravity, float maxLean) =>
            -Math.Sign(turnAsked) * Math.Min(maxLean, LeanShare * (float)Math.Atan(Math.Abs(turnAsked) / gravity) * HandlingMath.Deg);

        /// <summary>How fast a bike leans over, degrees per second.</summary>
        public static float LeanRate(Preset feel) => feel == Preset.Light ? 130f : feel == Preset.Heavy ? 80f : 100f;

        /// <summary>Roll acceleration (rad/s2 about the forward axis) to add to the game's own -gameSpring x roll.
        /// forwardUp: how far the nose points up or down, as the y of the forward direction. Fades out for a bike on its side or on end,
        /// so picking it up stays the game's.</summary>
        public static float RollAccel(float roll, float target, float rollRate, float gameSpring, float forwardUp)
        {
            float fade = HandlingMath.Clamp((75f - Math.Abs(roll)) / 15f, 0f, 1f) * HandlingMath.Clamp((0.85f - Math.Abs(forwardUp)) / 0.15f, 0f, 1f);
            return fade * (gameSpring * roll - RollSpring * HandlingMath.Clamp(roll - target, -MaxRollError, MaxRollError) - RollDamping * rollRate);
        }

        /// <summary>0: brake at full strength; 1: as in a hard turn. Eases off at once, comes back over 1/EaseReturn s.</summary>
        public static float Ease(float ease, float turnAsked, float yaw, float v, float grip, float slipRad, float dt)
        {
            float use = Math.Max(Math.Abs(turnAsked), Math.Abs(yaw) * v) / grip;
            float now = Math.Abs(slipRad) * HandlingMath.Deg > EaseSlip ? 1f : Math.Min(1f, use / EaseFull);
            return Math.Max(now, ease - EaseReturn * dt);
        }

        /// <summary>turning: brake left in a hard turn, 0-1. restLoad: kg on this wheel standing still, without the rider.</summary>
        public static float BrakeTorque(float game, float level, float restLoad, float mass, float radius, float peak, float turning, float ease, bool rear, float mu, float gravity)
        {
            float p = Math.Min(peak * (1f + (turning - 1f) * ease), 0.82f * mu * gravity);
            float share = rear ? 1f + (RearShareTurning - 1f) * ease : 1f;
            return Math.Min(game, level * restLoad * (1f + Rider / mass) * radius * p * share);
        }

        /// <summary>Kg on the front axle; zf and zr relative to the centre of mass.</summary>
        public static float FrontLoad(float mass, float zf, float zr) => mass * -zr / (zf - zr);

        /// <summary>Three wheels, one in front: metres sideways from the centre of mass to the line it tips over.</summary>
        public static float TipHalf(float xf, float zf, float xLeft, float zLeft, float xRight, float zRight)
        {
            float left = xf + (xLeft - xf) * zf / (zf - zLeft), right = xf + (xRight - xf) * zf / (zf - zRight);
            return Math.Max(0.05f, Math.Min(Math.Abs(left), Math.Abs(right)));
        }

        /// <summary>The hill push the game adds this step for the sideways tilt alone (m/s2 forward); the caller takes it back.</summary>
        public static float FalseHillPush(float speedMph, float torqueAsked, bool handbrake, float topMph, float tiltDeg, float forwardUp)
        {
            if (Math.Abs(speedMph) > HillMph || Math.Abs(torqueAsked) <= 1f || handbrake || topMph < HillMph || tiltDeg < HillTilt) return 0f;
            return Math.Abs(Math.Asin(HandlingMath.Clamp(forwardUp, -1f, 1f))) * HandlingMath.Deg < HillTilt ? HillPush * Math.Sign(torqueAsked) : 0f;
        }
    }
}
