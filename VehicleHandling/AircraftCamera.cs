using System;

namespace VehicleHandling
{
    /// <summary>Camera angles behind an aircraft: the heading trails, the player's own look is kept on top and fades out again.
    /// System only, unit tested. The horizon stays level: the game's camera never rolls.</summary>
    internal sealed class AircraftCamera
    {
        public const float PlaneRest = 10f, HelicopterRest = 15f;      // degrees down
        public const float NoseShare = 0.5f;                           // of the climb or dive angle, planes only
        public const float LookHold = 2f, LookBack = 0.35f;            // s before the look fades, and its time constant
        public const float HoverSpeed = 5f;                            // m/s, a slower helicopter never re-centres
        public const float LowHeight = 30f;                            // m, a descending plane keeps the player's tilt below this

        private readonly CameraHeading _heading = new CameraHeading();
        private float _follow, _path, _lookYaw, _lookPitch, _sinceLook, _yaw, _pitch;
        private bool _running;
        private const float Settle = 1.5f, SettleLag = 1.2f;           // s after Take in which the heading comes round slowly, and its smooth time at the start
        private float _settle;

        public void Reset() { _running = false; _settle = 0f; _heading.Reset(); }

        /// <summary>The view stood still while something else turned the craft: go on from the view as it is.</summary>
        public void Take(float yaw, float pitch, bool plane)
        {
            _running = true; _heading.Reset();
            _follow = _yaw = yaw; _path = _lookYaw = 0f;
            _pitch = pitch; _lookPitch = pitch - (plane ? PlaneRest : HelicopterRest);
            _sinceLook = 0f; _settle = Settle;
        }

        /// <summary>One frame. yaw and pitch: the game's camera angles, with the player's look of last frame in them; replaced by this frame's.</summary>
        /// <param name="craftYaw">Where the craft points.</param>
        /// <param name="climbAngle">Degrees of the flight path, up positive.</param>
        /// <param name="looking">The player moves the view in this frame.</param>
        /// <param name="sideView">The game shows a side or rear view: it overwrites the heading.</param>
        public void Step(ref float yaw, ref float pitch, float craftYaw, float climbAngle, float speed, float height, float vy,
            bool plane, bool looking, bool sideView, float smoothTime, float dt)
        {
            float rest = plane ? PlaneRest : HelicopterRest;
            if (!_running)
            {
                _running = true;
                _heading.Reset();
                _follow = craftYaw; _path = 0f; _lookYaw = _lookPitch = 0f; _sinceLook = LookHold;
            }
            else
            {
                if (!sideView) _lookYaw = CameraHeading.Wrap(_lookYaw + CameraHeading.Wrap(yaw - _yaw));
                _lookPitch += pitch - _pitch;
            }
            if (dt > 0f)
            {
                _sinceLook = looking ? 0f : _sinceLook + dt;
                if (_settle > 0f) { smoothTime = Math.Max(smoothTime, SettleLag * _settle / Settle); _settle -= dt; }
                _follow = smoothTime <= 0.01f ? craftYaw : _heading.Step(_follow, craftYaw, smoothTime, dt);
                float path = plane ? -NoseShare * Flight.Clamp(climbAngle, -40f, 40f) : 0f;
                _path += (path - _path) * (1f - (float)Math.Exp(-dt / Math.Max(0.1f, smoothTime)));
                if (_sinceLook >= LookHold && (plane || speed > HoverSpeed))
                {
                    float k = (float)Math.Exp(-dt / LookBack);
                    _lookYaw *= k;
                    if (!plane || height > LowHeight || vy > 2f) _lookPitch *= k;
                }
            }
            float tilt = rest + _path;
            if (plane && height < 15f) tilt = Math.Max(tilt, 3f);       // not under a plane that climbs away from the ground
            _yaw = yaw = HeadingHold.Positive(_follow + _lookYaw);
            _pitch = pitch = Flight.Clamp(tilt + _lookPitch, -85f, 85f);
            _lookPitch = _pitch - tilt;
        }
    }
}
