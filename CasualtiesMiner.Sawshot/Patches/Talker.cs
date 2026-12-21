using HarmonyLib;

namespace CasualtiesMiner.Sawshot.Patches;

[HarmonyPatch]
internal static class TalkerPatches
{
    public static bool AllowTalking { get; set; } = true;
    
    [HarmonyPatch(typeof(Talker), nameof(Talker.Talk), typeof(List<string>), typeof(Limb), typeof(bool), typeof(bool))]
    [HarmonyPatch]
    private static bool NoTalking() => AllowTalking;
}