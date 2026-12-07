using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using LeaveIt.Config;
using LeaveIt.Filter;
using LeaveIt.Patches;
using LeaveIt.UI;

namespace LeaveIt
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class LeaveItPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "drakes.leaveit";
        public const string PluginName = "Leave It";
        public const string PluginVersion = "0.1.0";

        public static LeaveItPlugin Instance { get; private set; }

        public LeaveItConfig Settings { get; private set; }
        public FilterService Filter { get; private set; }

        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            Settings = new LeaveItConfig(Config);
            Filter = new FilterService(Settings);

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll();

            // Stubs: UI and server sync are wired here once implemented.
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded (stub).");
        }

        private void Update()
        {
            // TODO: poll keybinds (block key, menu key) and route to UI/filter.
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
