using HarmonyLib;

namespace CasualtiesMiner.Sawshot.Patches;

[HarmonyPatch]
internal static class TalkerPatches
{
    public static bool AllowTalking { get; set; } = true;
    
    [HarmonyPatch(typeof(Talker), nameof(Talker.Talk), typeof(List<string>), typeof(Limb), typeof(bool), typeof(bool))]
    [HarmonyPrefix]
    private static bool NoTalking() => AllowTalking;
}