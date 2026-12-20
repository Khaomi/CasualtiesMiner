using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.Universal;

namespace CasualtiesMiner.Sawshot;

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
                "sawshot-area-start",
                "Set the start position for a screenshot",
                (_) =>
                {
                    var pos = Camera.main!.ScreenToWorldPoint(Input.mousePosition);
                    var block = WorldGeneration.world.WorldToBlockPos(pos);
                    Sawshot.Instance.PendingAreaShot = block;
                    ConsoleScript.instance.LogToConsole($"Set screenshot start position on tile ({block.x}, {block.y}).");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-area-end",
                "Set the start position for a screenshot",
                (_) =>
                {
                    var startBlock = Sawshot.Instance.PendingAreaShot;
                    
                    if (startBlock == null)
                    {
                        ConsoleScript.instance.LogToConsole($"Use sawshot-area-start first!");
                        return;
                    }
                    
                    var pos = Camera.main!.ScreenToWorldPoint(Input.mousePosition);
                    var endBlock = WorldGeneration.world.WorldToBlockPos(pos);
                    ConsoleScript.instance.LogToConsole($"Using ({endBlock.x}, {endBlock.y}) as end position.");
                    
                    Sawshot.Instance.TakeShotOfTileRange(startBlock.Value.x, startBlock.Value.y, endBlock.x, endBlock.y);
                    Sawshot.Instance.PendingAreaShot = null;
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-light",
                "Overrides the light level to use (between 0-1; 0 is pitch black, 0.12 is enough to see, 0.4 is bright, 0.7 is fullbright)",
                (args) =>
                {
                    if (args.Length != 2 || !float.TryParse(args[1], out var light) || light < 0 || light > 1)
                    {
                        ConsoleScript.instance.LogToConsole($"One argument needed (light level override).");
                        return;
                    }

                    Sawshot.Instance.LightLevel = light;
                    ConsoleScript.instance.LogToConsole($"Light override set to {light}.");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-layer",
                "Toggles screenshot rendering for a specific layer",
                (args) =>
                {
                    if (args.Length != 2)
                    {
                        ConsoleScript.instance.LogToConsole($"One argument needed (layer to toggle).");
                    }
                    else if (args[2] == "clear")
                    {
                        Sawshot.Instance.UsedLayers.Clear();
                        ConsoleScript.instance.LogToConsole($"All layers removed.");
                    }
                    else if (args[2] == "reset")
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
                    Sawshot.Instance.TakeShotOfTileRange(0, 0, (int)WorldGeneration.world.halfWidth * 2 - 1, (int)WorldGeneration.world.halfHeight * 2 - 1);
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-world-area",
                "Screenshot an area based on specific tile coordinates",
                (args) =>
                {
                    if (args.Length != 5)
                    {
                        ConsoleScript.instance.LogToConsole("4 args required (x1, y1, x2, y2)");
                        return;
                    }

                    var x1 = int.Parse(args[1]);
                    var y1 = int.Parse(args[2]);
                    var x2 = int.Parse(args[3]);
                    var y2 = int.Parse(args[4]);
                    
                    Sawshot.Instance.TakeShotOfTileRange(x1, y1, x2, y2);
                }, new Dictionary<int, List<string>>())
            );
        }
    }
}

public class Sawshot : MonoBehaviour
{
    public static Sawshot Instance { get; private set; } = null!;

    public float LightLevel { get; set; } = 0.12f;
    public Vector2Int? PendingAreaShot { get; set; }
    
    private readonly Harmony _harmony = new(Plugin.Id);
    
    // TODO: Hardcoded
    public HashSet<string> AllLayers { get; } = [
        "Default",
        "TransparentFX",
        //"Ignore Raycast",
        "Water",
        "UI",
        "Ground",
        "Item",
        "Limb",
        "Body",
        "Descriptor"
    ];
    public HashSet<string> UsedLayers { get; } = [];

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        
        _harmony.PatchAll();

        foreach (var layer in AllLayers)
            UsedLayers.Add(layer);
    }

    private void OnDestroy()
    {
        // Meh
        if (Instance == this)
            Instance = null!;
    }
    
    // Average tile is about 8x8
    
    const int TileToPixels = 8;

    public void TakeShotOfTileRange(int x1, int y1, int x2, int y2, bool transparent = false)
    {
        var xmin = Math.Min(x1, x2);
        var xmax = Math.Max(x1, x2);
        var ymin = Math.Min(y1, y2);
        var ymax = Math.Max(y1, y2);
        var width = xmax - xmin + 1;
        var height = ymax - ymin + 1;

        var topLeftCameraX = -(int)WorldGeneration.world.halfWidth + xmin;
        var topLeftCameraY = -(int)WorldGeneration.world.halfHeight + ymax + 1; // Account for the fact block pos coincides with bottom left corner
        
        var cameraWidth = width * TileToPixels;
        var cameraHeight = height * TileToPixels;

        var mainCamera = Camera.main!;
        var ppCamera = mainCamera.gameObject.GetComponent<PixelPerfectCamera>();
        
        GameObject sightLimiter = GameObject.Find("SightLimiter");

        var previousPos = mainCamera.transform.position;
        var previousOrthoSize = mainCamera.orthographicSize;
        var previousAspect = mainCamera.aspect;
        var previousCullMask = mainCamera.cullingMask;
        
        Texture2D? tex = null;
        RenderTexture? rTex = null;
        
        var lastSightActive = sightLimiter.activeSelf;
        var last = RenderTexture.active;
        var lastRefSizeX = ppCamera.refResolutionX;
        var lastRefSizeY = ppCamera.refResolutionY;
        var lastIntensity = WorldGeneration.world.ambientLight.intensity;
        var lastBackgroundColor = mainCamera.backgroundColor;
        
        try
        {
            mainCamera.transform.position = new Vector3(topLeftCameraX + width / 2f, topLeftCameraY - height / 2f, mainCamera.transform.position.z);
            mainCamera.orthographicSize = height / 2f;
            mainCamera.aspect = width / (float)height;

            if (transparent)
            {
                mainCamera.backgroundColor = new Color(1, 1, 1, 0);
            }

            // Won't render properly otherwise
            ppCamera.refResolutionX = cameraWidth;
            ppCamera.refResolutionY = cameraHeight;

            sightLimiter.SetActive(false);

            WorldGeneration.world.ambientLight.intensity = LightLevel;
            
            mainCamera.cullingMask = LayerMask.GetMask(UsedLayers.ToArray());
            
            foreach (var chunk in WorldGeneration.world.renderChunks)
            {
                chunk.enabled = true;
            }
            
            rTex = new RenderTexture(
                cameraWidth,
                cameraHeight,
                16, 
                RenderTextureFormat.ARGB32);
            
            mainCamera.pixelRect = new Rect(0, 0, rTex.width, rTex.height);

            mainCamera.targetTexture = rTex;
            mainCamera.ResetWorldToCameraMatrix(); // Since we fucked up the matrices by doing CopyFrom
            mainCamera.Render();
            mainCamera.targetTexture = null;
            
            RenderTexture.active = rTex;
            tex = new Texture2D(rTex.width, rTex.height, TextureFormat.ARGB32, false);
            tex.ReadPixels(new Rect(0, 0, rTex.width, rTex.height), 0, 0);

            var bytes = tex.EncodeToPNG();

            var path = "sawshot.png";
            File.WriteAllBytes(path, bytes);
            ConsoleScript.instance.LogToConsole($"Saved to {Path.GetFullPath(path)}");
            Plugin.Logger.LogInfo($"Saved to {Path.GetFullPath(path)}");
        }
        finally
        {
            WorldGeneration.world.UpdateChunkVisibility();
            RenderTexture.active = last;
            WorldGeneration.world.ambientLight.intensity = lastIntensity;
            mainCamera.transform.position = previousPos;
            mainCamera.orthographicSize = previousOrthoSize;
            mainCamera.aspect = previousAspect;
            mainCamera.cullingMask = previousCullMask;
            mainCamera.backgroundColor = lastBackgroundColor;
            ppCamera.refResolutionX = lastRefSizeX;
            ppCamera.refResolutionY = lastRefSizeY;
            mainCamera.ResetWorldToCameraMatrix(); // Just in case
            Destroy(rTex);
            Destroy(tex);
            sightLimiter.SetActive(lastSightActive);
        }
    }
}