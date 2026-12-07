namespace LeaveIt.Server
{
    /// <summary>
    /// Server-side enforcement and sync. STUB.
    /// The server must reject blocked pickups itself; a client-only check is not enforcement.
    /// </summary>
    public static class ServerFilterSync
    {
        public const string RpcBlockRequest = "LeaveIt_BlockRequest";
        public const string RpcRulesSync = "LeaveIt_RulesSync";

        // TODO:
        //  - Server reads its rules file (blocked prefabs, roleplay locks).
        //  - Server rejects pickup RPCs for blocked items.
        //  - Clients receive the rules on join and display them read-only.
    }
}
