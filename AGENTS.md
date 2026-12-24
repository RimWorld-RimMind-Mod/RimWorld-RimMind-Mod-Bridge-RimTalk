# AGENTS.md — RimMind-Bridge-RimTalk

**Superproject & Ledger Check**: Directory-based rule loaders stop at `.git`. Before cross-repo integration, shared-boundary changes, or release work, run `git rev-parse --show-superproject-working-tree` to locate the umbrella workspace and read its `AGENTS.md` and `docs/README.md` (decision & doc ledger). In a standalone clone (empty output), treat this `AGENTS.md`, `README.md`, and `Tests/README.md` as self-contained (building requires a sibling `../RimMind-Core` checkout).

## Module Role & Architecture

Zero-compile-dependency bridge between RimMind and third-party RimTalk: dialogue gating + bidirectional context push/pull via reflection.

- **Entry**: `Source/RimMindBridgeRimTalkMod.cs` (`RimMindSubmodBase<BridgeRimTalkSettings>`, `RimTalkBridgeCoordinator.OwnerModId = "RimMindBridgeRimTalk"`). Zero `[HarmonyPatch]` classes.
- **Coordinator**: `Source/Bridge/RimTalkBridgeCoordinator.cs` delegates symmetric Register/Unregister of `IBridgeModule`s and `ISkipCheck` gates to `RimMindAPI.Bridges.CreateCoordinator`.
- **Dialogue Gate**: `Source/Bridge/DialogueGate.cs`, `Source/Extensions/RimTalkDialogueSkipCheck.cs`, `RimTalkFloatMenuSkipCheck.cs` reading `BridgeRimTalkSettings` cohesive policy properties (`ShouldGateChitchat`, `ShouldGateAutoDialogue`, `ShouldGatePlayerDialogue`).
- **Context Push (RimMind -> RimTalk)**:
  - `Source/Bridge/ContextPushBridge.cs` (`RimTalkSourceModId = "RimMind.Bridge.RimTalk.Push"`): registers `rimmind_personality`, `rimmind_storyteller` (reads `storyteller.state_brief`), `rimmind_memory`, `rimmind_shaping`, `rimmind_advisor_log` + `RimMind Context` prompt entry.
  - `Source/Bridge/PersonaPushBridge.cs` (`RimTalkSourceModId = "RimMind.Bridge.RimTalk.Persona"`): fine-grained persona variables + optional Traits/Mood hooks.
  - `Source/Bridge/RimMindProviderReader.cs`: reads Core `RimMindAPI.Providers` only (silent on absent optional providers, warn-once on failing registered providers).
  - `Source/Bridge/RimTalkApiShim.cs`: cached reflection wrapper resolving RimTalk enums (`Append`, `System`, `Relative`) by name.
- **Context Pull (RimTalk -> RimMind)**:
  - `Source/Bridge/ContextPullBridge.cs`: registers `rimtalk_history` (`L4_History`, staleness 3000) via `RimMindAPI.MainThreadSnapshot.GetAsync` and explicit scenario relevance weights (`Dialogue=0.85`, `CrisisDialogue=0.80`, `Personality=0.55`, `AdvisorDecision=0.35`, `Decision/AgentDecision=0.30`, `Memory=0.10`, `Storyteller=0.05`) cleaned up on `Unregister()`.
  - `Source/Bridge/RimTalkHistoryAdapter.cs`: typed message contract adapter preferring `ITuple`, named `Role`/`Message`/`Tick` members, then validated `Item1`/`Item2` fallback; triggers single structural failure disable on incompatible shapes.

## Invariants

- Never add compile-time references to RimTalk or sibling RimMind submodules (consume sibling data strictly through `RimMindAPI.Providers`).
- Wrap all reflection calls in `try-catch` via `RimMindAPI.Bridges.CreateReflectionAccessor`.
- Keep per-module RimTalk source IDs distinct so `RimTalkApiShim.Cleanup` removes only its own hooks and prompt entries.
- Settings changes affecting push/pull registration require restart; keep Scribe keys in `BridgeRimTalkSettings.cs` backward-compatible.

## Verification

```bash
dotnet test Tests/RimMindBridgeRimTalk.Tests.csproj -c Release -m:2 /p:BuildInParallel=false
dotnet build Source/RimMindBridgeRimTalk.csproj -c Release -m:2 /p:BuildInParallel=false
```
