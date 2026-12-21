using HarmonyLib;
using UnityEngine.Rendering;

namespace SR2MP.Hosting;

/// <summary>Skip GPU decoration drawing only for an explicitly enabled host with no graphics device.</summary>
[HarmonyPatch(typeof(DecoInstanceManager), nameof(DecoInstanceManager.DrawDecoMeshes), new[] { typeof(float) })]
internal static class NullGraphicsDecorationPatch
{
    // SR2 1.3.0 otherwise attempts GPU instancing under -nographics. World simulation,
    // decoration state and all normal player rendering remain on their original paths.
    public static bool Prefix()
        => !HostRuntime.IsManagedHost || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
}
