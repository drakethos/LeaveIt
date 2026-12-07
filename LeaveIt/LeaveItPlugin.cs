using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using LeaveIt.Config;
using LeaveIt.Filter;
using LeaveIt.Patches;
using LeaveIt.UI;

namespace LeaveIt
{
    // GUID / ModName / Version come from the generated ModInfo.g.cs (mod.package.props).
    [BepInPlugin(GUID, ModName, Version)]
    public partial class LeaveItPlugin : BaseUnityPlugin
    {

        public static LeaveItPlugin Instance { get; private set; }

        public LeaveItConfig Settings { get; private set; }
        public FilterService Filter { get; private set; }

        internal static BepInEx.Logging.ManualLogSource Log { get; private set; }
        private static readonly System.Collections.Generic.HashSet<string> _loggedOnce = new System.Collections.Generic.HashSet<string>();

        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Settings = new LeaveItConfig(Config);
            Filter = new FilterService(Settings);

            _harmony = new Harmony(GUID);
            _harmony.PatchAll();

            // UI (M3/M4) and server sync (M6) are wired here once built.
            Logger.LogInfo($"{ModName} {Version} loaded.");
        }

        /// <summary>Logs a warning once per key, for errors inside per-frame hooks.</summary>
        internal static void LogOnce(string key, string message)
        {
            if (_loggedOnce.Add(key)) Log?.LogWarning(message);
        }

        internal HoverKey Hover { get; } = new HoverKey();

        private void Update()
        {
            try
            {
                Hover.Update();
            }
            catch (System.Exception e)
            {
                LogOnce("update", $"Key handling failed: {e}");
            }
            // TODO (M4): modifier + MenuKey opens the quick menu.
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
