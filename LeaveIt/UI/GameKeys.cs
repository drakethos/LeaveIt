using System;
using System.Reflection;
using System.Text.RegularExpressions;

namespace LeaveIt.UI
{
    /// <summary>
    /// The game's own key bindings, read live. The quick menu opens on the modifier + Valheim's "AutoPickup" button,
    /// so rebinding auto-pickup in the game's settings moves the menu with it.
    /// </summary>
    internal static class GameKeys
    {
        public const string AutoPickup = "AutoPickup";

        /// <summary>True on the frame the game's auto-pickup button goes down (whatever key it's bound to).</summary>
        public static bool AutoPickupDown() => ZInput.GetButtonDown(AutoPickup);

        static MethodInfo _boundKey;

        /// <summary>The key auto-pickup is bound to, e.g. "V"; "auto-pickup key" if the game can't say.</summary>
        public static string AutoPickupName()
        {
            try
            {
                // GetBoundKeyString's parameters differ between game versions: fill everything after the name with defaults.
                if (_boundKey == null)
                    foreach (var m in typeof(ZInput).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        var ps = m.GetParameters();
                        if (m.Name == "GetBoundKeyString" && m.ReturnType == typeof(string) && ps.Length >= 1 && ps[0].ParameterType == typeof(string))
                        {
                            _boundKey = m;
                            break;
                        }
                    }
                if (_boundKey != null && (_boundKey.IsStatic || ZInput.instance != null))
                {
                    var p = _boundKey.GetParameters();
                    var args = new object[p.Length];
                    args[0] = AutoPickup;
                    for (var i = 1; i < p.Length; i++)
                        args[i] = p[i].HasDefaultValue ? p[i].DefaultValue : (p[i].ParameterType.IsValueType ? Activator.CreateInstance(p[i].ParameterType) : null);
                    var s = _boundKey.Invoke(_boundKey.IsStatic ? null : ZInput.instance, args) as string;
                    s = Regex.Replace(s ?? "", "<[^>]*>", "").Trim();
                    if (s.Length > 0) return s;
                }
            }
            catch (Exception e)
            {
                LeaveItPlugin.LogOnce("boundkey", $"Couldn't read the auto-pickup key name: {e.Message}");
            }
            return "auto-pickup key";
        }
    }
}
