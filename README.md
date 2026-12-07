# Leave It

A Valheim BepInEx mod that lets players block or allow auto-pickup for specific items, with temporary blocks, presets, and optional server enforcement.

Status: early stubs. See [PLAN.md](PLAN.md) for the plan and milestones.

## Build

1. Install BepInEx for Valheim.
2. Set `ValheimDir` in `LeaveIt/LeaveIt.csproj`, or pass `-p:ValheimDir="path\to\Valheim"`.
3. `dotnet build LeaveIt/LeaveIt.csproj -c Release`

No ModLib dependency.
