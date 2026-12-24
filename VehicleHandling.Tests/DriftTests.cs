using System;

namespace VehicleHandling
{
    internal static class DriftTests
    {
        public static void Run(Action<bool, string> check)
        {
            var d = new Drift();
            for (int i = 0; i < 100000; i++) d.Step(0f, 0f, 0f, 1f / 60f);
            check(!d.Any && d.X == 0f && d.Y == 0f && d.Z == 0f, "drift: nothing without a push");

            foreach (var dt in new[] { 1f / 30f, 1f / 60f, 1f / 120f })
            {
                d = new Drift();
                int second = (int)(1f / dt + .5f);
                double path = 0; float after = 0; int gone = -1;
                for (int i = 0; i < 5 * second; i++)
                {
                    d.Step(i == 0 ? 10f : 0f, 0f, 0f, dt);
                    path += d.X * dt;
                    if (i == second) after = d.X;
                    if (gone < 0 && !d.Any) gone = i;
                }
                double want = 10 * dt / (1 - Math.Exp(-dt / 0.35));
                check(after >= 0.5f && after <= 0.7f, $"drift at dt {dt}: {after} m/s of 10 left after 1 s");
                check(gone >= 0 && gone * dt <= 3f && d.X == 0f && d.Y == 0f && d.Z == 0f, $"drift at dt {dt}: exactly 0 within 3 s (step {gone})");
                check(Math.Abs(path - want) <= 0.01 * want, $"drift at dt {dt}: path {path}, want {want}");
            }

            // a push rides beside the flight: the flight's speed doesn't see it while the attitude is the same
            var t = FlightTuning.Of(FlightFeel.Middle, 10f, 50f, 50f, 20f);
            PlanePass Flown()
            {
                var p = new PlanePass();
                p.Arrive(1f, 0f, 100f, 0f, 30f, 1f / 60f);
                p.Choose(new PlaneNow { Dt = 1f / 60f, Speed = 30f, Acceleration = 10f, Top = 50f, Vz = 30f, Height = float.MaxValue, Tuning = t });
                return p;
            }
            var calm = Flown(); var pushed = Flown();
            check(calm.Mode == FlightMode.Fly && pushed.Mode == FlightMode.Fly, "drift: the planes are flown");
            bool same = true, carried = false;
            for (int i = 0; i < 180; i++)
            {
                float push = i == 10 ? 10f : 0f;
                var a = calm.Fly(t, 1f, 1f, -5f, 0f, float.MaxValue, false, calm.Flight.Speed, -5f, 0f, -19.62f, 0f, 0f, 0f, 1f / 60f);
                var b = pushed.Fly(t, 1f, 1f, -5f, 0f, float.MaxValue, false, pushed.Flight.Speed, -5f, 0f, -19.62f, push, push, push, 1f / 60f);
                same &= BitConverter.SingleToInt32Bits(calm.Flight.Speed) == BitConverter.SingleToInt32Bits(pushed.Flight.Speed)
                    && BitConverter.SingleToInt32Bits(a.Speed) == BitConverter.SingleToInt32Bits(b.Speed);
                if (i == 10) carried = b.Vx - a.Vx > 9.9f && b.Vy - a.Vy > 9.9f && b.Vz - a.Vz > 9.9f;
            }
            check(same, "drift: a push changes the flight's speed by nothing");
            check(carried && !pushed.Drift.Any, "drift: the push is in the velocity and gone later");
        }
    }
}
