using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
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
            Filter = new FilterService(Settings) { LockedSource = Server.ServerFilterSync.LockedCsv };

            _harmony = new Harmony(GUID);
            _harmony.PatchAll();

            Logger.LogInfo($"{ModName} {Version} loaded.");
        }

        /// <summary>Logs a warning once per key, for errors inside per-frame hooks.</summary>
        internal static void LogOnce(string key, string message)
        {
            if (_loggedOnce.Add(key)) Log?.LogWarning(message);
        }

        internal HoverKey Hover { get; } = new HoverKey();
        internal LeaveItMenu Menu { get; } = new LeaveItMenu();
        internal GroundMarkers Markers { get; } = new GroundMarkers();

        private void Update()
        {
            try
            {
                Hover.Update();
                MenuKey();
            }
            catch (System.Exception e)
            {
                LogOnce("update", $"Key handling failed: {e}");
            }
            try
            {
                Server.ServerFilterSync.Update(Time.unscaledTime);
            }
            catch (System.Exception e)
            {
                LogOnce("sync", $"Server sync failed: {e}");
            }
            try
            {
                Markers.Update();
            }
            catch (System.Exception e)
            {
                LogOnce("markers", $"Ground markers failed: {e}");
            }
        }

        /// <summary>Modifier + MenuKey opens or closes the quick menu (vanilla's V toggle is skipped while the modifier is held).</summary>
        private void MenuKey()
        {
            if (Player.m_localPlayer == null)
            {
                if (Menu.IsOpen) Menu.Close();
                return;
            }
            if (!Input.GetKey(Settings.Modifier.Value) || !MenuPressed()) return;
            if (!Menu.IsOpen && HoverKey.InputBlocked()) return;
            Menu.Toggle();
        }

        /// <summary>The menu key went down: the override if one is set, otherwise Valheim's own "AutoPickup" button (follows rebinding).</summary>
        private bool MenuPressed()
        {
            var key = Settings.MenuKey.Value;
            if (key != KeyCode.None) return Input.GetKeyDown(key);
            return ZInput.GetButtonDown("AutoPickup");
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
            Markers.ClearAll();
            Server.ServerFilterSync.Shutdown();
        }
    }
}
