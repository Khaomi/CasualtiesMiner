using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace CasualtiesMiner.Sawshot;

[BepInAutoPlugin]
public partial class Plugin : BaseUnityPlugin
{
    public new static ManualLogSource Logger { get; private set; } = null!;
    public new static ConfigFile Config { get; private set; } = null!;
    public static string AssemblyPath { get; private set; } = "";
    
    private void Awake()
    {
        Logger = base.Logger;
        Config = base.Config;
        AssemblyPath = this.Info.Location;
        DontDestroyOnLoad(new GameObject(Id, typeof(Sawshot))
        {
            hideFlags = HideFlags.HideAndDontSave
        });
    }
}