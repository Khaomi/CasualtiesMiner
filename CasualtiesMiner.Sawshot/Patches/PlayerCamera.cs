using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CasualtiesMiner.Sawshot.Patches;

[HarmonyPatch]
internal static class PlayerCameraPatches
{
    private static bool PreventStartDragging;
    private static bool WasSelectingArea;
    
    [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.Update))]
    [HarmonyWrapSafe]
    public static class Update
    {
        public static void Prefix()
        {
            PreventStartDragging = false;
        }
        
        public static void Postfix()
        {
            if (Input.GetKey(Sawshot.Instance.SawshotAreaBind.Value))
            {
                if (!WasSelectingArea)
                {
                    WasSelectingArea = true;
                    Sawshot.Instance.PendingAreaShot = null;
                }
                
                PreventStartDragging = true;
                
                // TODO: Using update postfix means the cursor is set twice in the same frame, which sucks a bit
                // However, we'd need transpilers / more postfixes over drag code otherwise
                Sawshot.Instance.SetCursor();
                
                var pos = (WorldGeneration.world.BlockToWorldPos(
                    WorldGeneration.world.WorldToBlockPos(Camera.main.ScreenToWorldPoint(Input.mousePosition))));
                
                var hoverSquare = PlayerCamera.main.hoverSquare;
                
                if (Input.GetKeyDown(KeyCode.Mouse1))
                {
                    hoverSquare.enabled = false;
                    Sawshot.Instance.SetAresShotCursorStartOrEnd();
                }
                else
                {
                    hoverSquare.transform.position = pos;
                    hoverSquare.enabled = true;
                    hoverSquare.sprite = PlayerCamera.main.defaultHoverSquareSprite;
                    hoverSquare.transform.rotation = Quaternion.identity;
                    hoverSquare.transform.localScale = Vector3.one;
                    GlobalDark.main.SetTooltip((!Sawshot.Instance.PendingAreaShot.HasValue ? "Start point" : "End point", ""));
                }
            }
            else
            {
                if (WasSelectingArea)
                {
                    WasSelectingArea = false;
                    Sawshot.Instance.PendingAreaShot = null;
                }
            }
        }
    }
    
    [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.HandleStartDragging))]
    [HarmonyWrapSafe]
    public static class HandleStartDragging
    {
        public static bool Prefix()
            => !PreventStartDragging;
    }
}