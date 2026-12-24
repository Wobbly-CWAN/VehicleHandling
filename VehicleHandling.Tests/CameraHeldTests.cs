// The view behind an aircraft while something else has switched its controls off and tumbles it: it stands still, then goes on from where it is.
using System;
using VehicleHandling;

internal static class CameraHeldTests
{
    public static void Run(Action<bool, string> check)
    {
        foreach (bool plane in new[] { true, false })
            foreach (float dt in new[] { 1 / 60f, 1 / 144f })
                foreach (float craft in new[] { 20f, 100f, 200f, 359f })
                {
                    var c = new AircraftCamera(); float yaw = 10f, pitch = 25f, last = yaw, lastPitch = pitch, peak = 0f, peakPitch = 0f;
                    string n = $"camera after a throw, {(plane ? "plane" : "helicopter")}, {1 / dt:F0} fps, craft at {craft}: ";
                    c.Take(yaw, pitch, plane);
                    c.Step(ref yaw, ref pitch, craft, 0, 20, 60, 0, plane, false, false, .3f, dt);
                    check(Math.Abs(CameraHeading.Wrap(yaw - last)) < 2f && Math.Abs(pitch - lastPitch) < 0.1f, n + $"no jump, {CameraHeading.Wrap(yaw - last):F2} and {pitch - lastPitch:F2}");
                    for (float t = 0; t < 6f; t += dt)
                    {
                        c.Step(ref yaw, ref pitch, craft, 0, 20, 60, 0, plane, false, false, .3f, dt);
                        peak = Math.Max(peak, Math.Abs(CameraHeading.Wrap(yaw - last)) / dt); peakPitch = Math.Max(peakPitch, Math.Abs(pitch - lastPitch) / dt); last = yaw; lastPitch = pitch;
                    }
                    check(peak < 220f && peakPitch < 60f, n + $"turns back calmly, {peak:F0} and {peakPitch:F0} deg/s");
                    check(Math.Abs(CameraHeading.Wrap(yaw - craft)) < 1f && Math.Abs(pitch - (plane ? AircraftCamera.PlaneRest : AircraftCamera.HelicopterRest)) < 1f, n + $"ends behind it, {yaw:F1} and {pitch:F1}");
                }
        // a look around during the throw is kept as the start, not thrown away
        var k = new AircraftCamera(); float y = 300f, p = -40f; k.Take(y, p, true); k.Step(ref y, ref p, 300f, 0, 20, 60, 0, true, false, false, .3f, 1 / 60f);
        check(Math.Abs(y - 300f) < 0.5f && Math.Abs(p + 40f) < 0.5f, $"camera after a throw: starts at the player's view, {y:F1} and {p:F1}");
    }
}
