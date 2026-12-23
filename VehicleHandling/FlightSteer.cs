using System;

namespace VehicleHandling
{
    // System only, unit tested. Runs on the pilot's own PC and turns stick or keys into the two angles the game sends to the host.
    // The host needs to know nothing about it: a pilot who steers with the view sends the same two angles.

    /// <summary>A heading that turns at a set rate. What is sent runs ahead by the craft's own lag, so the nose follows the heading exactly.</summary>
    internal sealed class HeadingHold
    {
        private const float Lead = 0.85f;     // of the lag: a little less than exact, so a released turn doesn't swing back
        private float _stick;
        private bool _started;
        public float Heading { get; private set; }
        public float Stick => _stick;

        public void Reset() { _stick = 0f; _started = false; }

        /// <param name="stick">-1..1, right positive.</param>
        /// <param name="rate">Degrees per second at full stick.</param>
        /// <param name="lag">Seconds the nose trails what is sent.</param>
        /// <param name="free">False while the craft can't turn (standing still): the heading stays the craft's.</param>
        /// <param name="letGo">Seconds the turn takes to fade once the stick or key goes back. A key already fades by itself, over a third of a second.</param>
        /// <returns>The angle to send, 0..360.</returns>
        public float Step(float stick, float yaw, float rate, float lag, bool free, float dt, float letGo = 0.12f)
        {
            _stick += (Flight.Clamp(stick, -1f, 1f) - _stick) * (1f - (float)Math.Exp(-dt / (Math.Abs(stick) < Math.Abs(_stick) ? letGo : 0.12f)));
            if (Math.Abs(_stick) < 0.005f) _stick = 0f;
            if (!_started || !free) { Heading = yaw; _started = true; }
            float turn = _stick * rate;
            float off = CameraHeading.Wrap(Heading + turn * dt - yaw), most = 10f + 0.5f * rate;
            Heading = Positive(yaw + Flight.Clamp(off, -most, most));
            return Positive(Heading + turn * lag * Lead);
        }

        public static float Positive(float a) { a %= 360f; return a < 0f ? a + 360f : a; }
    }

    internal struct PlaneView      // what the pilot's PC sees of the plane
    {
        public float Yaw, Pitch, Speed, Vy, Y;
        public float LiftSpeed, TopSpeed, TurnSetting;   // the plane's own values; LiftSpeed as in FlightTuning
        public float Height;                             // above flat ground straight below, else float.MaxValue
        public float LandHeight;                         // the same, but for a plane that floats water counts too
        public bool OnGround, InWater;
    }

    internal sealed class PlaneSteer
    {
        public const float NoseUp = 25f, NoseDown = 25f, TurnRate = 40f, LetGo = 0.03f;
        // Level flight: degrees of nose per metre off the height, per m/s of climb, and per metre and second. Trim: where it starts; a seated pilot pulls the nose down about half a degree .
        public const float HoldPerMetre = 0.8f, HoldPerSpeed = 0.9f, HoldBuild = 0.5f, Most = 4f, FirstTrim = -0.5f;

        public readonly HeadingHold Turn = new HeadingHold();
        private float _climb, _trim = FirstTrim, _y0, _lastVy, _wait;
        private bool _holding;
        public float OutPitch, OutYaw;

        public void Reset() { Turn.Reset(); _climb = _lastVy = _wait = 0f; _trim = FirstTrim; _holding = false; }

        /// <summary>Full-stick turn in degrees per second: fastest at cruising speed, less when slow (65%) and a little less when very fast (76% at 100 m/s: the air races turn up to 36 there).</summary>
        public static float Rate(float speed, float lift) => speed < 1.75f * lift
            ? Flight.Lerp(0.65f, 1f, Flight.Clamp((speed - lift) / (0.75f * lift), 0f, 1f)) * TurnRate
            : TurnRate * Math.Min(1f, (float)Math.Pow(50f / Math.Max(1f, speed), 0.4));

        /// <param name="turn">-1..1, right positive.</param>
        /// <param name="climb">-1..1, up positive.</param>
        public void Step(in PlaneView v, float turn, float climb, float throttle, float turnPercent, bool landingHelp, float dt)
        {
            float lag = 0.5f / Math.Max(0.25f, v.TurnSetting);
            OutYaw = Turn.Step(turn, v.Yaw, Rate(v.Speed, v.LiftSpeed) * turnPercent / 100f, lag, v.Speed > 1f, dt, LetGo);

            _climb += (Flight.Clamp(climb, -1f, 1f) - _climb) * (1f - (float)Math.Exp(-dt / 0.15f));
            float pitch;
            if (climb == 0f && Math.Abs(_climb) < 0.05f)
            {
                // Hands off: level. Not close above something: there the take-off rule below has the nose.
                bool cruising = throttle >= 0f && v.Speed > 1.25f * v.LiftSpeed && !v.OnGround && !v.InWater && !(throttle > 0f && v.Height < 5f);
                // The height to keep is the one where the climb or descent has ended by itself. Taken any sooner, the plane would come back to it, a visible sink after every take-off.
                // A climb that doesn't end (2 s with a level nose) is a host without the mod: its planes climb a little. The trim takes that out.
                _wait = cruising && !_holding && Math.Abs(v.Vy) < 2.5f && Math.Abs(v.Pitch) < 3f ? _wait + dt : 0f;
                if (!cruising) _holding = false;
                else if (!_holding && (Math.Abs(v.Vy) < 0.3f || v.Vy * _lastVy < 0f || _wait > 2f)) { _holding = true; _y0 = v.Y; }
                if (_holding && Math.Abs(v.Y - _y0) > 15f) _holding = false;
                float off = _holding ? v.Y - _y0 : 0f;
                if (Math.Abs(off) < 3f) _trim = Flight.Clamp(_trim + off * HoldBuild * dt, -Most, Most);
                pitch = cruising ? _trim + Flight.Clamp(off * HoldPerMetre + v.Vy * HoldPerSpeed, -Most, Most) : Math.Max(0f, _trim);
            }
            else { _holding = false; pitch = -_climb * (_climb > 0f ? NoseUp : NoseDown); }

            if (throttle > 0f && climb >= 0f && v.Height < 5f && v.Speed > v.LiftSpeed) pitch = Math.Min(pitch, -FlightTuning.TakeOffNose);
            if (landingHelp) pitch = Math.Min(pitch, Flight.SteepestNose(v.Speed, 0f, v.LandHeight));
            _lastVy = v.Vy;
            OutPitch = pitch;
        }
    }

    internal sealed class HelicopterSteer
    {
        public const float TurnRate = 55f, Lean = 0.6f, LeanFullAt = 20f;

        public readonly HeadingHold Turn = new HeadingHold();
        public float OutYaw, OutSide;

        public void Reset() => Turn.Reset();

        /// <param name="easing">The helicopter's own rotationSpeed.</param>
        /// <param name="frequency">Its rotationTargetFrequency.</param>
        public void Step(float yaw, float speed, bool flying, float turn, float slide, float turnPercent, float easing, float frequency, float dt)
        {
            float lag = 1f / Math.Max(0.25f, easing) + 0.5f / Math.Max(1f, frequency);
            OutYaw = Turn.Step(turn, yaw, TurnRate * turnPercent / 100f, lag, flying, dt);
            OutSide = Flight.Clamp(slide + Lean * Turn.Stick * Flight.Clamp(speed / LeanFullAt, 0f, 1f), -1f, 1f);
        }
    }
}
