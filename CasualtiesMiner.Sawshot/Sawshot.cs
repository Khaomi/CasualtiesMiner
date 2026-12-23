using System.Collections;
using BepInEx.Configuration;
using CasualtiesMiner.Sawshot.Patches;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.Universal;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace CasualtiesMiner.Sawshot;

public class Sawshot : MonoBehaviour
{
    public static Sawshot Instance { get; private set; } = null!;

    public float LightLevel { get; set; } = 0.12f;
    public Vector2Int? PendingAreaShot { get; set; }

    public class RenderSettings
    {
        public bool NoCargoPulse { get; set; } = true;
        public bool NoObserver { get; set; } = true;
        public bool LowerPostProcessing { get; set; } = true;
        public bool NoFog { get; set; } = true;
        
        public bool NoCrystalEffects { get; set; } = false;
        public bool NoWorldBackground { get; set; } = false;
        public bool CropTransparentEdges { get; set; } = false;
        public bool NoLights { get; set; } = false;
        public bool NoPlayer { get; set; } = false;
        public bool NoPostProcessing { get; set; } = false; // Covers LowerPostProcessing too

        public void SetVanillaMode() // Almost
        {
            NoCargoPulse = false;
            NoObserver = false;
            LowerPostProcessing = false;
            NoFog = false;
            NoCrystalEffects = false;
            NoWorldBackground = false;
            CropTransparentEdges = false;
            NoLights = false;
            NoPlayer = false;
            NoPostProcessing = false;
        }
        
        public void SetDefaultRenderMode()
        {
            NoCargoPulse = true;
            NoObserver = true;
            LowerPostProcessing = true;
            NoFog = true;
            NoCrystalEffects = false;
            NoWorldBackground = false;
            CropTransparentEdges = false;
            NoLights = false;
            NoPlayer = false;
            NoPostProcessing = false;
        }

        public void SetStructureRenderMode()
        {
            NoCargoPulse = true;
            NoObserver = true;
            LowerPostProcessing = true;
            NoFog = true;
            NoCrystalEffects = true;
            NoWorldBackground = true;
            CropTransparentEdges = true;
            NoLights = true;
            NoPlayer = true;
            NoPostProcessing = true;
        }
    }

    public RenderSettings Settings { get; private set; } = new();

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

    public void TakeShotOfTileRange(int x1, int y1, int x2, int y2, string specificName = "")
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
        var extraData = cameraToUse.gameObject.GetComponent<UniversalAdditionalCameraData>();

        var universalRolePlay = Resources.FindObjectsOfTypeAll<UniversalRenderPipelineAsset>().First();
        var rendererFeatures = universalRolePlay.scriptableRenderer.rendererFeatures;
        
        GameObject? sightLimiter = GameObject.Find("SightLimiter");
        GameObject? arrowGuide = GameObject.Find("ArrowGuide");
        GameObject? rockBackground = GameObject.Find("World/rockBackground");

        List<Light2D> lightsToRestore = [];
        List<GameObject> crystalEffectsToRestore = [];

        var previousPos = cameraToUse.transform.position;
        var previousOrthoSize = cameraToUse.orthographicSize;
        var previousAspect = cameraToUse.aspect;
        var previousCullMask = cameraToUse.cullingMask;
        
        Texture2D? tex = null;
        Texture2D? croppedTex = null;
        RenderTexture? rTex = null;

        var lastSightActive = sightLimiter && sightLimiter.activeSelf;
        var lastArrowGuideActive = arrowGuide && arrowGuide.activeSelf;
        var lastRockbgActive = rockBackground && rockBackground.activeSelf;
        var lastPlayerActive = PlayerCamera.main.body.gameObject.activeSelf;
        var last = RenderTexture.active;
        var lastRefSizeX = ppCamera ? ppCamera.refResolutionX : 0;
        var lastRefSizeY = ppCamera ? ppCamera.refResolutionY : 0;
        var lastIntensity = WorldGeneration.world.ambientLight.intensity;
        var lastBackgroundColor = cameraToUse.backgroundColor;
        var lastClearFlags = cameraToUse.clearFlags;
        var lastVolumeEnabled = PlayerCamera.main.volume.enabled;
        var lastObserverActive = Observer.main && Observer.main.gameObject.activeSelf;
        var lastFogColor = WorldGeneration.world.fogSprite.color;
        
        try
        {
            cameraToUse.transform.position = new Vector3(topLeftCameraX + width / 2f, topLeftCameraY - height / 2f, Camera.main!.transform.position.z);
            cameraToUse.orthographicSize = height / 2f;
            cameraToUse.aspect = width / (float)height;
            cameraToUse.cullingMask = LayerMask.GetMask(UsedLayers.ToArray());

            // Won't render properly otherwise
            if (ppCamera)
            {
                ppCamera.refResolutionX = cameraWidth;
                ppCamera.refResolutionY = cameraHeight;
            }
            
            // These are annoying and useless in renders
            if (sightLimiter)
                sightLimiter.SetActive(false);
            
            if (arrowGuide)
                arrowGuide.SetActive(false);

            if (WorldGeneration.unchipped)
            {
                PlayerCamera.main.LOSHole.SetActive(false);
            }
            
            if (Settings.NoCargoPulse)
            {
                if (BlueHeart.main)
                    BlueHeart.main.mat.SetColor("_Color", Color.cyan.WithAlpha(0));
            }

            if (Settings.NoObserver)
            {
                if (Observer.main)
                    Observer.main.gameObject.SetActive(false); // "Hey, I was watching that!"
            }

            if (Settings.NoFog)
            {
                WorldGeneration.world.fogSprite.color = new Color(0.8f, 0.8f, 0.8f, 0);
            }

            if (Settings.LowerPostProcessing)
            {
                foreach (var feature in rendererFeatures)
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

                // Mainly present in WWMR
                if (PlayerCamera.main.volume.profile.TryGet<ChromaticAberration>(out var abber))
                {
                    abber.active = false;
                }
            }
            
            if (Settings.NoWorldBackground)
            {
                cameraToUse.clearFlags = CameraClearFlags.Depth;

                if (rockBackground)
                    rockBackground.SetActive(false);
            }

            if (Settings.NoPlayer)
            {
                // I'd use layer masks, but the tail isn't a "Limb"...?
                PlayerCamera.main.body.gameObject.SetActive(false);
            }

            if (Settings.NoLights)
            {
                foreach (var light2D in FindObjectsByType<Light2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (light2D.isActiveAndEnabled && light2D != WorldGeneration.world.ambientLight)
                    {
                        lightsToRestore.Add(light2D);
                        light2D.enabled = false;
                    }
                }
            }
            
            if (Settings.NoCrystalEffects)
            {
                foreach (var crystal in FindObjectsByType<CrystalBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    for (int i = 0; i < crystal.transform.childCount; i++)
                    {
                        var effect = crystal.transform.GetChild(i).gameObject;

                        if (effect.activeSelf)
                        {
                            effect.SetActive(false);
                            crystalEffectsToRestore.Add(effect);
                        }
                    }
                }
            }

            if (Settings.NoPostProcessing)
            {
                PlayerCamera.main.volume.enabled = false;

                // Stop killing my fucking transparency
                extraData.renderPostProcessing = false;
            }

            WorldGeneration.world.ambientLight.intensity = LightLevel;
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
            
            if (Settings.CropTransparentEdges)
            {
                int minX = rTex.width - 1;
                int maxX = 0;
                int minY = rTex.height - 1;
                int maxY = 0;
                
                for (int x = 0; x < tex.width; x++)
                {
                    for (int y = 0; y < tex.height; y++)
                    {
                        var color = tex.GetPixel(x, y);
                        if (color != Color.clear)
                        {
                            minX = Math.Min(minX, x);
                            maxX = Math.Max(maxX, x);
                            minY = Math.Min(minY, y);
                            maxY = Math.Max(maxY, y);
                        }
                    }
                }

                var cropWidth = Math.Max(1, maxX - minX + 1);
                var cropHeight = Math.Max(1, maxY - minY + 1);
                
                croppedTex = new Texture2D(cropWidth, cropHeight, TextureFormat.ARGB32, false);
                Graphics.CopyTexture_Region(tex, 0, 0, minX, minY, cropWidth, cropHeight, croppedTex, 0, 0, 0, 0);
            }
            
            var bytes = (croppedTex ?? tex).EncodeToPNG();

            Directory.CreateDirectory("Sawshot");
            
            if (string.IsNullOrWhiteSpace(specificName))
            {
                specificName = SanitizeFileName(DateTime.UtcNow.ToString("s"));
            }
            else
            {
                Directory.CreateDirectory(Path.Combine("Sawshot", "Named"));
                specificName = Path.Combine("Named", SanitizeFileName(specificName));
            }

            var path = Path.Combine("Sawshot", specificName + ".png");
            File.WriteAllBytes(path, bytes);

            var alert = $"Saved ({xmin}, {ymin}) ({xmax}, {ymax}) to {path}!";
            ConsoleScript.instance.LogToConsole(alert);
            Plugin.Logger.LogInfo(alert);
            PlayerCamera.main.DoAlert(alert);
        }
        finally
        {
            extraData.renderType = CameraRenderType.Base;
            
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
            
            if (WorldGeneration.unchipped)
            {
                PlayerCamera.main.LOSHole.SetActive(true);
            }

            if (ppCamera)
            {
                ppCamera.refResolutionX = lastRefSizeX;
                ppCamera.refResolutionY = lastRefSizeY;
            }
            
            cameraToUse.ResetWorldToCameraMatrix(); // Just in case
            Destroy(rTex);
            Destroy(tex);
            Destroy(croppedTex);
            
            if (sightLimiter)
                sightLimiter.SetActive(lastSightActive);
            
            if (arrowGuide)
                arrowGuide.SetActive(lastArrowGuideActive);
            
            if (Observer.main)
                Observer.main.gameObject.SetActive(lastObserverActive);
            
            if (rockBackground)
                rockBackground.SetActive(lastRockbgActive);
            
            PlayerCamera.main.body.gameObject.SetActive(lastPlayerActive);
            
            // I assume these are supposed to be always active otherwise
            foreach (var feature in rendererFeatures)
            {
                feature.SetActive(true);
            }

            foreach (var light2D in lightsToRestore)
            {
                light2D.enabled = true;
            }
            
            foreach (var effect in crystalEffectsToRestore)
            {
                effect.SetActive(true);
            }
            
            WorldGeneration.world.fogSprite.color = lastFogColor;
        }
    }

    private static string SanitizeFileName(string input)
    {
        var illegalChars = Path.GetInvalidFileNameChars();

        foreach (var ch in illegalChars)
            input = input.Replace(ch, '-');
        
        input = input.Replace('/', '-').Replace('\\', '-');

        return input;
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

    public void SpawnBuildingAtPos(string build, Vector2 pos, out int maxSize)
    {
        maxSize = 0;
        var block = WorldGeneration.world.WorldToBlockPos(pos);

        var entity = Resources.Load<GameObject>(build);

        if (entity == null)
        {
            var alert = $"There is no structure called \"{build}\"!";
            PlayerCamera.main.DoAlert(alert);
            ConsoleScript.instance.LogToConsole(alert);
            return;
        }

        var tilemap = entity.GetComponentInChildren<Tilemap>();

        if (tilemap != null)
        {
            // GenMode to false so it updates
            maxSize = Math.Max(tilemap.cellBounds.size.x, tilemap.cellBounds.size.y);
            WorldGeneration.world.GenerateObjectAtPos(block, tilemap, 1f, genMode: false);
        }

        WorldGeneration.world.GenerateEntityAtPos(WorldGeneration.world.BlockToWorldPos(block), entity);
    }

    public IEnumerator RenderStructure(string structure)
    {
        var previousSettings = Settings;
        var previousLight = LightLevel;
        
        Settings = new RenderSettings();
        LightLevel = 0.4f;

        try
        {
            TalkerPatches.AllowTalking = false;
            Settings.SetStructureRenderMode();
        
            if (PlayerCamera.main)
                PlayerCamera.main.ToMainMenu();

            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "PreGen");
            PreRunScript.instance.StartTutorial();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "SampleScene");
            yield return new WaitForSeconds(0.5f);
            TutorialHandler.main.selectedCourse = TutorialHandler.availableCourses.Count - 1;
            TutorialHandler.main.StartSelectedCourse();
                
            ConsoleScript.instance.noClip = true;
            ConsoleScript.instance.noClipPos = PlayerCamera.main.body.transform.position;
            PlayerCamera.main.body.rb.simulated = false;
                
            yield return StartCoroutine("ClearWorld");
            yield return new WaitUntil(() => !WorldGeneration.world.generatingWorld);
            yield return new WaitForSeconds(0.2f);
            SpawnBuildingAtPos(structure, new Vector2(0, 0), out var maxSize);
            yield return new WaitForSeconds(0.2f);
                
            var halfWidth = (int)WorldGeneration.world.halfWidth;
            var halfHeight = (int)WorldGeneration.world.halfHeight;
            TakeShotOfTileRange(halfWidth - maxSize, halfHeight - maxSize, halfWidth + maxSize, halfHeight + maxSize, structure);
        }
        finally
        {
            TalkerPatches.AllowTalking = true;
            Settings = previousSettings;
            LightLevel = previousLight;
        
            if (PlayerCamera.main)
                PlayerCamera.main.ToMainMenu();
        }
    }

    public IEnumerator RenderLayer(int layer)
    {
        var previousSettings = Settings;
        var previousLight = LightLevel;
        
        Settings = new RenderSettings();
        LightLevel = 0.4f;

        try
        {
            TalkerPatches.AllowTalking = false;
            Settings.SetDefaultRenderMode();
            Settings.NoPlayer = true;
            
            if (PlayerCamera.main)
                PlayerCamera.main.ToMainMenu();

            WorldGenerationPatches.DebugLayer = layer;

            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "PreGen");
            PreRunScript.instance.StartRun();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "SampleScene");
            yield return new WaitForSeconds(0.5f);
            yield return new WaitUntil(() => !WorldGeneration.world.generatingWorld);
            yield return new WaitForSeconds(0.5f);
                
            ConsoleScript.instance.noClip = true;
            ConsoleScript.instance.noClipPos = PlayerCamera.main.body.transform.position;
            PlayerCamera.main.body.rb.simulated = false;
                
            PlayerCamera.main.SetTimeScale(PlayerCamera.SpeedType.SuperFast);
            yield return new WaitForSecondsRealtime(3f);
            PlayerCamera.main.SetTimeScale(PlayerCamera.SpeedType.Normal);
                
            yield return new WaitForSeconds(0.25f);
                
            TakeShotOfTileRange(0, 0, (int)WorldGeneration.world.halfWidth * 2 - 1, (int)WorldGeneration.world.halfHeight * 2 - 1, $"Layer-{layer}");
                
            yield return new WaitForSeconds(0.25f);
            Settings.SetStructureRenderMode();
            Settings.NoWorldBackground = false;
            TakeShotOfTileRange(0, 0, (int)WorldGeneration.world.halfWidth * 2 - 1, (int)WorldGeneration.world.halfHeight * 2 - 1, $"Layer-{layer}-noeffects");
        }
        finally
        {
            TalkerPatches.AllowTalking = true;
            WorldGenerationPatches.DebugLayer = null;
            Settings = previousSettings;
            LightLevel = previousLight;
        
            if (PlayerCamera.main)
                PlayerCamera.main.ToMainMenu();
        }     
    }

    public IEnumerator RenderCarousel()
    {
        var list = new List<string>()
        {
            "BioContainer",
            "Lifepod",
            "LifepodCollapsed",
            "Structures/BrickLoot",
            "Structures/ChipSite",
            "Structures/CratePod",
            "Structures/CrystalSpawnPlatform",
            "Structures/LongCorridor",
            "Structures/MedicalBuilding",
            "Structures/MiniPod",
            "Structures/RestSpot",
            "Structures/SteelBridge",
            "Structures/SteelThing",
            "Structures/WoodCross",
            "Structures/WoodHorizontal",
            "Structures/BlueHeartCont",
            "Special/EndLab",
            "Special/MovementCourseSpawn",
            "Special/TutorialStructure",
        };

        foreach (var structure in list)
            yield return StartCoroutine("RenderStructure", structure);
            
        for (int i = 0; i <= 11; i++)
            yield return StartCoroutine("RenderLayer", i);
    }
}