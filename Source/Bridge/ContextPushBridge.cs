using System.Text;
using RimMind.Bridge.RimTalk.Detection;
using RimMind.Bridge.RimTalk.Settings;
using RimMind.Application.Common.Interfaces.Extension;

namespace RimMind.Bridge.RimTalk.Bridge
{
    public sealed class ContextPushBridge : IBridgeModule
    {
        private const string RimTalkSourceModId = "RimMind.Bridge.RimTalk.Push";

        public string Id => "context_push";
        public string OwnerModId => RimTalkBridgeCoordinator.OwnerModId;
        public bool IsRegistered { get; private set; }

        public void Register()
        {
            if (IsRegistered) return;
            if (!RimTalkDetector.IsRimTalkApiAvailable) return;

            var settings = BridgeRimTalkSettings.Get();
            RimTalkContextPushPlan plan = RimTalkContextPushPlan.Build(settings);

            if (settings.enableContextPush)
            {
                if (plan.RegisterPersonality)
                    RegisterPersonalityVariable();

                if (plan.RegisterStoryteller)
                    RegisterStorytellerVariable();

                if (plan.RegisterMemory)
                    RegisterMemoryVariable();

                if (plan.RegisterShaping)
                    RegisterShapingVariable();

                if (plan.RegisterAdvisorLog)
                    RegisterAdvisorLogVariable();

                RegisterPromptEntry(plan);
            }

            IsRegistered = true;
        }

        private void RegisterPersonalityVariable()
        {
            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_personality",
                pawn =>
                {
                    var settings = BridgeRimTalkSettings.Get();
                    var sb = new StringBuilder();

                    if (!settings.injectPersonaToTraits)
                    {
                        var description = RimMindProviderReader.GetPawn(
                            RimMindProviderReader.PersonalityDescription,
                            pawn);
                        var workTendencies = RimMindProviderReader.GetPawn(
                            RimMindProviderReader.PersonalityWorkTendencies,
                            pawn);
                        var socialTendencies = RimMindProviderReader.GetPawn(
                            RimMindProviderReader.PersonalitySocialTendencies,
                            pawn);
                        var profile = PersonaFormatter.BuildFullProfile(
                            description,
                            workTendencies,
                            socialTendencies);
                        if (!string.IsNullOrEmpty(profile))
                            sb.AppendLine(profile);
                    }

                    if (!settings.injectPersonaToMood)
                    {
                        var narrative = RimMindProviderReader.GetPawn(
                            RimMindProviderReader.PersonalityNarrative,
                            pawn);
                        if (!string.IsNullOrEmpty(narrative))
                            sb.AppendLine($"[AI] {narrative}");
                    }

                    return sb.ToString().TrimEnd();
                },
                "RimMind personality profile",
                50
            );
        }

        private void RegisterStorytellerVariable()
        {
            RimTalkApiShim.RegisterEnvironmentVariable(
                RimTalkSourceModId,
                "rimmind_storyteller",
                map => RimMindProviderReader.GetStatic(
                    RimMindProviderReader.StorytellerStateBrief),
                "RimMind storyteller state",
                80
            );
        }

        private void RegisterMemoryVariable()
        {
            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_memory",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.PawnMemoryBrief,
                    pawn),
                "RimMind memory data",
                60
            );
        }

        private void RegisterShapingVariable()
        {
            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_shaping",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.PersonalityShaping,
                    pawn),
                "RimMind shaping history",
                70
            );
        }

        private void RegisterAdvisorLogVariable()
        {
            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_advisor_log",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.AdvisorHistoryBrief,
                    pawn),
                "RimMind advisor history",
                80
            );
        }

        private static void RegisterPromptEntry(RimTalkContextPushPlan plan)
        {
            if (string.IsNullOrEmpty(plan.PromptContent)) return;

            RimTalkApiShim.AddPromptEntry(
                name: "RimMind Context",
                content: plan.PromptContent,
                roleName: "System",
                positionName: "Relative",
                sourceModId: RimTalkSourceModId
            );
        }

        public void Unregister()
        {
            if (!IsRegistered) return;
            RimTalkApiShim.Cleanup(RimTalkSourceModId);
            IsRegistered = false;
        }
    }
}
