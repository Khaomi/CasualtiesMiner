using HarmonyLib;
using UnityEngine;

namespace CasualtiesMiner.Sawshot.Patches;

[HarmonyPatch]
internal static class ConsoleScriptPatches
{
    [HarmonyPatch(typeof(ConsoleScript), nameof(ConsoleScript.RegisterAllCommands))]
    [HarmonyWrapSafe]
    internal static class RegisterAllCommands
    {
        public static void Postfix()
        {
            ConsoleScript.Commands.Add(new Command(
                "sawshot-clearworld",
                "Regenerate a blank world",
                (_) =>
                {
                    ConsoleScript.instance.CheckForWorld();
                    Sawshot.Instance.StartCoroutine("ClearWorld");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-rendercarousel",
                "Renders all layers and all structures automatically. Make sure to use this in the main menu. This will take a while!",
                (_) =>
                {
                    if (PlayerCamera.main)
                        throw new Exception("Run this from the main menu!");
                    Sawshot.Instance.StartCoroutine("RenderCarousel");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-renderstructure",
                "Renders a specific structure by path. Make sure to use this in the main menu.",
                (args) =>
                {
                    if (PlayerCamera.main)
                        throw new Exception("Run this from the main menu!");
                    ConsoleScript.instance.CheckArgumentCount(args, 1);
                    Sawshot.Instance.StartCoroutine("RenderStructure", args[1]);
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-renderlayer",
                "Renders a specific layer (numbered from 0). Make sure to use this in the main menu.",
                (args) =>
                {
                    if (PlayerCamera.main)
                        throw new Exception("Run this from the main menu!");
                    ConsoleScript.instance.CheckArgumentCount(args, 1);
                    var layer = ConsoleScript.instance.ParseInt(args[1]);

                    if (layer < 0 || layer > 11)
                        throw new Exception("Layer should be between 0 and 11.");
                    
                    Sawshot.Instance.StartCoroutine("RenderLayer", layer);
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-spawnbuilding",
                "Spawn with extra logic for handling worldgen",
                (args) =>
                {
                    ConsoleScript.instance.CheckForWorld();
                    ConsoleScript.instance.CheckArgumentCount(args, 1);
                    Sawshot.Instance.SpawnBuildingAtPos(args[1], Camera.main!.ScreenToWorldPoint(Input.mousePosition), out _);
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-area-start",
                "Set the start position for a screenshot",
                (_) =>
                {
                    ConsoleScript.instance.CheckForWorld();
                    Sawshot.Instance.SetAresShotCursorStart();
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-area-end",
                "Set the start position for a screenshot",
                (_) =>
                {
                    ConsoleScript.instance.CheckForWorld();
                    Sawshot.Instance.SetAreaShotCursorEnd();
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-light",
                "Overrides the light level to use (between 0-1; 0 is pitch black, 0.12 is enough to see, 0.4 is bright, 0.7 is fullbright)",
                (args) =>
                {
                    ConsoleScript.instance.CheckArgumentCount(args, 1);
                    var light = ConsoleScript.instance.ParseFloat(args[1]);
                    light = Math.Clamp(light, 0, 1);

                    Sawshot.Instance.LightLevel = light;
                    ConsoleScript.instance.LogToConsole($"Light override set to {light}.");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-rendermode",
                "Sets the rendering mode to use (between 0 and 2, default is 1).",
                (args) =>
                {
                    ConsoleScript.instance.CheckArgumentCount(args, 1);
                    var mode = ConsoleScript.instance.ParseInt(args[1]);
                    mode = Math.Clamp(mode, 0, 2);

                    switch (mode)
                    {
                        case 0:
                            ConsoleScript.instance.LogToConsole($"ode set to Vanilla (only removes tiny elements).");
                            Sawshot.Instance.Settings.SetVanillaMode();
                            break;
                        case 1:
                            ConsoleScript.instance.LogToConsole($"Clear mode set to Default (lowers post processing, removes stuff like the Observer).");
                            Sawshot.Instance.Settings.SetDefaultRenderMode();
                            break;
                        case 2:
                            ConsoleScript.instance.LogToConsole($"Clear mode set to Structure (removes all post processing and backgrounds, crops resulting image).");
                            Sawshot.Instance.Settings.SetStructureRenderMode();
                            break;
                    }
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-noplayer",
                "Always hides the player during screenshots.",
                (_) =>
                {
                    Sawshot.Instance.Settings.NoPlayer = !Sawshot.Instance.Settings.NoPlayer;
                    ConsoleScript.instance.LogToConsole($"NoPlayer mode set to {Sawshot.Instance.Settings.NoPlayer}.");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-layer",
                "Toggles screenshot rendering for a specific layer",
                (args) =>
                {
                    ConsoleScript.instance.CheckArgumentCount(args, 1);
                    
                    if (args[1] == "clear")
                    {
                        Sawshot.Instance.UsedLayers.Clear();
                        ConsoleScript.instance.LogToConsole($"All layers removed.");
                    }
                    else if (args[1] == "reset")
                    {
                        Sawshot.Instance.UsedLayers.Clear();
                        foreach (var layer in Sawshot.Instance.AllLayers)
                            Sawshot.Instance.UsedLayers.Add(layer);
                        ConsoleScript.instance.LogToConsole($"Layers reset to initial state.");
                    }
                    else if (Sawshot.Instance.UsedLayers.Remove(args[1]))
                    {
                        ConsoleScript.instance.LogToConsole($"Layer {args[1]} removed.");
                    }
                    else if (Sawshot.Instance.AllLayers.Contains(args[1]))
                    {
                        Sawshot.Instance.UsedLayers.Add(args[1]);
                        ConsoleScript.instance.LogToConsole($"Layer {args[1]} added.");
                    }
                    else
                    {
                        ConsoleScript.instance.LogToConsole($"Layer {args[1]} does not exist.");
                    }
                    
                    ConsoleScript.instance.LogToConsole($"Current layers: {string.Join(',', Sawshot.Instance.UsedLayers)}.");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-world", 
                "Screenshot the entire map",
                (_) =>
                {
                    ConsoleScript.instance.CheckForWorld();
                    Sawshot.Instance.TakeShotOfTileRange(0, 0, (int)WorldGeneration.world.halfWidth * 2 - 1, (int)WorldGeneration.world.halfHeight * 2 - 1);
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-world-area",
                "Screenshot an area based on specific tile coordinates",
                (args) =>
                {
                    ConsoleScript.instance.CheckForWorld();
                    ConsoleScript.instance.CheckArgumentCount(args, 4);

                    var x1 = ConsoleScript.instance.ParseInt(args[1]);
                    var y1 = ConsoleScript.instance.ParseInt(args[2]);
                    var x2 = ConsoleScript.instance.ParseInt(args[3]);
                    var y2 = ConsoleScript.instance.ParseInt(args[4]);
                    
                    Sawshot.Instance.TakeShotOfTileRange(x1, y1, x2, y2);
                }, new Dictionary<int, List<string>>())
            );
        }
    }
}
