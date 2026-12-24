using System;

namespace VehicleHandling
{
    /// <summary>The share of our help on a vehicle's body: none while another mod holds it, then back to all of it over half a second.
    /// Exactly 1 for a vehicle that was never held.</summary>
    internal sealed class HandBack
    {
        public const float Over = 0.5f;     // s
        public float Share { get; private set; } = 1f;

        public float Step(bool held, float dt) => Share = held ? 0f : Share >= 1f ? 1f : Math.Min(1f, Share + dt / Over);
    }
}
