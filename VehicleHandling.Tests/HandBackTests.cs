using System;

namespace VehicleHandling
{
    internal static class HandBackTests
    {
        private static int Bits(float x) => BitConverter.SingleToInt32Bits(x);

        public static void Run(Action<bool, string> check)
        {
            var h = new HandBack();
            bool one = h.Share == 1f;
            for (int i = 0; i < 100000; i++) one &= Bits(h.Step(false, 1f / 60f)) == Bits(1f);
            check(one, "hand back: a vehicle never held gets exactly 1");

            foreach (var dt in new[] { 1f / 30f, 1f / 60f, 1f / 120f })
            {
                h = new HandBack();
                check(h.Step(true, dt) == 0f && h.Share == 0f, $"hand back: none at once when held, dt {dt}");
                bool rises = true; float last = 0f; int full = 0;
                for (int i = 1; i <= 200 && full == 0; i++)
                {
                    float share = h.Step(false, dt);
                    rises &= share > last; last = share;
                    if (share == 1f) full = i;
                }
                check(rises && Math.Abs(full * dt - 0.5f) <= dt + 1e-5f, $"hand back: rises to exactly 1 after {full * dt} s, dt {dt}");
                h.Step(true, dt);
                for (int i = 0; i < (int)(0.25f / dt); i++) h.Step(false, dt);
                check(h.Share > 0f && h.Share < 1f && h.Step(true, dt) == 0f, $"hand back: held again halfway gives none, dt {dt}");
            }

            var r = new Random(7); var whole = new HandBack(); bool same = true;
            for (int i = 0; i < 1000; i++)
            {
                float x = (float)(r.NextDouble() * 200 - 100);
                same &= Bits(x * whole.Step(false, 1f / 60f)) == Bits(x);
            }
            check(same, "hand back: times the whole share changes no bit");
        }
    }
}
