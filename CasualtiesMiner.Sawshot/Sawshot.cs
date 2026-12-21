using System.Collections;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.Universal;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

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
                "sawshot-clearworld",
                "Regenerate a blank world",
                (_) =>
                {
                    Sawshot.Instance.StartCoroutine("ClearWorld");
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-spawnbuilding",
                "Spawn with extra logic for handling worldgen",
                (args) =>
                {
                    var pos = Camera.main!.ScreenToWorldPoint(Input.mousePosition);
                    var block = WorldGeneration.world.WorldToBlockPos(pos);

                    var entity = Resources.Load<GameObject>(args[1]);

                    if (entity.GetComponentInChildren<Tilemap>() != null)
                    {
                        // GenMode to false so it updates
                        WorldGeneration.world.GenerateObjectAtPos(block, entity.transform.GetComponentInChildren<Tilemap>(), 1f, genMode: false);
                    }
                    
                    WorldGeneration.world.GenerateEntityAtPos(WorldGeneration.world.BlockToWorldPos(block), entity);
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-area-start",
                "Set the start position for a screenshot",
                (_) =>
                {
                    Sawshot.Instance.SetAresShotCursorStart();
                }, new Dictionary<int, List<string>>())
            );
            ConsoleScript.Commands.Add(new Command(
                "sawshot-area-end",
                "Set the start position for a screenshot",
                (_) =>
                {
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
                "sawshot-clearmode",
                "Removes a lot of post processing and edits image outputs, for use with building/structure screenshots.",
                (args) =>
                {
                    if (args.Length != 2 || !int.TryParse(args[1], out var value) || value < 0 || value > 2)
                    {
                        ConsoleScript.instance.LogToConsole($"One argument needed (mode, between 0 and 2).");
                        return;
                    }
                    
                    Sawshot.Instance.ClearMode = value;
                    ConsoleScript.instance.LogToConsole($"Clear mode set to {Sawshot.Instance.ClearMode}.");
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
    public int ClearMode { get; set; } = 1;

    public Camera ExtraCamera { get; private set; } = null!;
    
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

    public ConfigEntry<KeyCode> SawshotAreaBind { get; private set; } = null!;
    private Texture2D _cursor = null!;

    private void Awake()
    {
        SawshotAreaBind = Plugin.Config.Bind(
            "General",
            "SawshotAreaBind",
            KeyCode.LeftAlt,
            "Holding this button will toggle a cursor with which you can select the start / end areas for screenshots.");
        
        if (Instance == null)
            Instance = this;
        
        
        _cursor = new Texture2D(1, 1);
        if (!(TryReadAsset("sawshot-cursor", out var bytes) && _cursor.LoadImage(bytes)))
        {
            Plugin.Logger.LogWarning("Couldn't load cursor texture!");
        }
        
        _harmony.PatchAll();

        var newObj = new GameObject("ExtraCamera", typeof(Camera));
        newObj.transform.parent = gameObject.transform;

        ExtraCamera = newObj.GetComponent<Camera>();
        ExtraCamera.enabled = false;

        foreach (var layer in AllLayers)
            UsedLayers.Add(layer);
    }

    public IEnumerator ClearWorld()
    {
        WorldGeneration.world.StartCoroutine("Clear");
        yield return new WaitForSeconds(0.5f);
        yield return new WaitUntil(() => !WorldGeneration.world.generatingWorld);
        WorldGeneration.world.StartCoroutine("InstantiateWorld", false);
    }

    private void OnDestroy()
    {
        // Meh
        if (Instance == this)
            Instance = null!;
    }
    
    // Average tile is about 8x8
    
    const int TileToPixels = 8;

    public void SetCursor()
    {
        Cursor.SetCursor(_cursor, Vector2.zero, CursorMode.Auto);
    }

    public void SetAresShotCursorStartOrEnd()
    {
        if (!PendingAreaShot.HasValue)
        {
            Sound.Play("gununrack", PlayerCamera.main.transform.position);
            SetAresShotCursorStart();
        }
        else
        {
            Sound.Play("gununloadmag", PlayerCamera.main.transform.position);
            SetAreaShotCursorEnd();
        }
    }
    
    public void SetAresShotCursorStart()
    {
        var pos = Camera.main!.ScreenToWorldPoint(Input.mousePosition);
        var block = WorldGeneration.world.WorldToBlockPos(pos);
        PendingAreaShot = block;

        var alert = $"Screenshot start position selected!";
        
        ConsoleScript.instance.LogToConsole(alert);
        PlayerCamera.main.DoAlert(alert);
    }

    public void SetAreaShotCursorEnd()
    {
        var startBlock = PendingAreaShot;
                    
        if (startBlock == null)
        {
            ConsoleScript.instance.LogToConsole($"Use sawshot-area-start first!");
            PlayerCamera.main.DoAlert($"Use sawshot-area-start first!");
            return;
        }
                    
        var pos = Camera.main!.ScreenToWorldPoint(Input.mousePosition);
        var endBlock = WorldGeneration.world.WorldToBlockPos(pos);
        
        ConsoleScript.instance.LogToConsole($"Using ({endBlock.x}, {endBlock.y}) as end position.");
                    
        TakeShotOfTileRange(startBlock.Value.x, startBlock.Value.y, endBlock.x, endBlock.y);
        PendingAreaShot = null;
    }

    public void TakeShotOfTileRange(int x1, int y1, int x2, int y2)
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
        
        var cameraToUse = Camera.main!;

        var ppCamera = cameraToUse.gameObject.GetComponent<PixelPerfectCamera>();

        var universalRolePlay = Resources.FindObjectsOfTypeAll<UniversalRenderPipelineAsset>().First();
        
        GameObject? sightLimiter = GameObject.Find("SightLimiter");
        GameObject? arrowGuide = GameObject.Find("ArrowGuide");
        GameObject? rockBackground = GameObject.Find("World/rockBackground");

        List<Light2D> lightsToRestore = [];

        var previousPos = cameraToUse.transform.position;
        var previousOrthoSize = cameraToUse.orthographicSize;
        var previousAspect = cameraToUse.aspect;
        var previousCullMask = cameraToUse.cullingMask;
        
        Texture2D? tex = null;
        RenderTexture? rTex = null;

        var lastSightActive = sightLimiter && sightLimiter.activeSelf;
        var lastArrowGuideActive = arrowGuide && arrowGuide.activeSelf;
        var lastRockbgActive = rockBackground && rockBackground.activeSelf;
        var last = RenderTexture.active;
        var lastRefSizeX = ppCamera ? ppCamera.refResolutionX : 0;
        var lastRefSizeY = ppCamera ? ppCamera.refResolutionY : 0;
        var lastIntensity = WorldGeneration.world.ambientLight.intensity;
        var lastBackgroundColor = cameraToUse.backgroundColor;
        var lastClearFlags = cameraToUse.clearFlags;
        var lastVolumeEnabled = PlayerCamera.main.volume.enabled;
        var lastObserverActive = Observer.main && Observer.main.gameObject.activeSelf;
        var lastFogColor = WorldGeneration.world.fogSprite.color;
        
        var clearColor = new Color(0, 1, 0, 1);
        
        try
        {
            cameraToUse.transform.position = new Vector3(topLeftCameraX + width / 2f, topLeftCameraY - height / 2f, Camera.main!.transform.position.z);
            cameraToUse.orthographicSize = height / 2f;
            cameraToUse.aspect = width / (float)height;

            // Basic effect removal for cleaner visuals
            if (ClearMode >= 1)
            {
                if (BlueHeart.main)
                    BlueHeart.main.mat.SetColor("_Color", Color.cyan.WithAlpha(0)); // Shut up

                WorldGeneration.world.fogSprite.color = new Color(0.8f, 0.8f, 0.8f, 0);

                if (Observer.main)
                    Observer.main.gameObject.SetActive(false); // "Hey, I was watching that!"

                foreach (var feature in universalRolePlay.scriptableRenderer.rendererFeatures)
                {
                    feature.SetActive(false);
                }
                
                // These usually make things harder to see
                if (PlayerCamera.main.volume.profile.TryGet<FilmGrain>(out var filmGrain))
                {
                    filmGrain.intensity.value = 0;
                }
                if (PlayerCamera.main.volume.profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.active = false;
                }
            }

            // Harder effect removals + try to do transparency and cropping
            if (ClearMode >= 2)
            {
                // TODO: TRANSPARENCY????? NO WORK???? DUNE NE-ED FIX?
                // TODO: Likely due to shaders
                cameraToUse.backgroundColor = clearColor;

                PlayerCamera.main.volume.enabled = false;
                
                if (rockBackground)
                    rockBackground.SetActive(false);

                foreach (var light2D in FindObjectsByType<Light2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (light2D.isActiveAndEnabled)
                    {
                        lightsToRestore.Add(light2D);
                        light2D.enabled = false;
                    }
                }
            }

            // Won't render properly otherwise
            if (ppCamera)
            {
                ppCamera.refResolutionX = cameraWidth;
                ppCamera.refResolutionY = cameraHeight;
            }

            if (sightLimiter)
                sightLimiter.SetActive(false);
            
            if (arrowGuide)
                arrowGuide.SetActive(false);

            WorldGeneration.world.ambientLight.intensity = LightLevel;
            
            cameraToUse.cullingMask = LayerMask.GetMask(UsedLayers.ToArray());
            
            foreach (var chunk in WorldGeneration.world.renderChunks)
            {
                chunk.enabled = true;
            }
            
            rTex = new RenderTexture(
                cameraWidth,
                cameraHeight,
                32,
                RenderTextureFormat.ARGB32);
            
            cameraToUse.pixelRect = new Rect(0, 0, rTex.width, rTex.height);
            
            cameraToUse.targetTexture = rTex;
            cameraToUse.ResetWorldToCameraMatrix();
            cameraToUse.Render();
            cameraToUse.targetTexture = null;
            
            RenderTexture.active = rTex;
            tex = new Texture2D(rTex.width, rTex.height, TextureFormat.ARGB32, false);
            tex.ReadPixels(new Rect(0, 0, rTex.width, rTex.height), 0, 0);
            tex.Apply();

            // Crappy transparency + edge removal
            if (ClearMode >= 2)
            {
                int minX = rTex.width - 1;
                int maxX = 0;
                int minY = rTex.height - 1;
                int maxY = 0;
                
                // This SUCKS
                for (int x = 0; x < tex.width; x++)
                {
                    for (int y = 0; y < tex.height; y++)
                    {
                        var color = tex.GetPixel(x, y);
                        if (color.r <= 1f / 255f && color.g >= 253.5f / 255f && color.b <= 1f / 255f)
                        {
                            tex.SetPixel(x, y, new Color(1, 1, 1, 0));
                        }
                        else
                        {
                            minX = Math.Min(minX, x);
                            maxX = Math.Max(maxX, x);
                            minY = Math.Min(minY, y);
                            maxY = Math.Max(maxY, y);
                        }
                    }
                }

                var cropWidth = Math.Max(0, maxX - minX + 1);
                var cropHeight = Math.Max(0, maxY - minY + 1);
                
                var croppedTex = new Texture2D(cropWidth, cropHeight, TextureFormat.ARGB32, false);
                Graphics.CopyTexture_Region(tex, 0, 0, minX, minY, cropWidth, cropHeight, croppedTex, 0, 0, 0, 0);
                
                Destroy(tex);
                tex = croppedTex;
            }

            var bytes = tex.EncodeToPNG();

            Directory.CreateDirectory("Sawshot");
            var path = Path.Combine("Sawshot", DateTime.UtcNow.ToString("s").Replace(":", "-") + ".png");
            File.WriteAllBytes(path, bytes);

            var alert = $"Saved ({xmin}, {ymin}) ({xmax}, {ymax}) to {path}!";
            ConsoleScript.instance.LogToConsole(alert);
            Plugin.Logger.LogInfo(alert);
            PlayerCamera.main.DoAlert(alert);
        }
        finally
        {
            WorldGeneration.world.UpdateChunkVisibility(); // Restores chunk visibility
            WorldGeneration.world.UpdateBiomePostProcess(); // Restores volume params
            RenderTexture.active = last;
            WorldGeneration.world.ambientLight.intensity = lastIntensity;
            cameraToUse.transform.position = previousPos;
            cameraToUse.orthographicSize = previousOrthoSize;
            cameraToUse.aspect = previousAspect;
            cameraToUse.cullingMask = previousCullMask;
            cameraToUse.backgroundColor = lastBackgroundColor;
            cameraToUse.clearFlags = lastClearFlags;

            PlayerCamera.main.volume.enabled = lastVolumeEnabled;

            if (ppCamera)
            {
                ppCamera.refResolutionX = lastRefSizeX;
                ppCamera.refResolutionY = lastRefSizeY;
            }
            
            cameraToUse.ResetWorldToCameraMatrix(); // Just in case
            Destroy(rTex);
            Destroy(tex);
            
            if (sightLimiter)
                sightLimiter.SetActive(lastSightActive);
            
            if (arrowGuide)
                arrowGuide.SetActive(lastArrowGuideActive);
            
            if (Observer.main)
                Observer.main.gameObject.SetActive(lastObserverActive);
            
            if (rockBackground)
                rockBackground.SetActive(lastRockbgActive);
            
            // I assume these are supposed to be always active otherwise
            foreach (var feature in universalRolePlay.scriptableRenderer.rendererFeatures)
            {
                feature.SetActive(true);
            }

            foreach (var light2D in lightsToRestore)
            {
                light2D.enabled = true;
            }
            
            WorldGeneration.world.fogSprite.color = lastFogColor;
        }
    }

    private static bool TryReadAsset(string manifestName, out byte[] bytes)
    {
        bytes = [];
        using var reader = typeof(Sawshot).Assembly.GetManifestResourceStream(manifestName);

        if (reader == null)
            return false;
        
        bytes = new byte[reader.Length];

        int bytesTotal = 0;
        int read;

        while ((read = reader.Read(bytes, bytesTotal, (int)(reader.Length - bytesTotal))) > 0)
        {
            bytesTotal += read;
        }

        if (bytesTotal != bytes.Length)
        {
            bytes = [];
            return false;
        }

        return true;
    }
}