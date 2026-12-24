using ModdingToolkit;
using UnityEngine;

namespace VehicleHandling
{
    /// <summary>Whether another mod says it is holding a body. Known only on the PC that made the claim. Never throws.</summary>
    internal static class Claims { public static bool On(Rigidbody body) => ModPhysics.IsClaimed(body); }
}
