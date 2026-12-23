using System;

namespace VehicleHandling
{
    /// <summary>The camera's heading behind a car: a critically damped spring, stepped exactly, so the frame rate doesn't matter.
    /// System only, unit tested.</summary>
    internal sealed class CameraHeading
    {
        public const float FullLag = 0.4f;          // smooth time at 100%, seconds
        public const float MaxTrail = 40f;          // degrees, once the camera has caught up
        private const float TurnedAround = 90f;     // further off than this isn't lag (after reversing, or over a flip)

        private float _speed;                       // deg/s
        private bool _caughtUp;

        public static float SmoothTime(float lagPercent) => FullLag * lagPercent / 100f;

        /// <summary>To -180..180.</summary>
        public static float Wrap(float degrees)
        {
            degrees %= 360f;
            return degrees > 180f ? degrees - 360f : degrees < -180f ? degrees + 360f : degrees;
        }

        /// <summary>The player or a side view moved the heading: start from rest.</summary>
        public void Stop() => _speed = 0f;

        public void Reset() { _speed = 0f; _caughtUp = false; }

        /// <summary>The heading after dt seconds, 0..360.</summary>
        public float Step(float heading, float target, float smoothTime, float dt)
        {
            if (dt <= 0f || smoothTime <= 0f) return heading;
            float e = Wrap(heading - target), w = 2f / smoothTime;
            float k = (_speed + w * e) * dt, x = (float)Math.Exp(-w * dt);
            _speed = (_speed - w * k) * x;
            e = (e + k) * x;
            float off = Math.Abs(e);
            if (off <= MaxTrail) _caughtUp = true;
            else if (off > TurnedAround) _caughtUp = false;
            else if (_caughtUp) e = Math.Sign(e) * MaxTrail;
            float y = (target + e) % 360f;
            return y < 0f ? y + 360f : y;
        }
    }
}
