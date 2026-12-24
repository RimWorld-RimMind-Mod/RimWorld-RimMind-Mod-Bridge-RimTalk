using RimMind.Application.Common.Constants;
using RimMind.Bridge.RimTalk.Detection;
using RimMind.Bridge.RimTalk.Settings;
using Verse;

namespace RimMind.Bridge.RimTalk.Bridge
{
    public static class DialogueGate
    {
        public static bool ShouldSkipDialogue(Pawn? pawn, string? triggerType)
        {
            // pawn reserved for future per-pawn gating; currently global gate.
            if (!RimTalkDetector.IsRimTalkActive) return false;

            var settings = BridgeRimTalkSettings.Get();

            return triggerType switch
            {
                DialogueTriggerKinds.Chitchat => settings.ShouldGateChitchat,
                DialogueTriggerKinds.Auto => settings.ShouldGateAutoDialogue,
                DialogueTriggerKinds.PlayerInput => settings.ShouldGatePlayerDialogue,
                _ => false
            };
        }

        public static bool ShouldSkipFloatMenuOption()
        {
            if (!RimTalkDetector.IsRimTalkActive) return false;

            return BridgeRimTalkSettings.Get().ShouldGatePlayerDialogue;
        }
    }
}
