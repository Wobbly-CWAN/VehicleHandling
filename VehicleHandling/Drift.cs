using System;

namespace VehicleHandling
{
    /// <summary>What others pushed a flying plane by. It rides beside the flight and is gone after about a second; the flight never sees it.</summary>
    internal sealed class Drift
    {
        public const float Ease = 0.35f, Least = 0.05f;     // s, m/s: the toolkit's own, so a push feels the same whoever flies
        public float X, Y, Z;
        public bool Any { get; private set; }

        public void Clear() { X = Y = Z = 0f; Any = false; }

        /// <summary>Once per step: eases what is left, then adds this step's push.</summary>
        public void Step(float x, float y, float z, float dt)
        {
            bool push = x != 0f || y != 0f || z != 0f;
            if (!Any && !push) return;
            float k = (float)Math.Exp(-dt / Ease);
            X *= k; Y *= k; Z *= k;
            if (X * X + Y * Y + Z * Z < Least * Least) X = Y = Z = 0f;
            X += x; Y += y; Z += z;
            Any = X != 0f || Y != 0f || Z != 0f;
        }
    }
}
