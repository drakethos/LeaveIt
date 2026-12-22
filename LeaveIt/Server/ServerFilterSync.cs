using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;

namespace LeaveIt.Server
{
    /// <summary>
    /// The server's side of Leave It (M6), kept small:
    ///  - Locked list: the server's own Server/Locked is sent to every player who joins, and again whenever it changes
    ///    (in game or by editing the file). On a remote server, players use the server's list and ignore their own file;
    ///    a server without Leave It locks nothing. In single player or when you host, your own file applies.
    ///  - Live sessions: each player tells the server its session when it spawns; the server tells everyone who is
    ///    online, so an "Until logout" pile is free once its dropper has logged out (or logged in again).
    /// Server rules only stop auto-pickup in Leave It; picking up by hand always works, and players without the mod
    /// aren't stopped (Valheim doesn't tell the server an auto-pickup from a hand pickup).
    /// </summary>
    public static class ServerFilterSync
    {
        // ZRoutedRpc.Everybody is a const in the live game but a field in the release build's reference DLLs: use the value.
        const long Everybody = 0L;

        public const string RpcHello = "LeaveIt_Hello";         // client -> server: playerId, session
        public const string RpcRulesSync = "LeaveIt_RulesSync"; // server -> clients: locked csv, live sessions

        /// <summary>The locked list the server sent, or null when none came (not connected, or no Leave It on the server).</summary>
        public static string RemoteLocked { get; private set; }

        /// <summary>Live sessions (playerId -> session) the server sent; null when the server didn't send any.</summary>
        static Dictionary<long, long> _remoteSessions;

        // Server: who is online (peer uid -> (playerId, session)).
        static readonly Dictionary<long, KeyValuePair<long, long>> _peers = new Dictionary<long, KeyValuePair<long, long>>();
        static bool _registered;
        static float _nextPoll;
        static Player _helloFor;
        static FileSystemWatcher _watcher;
        static volatile bool _fileChanged;
        static float _reloadAt;

        /// <summary>Tests only: act as a client of a remote server while in single player.</summary>
        internal static bool TestAsClient;

        static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer() && !TestAsClient;
        static bool IsRemoteClient => ZNet.instance != null && (!ZNet.instance.IsServer() || TestAsClient);

        /// <summary>The locked csv the filter uses: the server's when connected to one, else your own file.</summary>
        public static string LockedCsv(string ownFile) => IsRemoteClient ? RemoteLocked ?? "" : ownFile;

        [HarmonyPatch(typeof(Game), nameof(Game.Start))]
        static class GameStartPatch
        {
            static void Postfix() => Register();
        }

        static void Register()
        {
            RemoteLocked = null;
            _remoteSessions = null;
            _peers.Clear();
            _helloFor = null;
            _registered = false;
            if (ZRoutedRpc.instance == null) return;
            ZRoutedRpc.instance.Register<long, long>(RpcHello, OnHello);
            ZRoutedRpc.instance.Register<ZPackage>(RpcRulesSync, OnRules);
            _registered = true;

            var cfg = LeaveItPlugin.Instance?.Settings;
            if (cfg != null && ZNet.instance != null && ZNet.instance.IsServer())
            {
                cfg.ServerLocked.SettingChanged -= OnLockedChanged;
                cfg.ServerLocked.SettingChanged += OnLockedChanged;
                _fileLocked = ReadFileLocked();
                WatchConfigFile();
            }
        }

        static void OnHello(long sender, long playerId, long session)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            _peers[sender] = new KeyValuePair<long, long>(playerId, session);
            Broadcast();
        }

        static void OnLockedChanged(object sender, EventArgs e) => Broadcast();

        /// <summary>Server: send the locked list and live sessions to everyone.</summary>
        internal static void Broadcast()
        {
            if (!_registered || ZRoutedRpc.instance == null || ZNet.instance == null || !ZNet.instance.IsServer()) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(Everybody, RpcRulesSync, Pack());
            Broadcasts++;
        }

        /// <summary>The rules package: format version, locked csv, then (playerId, session) pairs.</summary>
        internal static ZPackage Pack()
        {
            var pkg = new ZPackage();
            pkg.Write(1);
            pkg.Write(LeaveItPlugin.Instance?.Settings.ServerLocked.Value ?? "");
            var live = _peers.Values.ToList();
            pkg.Write(live.Count);
            foreach (var kv in live)
            {
                pkg.Write(kv.Key);
                pkg.Write(kv.Value);
            }
            return pkg;
        }

        static void OnRules(long sender, ZPackage pkg) => Receive(pkg);

        /// <summary>Client: take the server's rules. Ignored on the server itself, which uses its own file.</summary>
        internal static void Receive(ZPackage pkg)
        {
            if (!IsRemoteClient || pkg == null) return;
            pkg.SetPos(0);
            if (pkg.ReadInt() < 1) return;
            RemoteLocked = pkg.ReadString();
            var n = pkg.ReadInt();
            var sessions = new Dictionary<long, long>();
            for (var i = 0; i < n; i++)
            {
                var id = pkg.ReadLong();
                sessions[id] = pkg.ReadLong();
            }
            _remoteSessions = sessions;
        }

        /// <summary>
        /// For someone else's "Until logout" pile: true while that player is online in the session that made it.
        /// Null when nobody knows (no Leave It on the server), so the caller falls back to "is that player nearby".
        /// </summary>
        public static bool? IsSessionLive(long playerId, long session)
        {
            if (IsServer)
            {
                if (_peers.Count == 0) return null;
                foreach (var kv in _peers.Values)
                    if (kv.Key == playerId) return kv.Value == session;
                return false;
            }
            if (_remoteSessions == null) return null;
            return _remoteSessions.TryGetValue(playerId, out var s) && s == session;
        }

        /// <summary>
        /// Every frame: say hello when our player spawns; on the server, drop players who left (twice a second) and
        /// apply edits to the config file.
        /// </summary>
        internal static void Update(float time)
        {
            if (!_registered || ZNet.instance == null || ZRoutedRpc.instance == null) return;

            var me = Player.m_localPlayer;
            if (me != null && me != _helloFor)
            {
                _helloFor = me;
                var id = me.GetPlayerID();
                var session = Patches.DropBlocks.Session;
                if (ZNet.instance.IsServer()) OnHello(ZNet.GetUID(), id, session);
                else
                {
                    var server = ZNet.instance.GetServerPeer();
                    if (server == null) _helloFor = null; // not connected yet: try again next frame
                    else ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, RpcHello, id, session);
                }
            }

            if (!ZNet.instance.IsServer()) return;

            if (_fileChanged)
            {
                _fileChanged = false;
                _reloadAt = time + 0.5f; // editors write in bursts
            }
            if (_reloadAt > 0f && time >= _reloadAt)
            {
                _reloadAt = 0f;
                try { ApplyFileLocked(); }
                catch (Exception e) { LeaveItPlugin.LogOnce("reload", $"Couldn't read the Locked list from the config file: {e.Message}"); }
            }

            if (time < _nextPoll) return;
            _nextPoll = time + 0.5f;
            var online = new HashSet<long>(ZNet.instance.GetPeers().Select(p => p.m_uid)) { ZNet.GetUID() };
            var gone = _peers.Keys.Where(uid => !online.Contains(uid)).ToList();
            if (gone.Count == 0) return;
            foreach (var uid in gone) _peers.Remove(uid);
            Broadcast();
        }

        static string _fileLocked;

        /// <summary>
        /// The config file changed on disk: apply its [Server] Locked line if someone edited it. Only that line, and only
        /// when it differs from what the file said before, so our own saves (and settings changed in game but not yet
        /// written) are never undone by a full reload.
        /// </summary>
        static void ApplyFileLocked()
        {
            var now = ReadFileLocked();
            if (now == null || now == _fileLocked) return;
            _fileLocked = now;
            var cfg = LeaveItPlugin.Instance?.Settings;
            if (cfg != null && cfg.ServerLocked.Value != now) cfg.ServerLocked.Value = now;
        }

        /// <summary>The value of "Locked = ..." under [Server] in the config file, or null if it can't be read.</summary>
        static string ReadFileLocked()
        {
            var path = LeaveItPlugin.Instance?.Config.ConfigFilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (IOException) { return null; } // still being written: the next change event retries
            var section = "";
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim(); continue; }
                if (section != "Server" || line.StartsWith("#")) continue;
                var eq = line.IndexOf('=');
                if (eq > 0 && line.Substring(0, eq).Trim() == "Locked") return line.Substring(eq + 1).Trim();
            }
            return "";
        }

        static void WatchConfigFile()
        {
            if (_watcher != null) return;
            var path = LeaveItPlugin.Instance?.Config.ConfigFilePath;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                _watcher.Changed += (s, e) => _fileChanged = true;
                _watcher.Created += (s, e) => _fileChanged = true;
                _watcher.Renamed += (s, e) => _fileChanged = true;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                LeaveItPlugin.LogOnce("watch", $"Config file edits will apply after a restart: {e.Message}");
            }
        }

        internal static void Shutdown()
        {
            _watcher?.Dispose();
            _watcher = null;
            var cfg = LeaveItPlugin.Instance?.Settings;
            if (cfg != null) cfg.ServerLocked.SettingChanged -= OnLockedChanged;
        }

        // Tests only.
        internal static void TestAddPeer(long uid, long playerId, long session) => _peers[uid] = new KeyValuePair<long, long>(playerId, session);
        internal static void TestForgetRemote() { RemoteLocked = null; _remoteSessions = null; }
        internal static int PeerCount => _peers.Count;
        internal static bool Registered => _registered;
        internal static int Broadcasts { get; private set; }
    }
}
