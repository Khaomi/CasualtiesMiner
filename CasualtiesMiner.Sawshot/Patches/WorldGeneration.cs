using HarmonyLib;

namespace CasualtiesMiner.Sawshot.Patches;

[HarmonyPatch]
internal static class WorldGenerationPatches
{
    public static int? DebugLayer { get; set; }

    [HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.Start))]
    [HarmonyPrefix]
    private static void SetDebugLayer(WorldGeneration __instance)
    {
        if (DebugLayer.HasValue)
        {
            __instance.debugStartDepth = DebugLayer.Value;
        }
    }
}