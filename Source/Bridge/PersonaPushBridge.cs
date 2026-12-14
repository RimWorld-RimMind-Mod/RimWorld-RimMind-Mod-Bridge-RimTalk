using RimMind.Bridge.RimTalk.Detection;
using RimMind.Bridge.RimTalk.Settings;
using RimMind.Application.Common.Interfaces.Extension;

namespace RimMind.Bridge.RimTalk.Bridge
{
    public sealed class PersonaPushBridge : IBridgeModule
    {
        private const string RimTalkSourceModId = "RimMind.Bridge.RimTalk.Persona";

        public string Id => "persona_push";
        public string OwnerModId => RimTalkBridgeCoordinator.OwnerModId;
        public bool IsRegistered { get; private set; }

        public void Register()
        {
            if (IsRegistered) return;
            if (!RimTalkDetector.IsRimTalkApiAvailable) return;

            var settings = BridgeRimTalkSettings.Get();
            if (!settings.enableContextPush || !settings.pushPersonality) return;

            RegisterPersonaVariables();

            if (settings.injectPersonaToTraits || settings.injectPersonaToMood)
                RegisterPersonaHooks();

            IsRegistered = true;
        }

        private void RegisterPersonaVariables()
        {
            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_persona_desc",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.PersonalityDescription,
                    pawn),
                "RimMind personality description",
                40
            );

            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_persona_work",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.PersonalityWorkTendencies,
                    pawn),
                "RimMind work tendencies",
                45
            );

            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_persona_social",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.PersonalitySocialTendencies,
                    pawn),
                "RimMind social tendencies",
                45
            );

            RimTalkApiShim.RegisterPawnVariable(
                RimTalkSourceModId,
                "rimmind_persona_narrative",
                pawn => RimMindProviderReader.GetPawn(
                    RimMindProviderReader.PersonalityNarrative,
                    pawn),
                "RimMind AI narrative",
                55
            );
        }

        private void RegisterPersonaHooks()
        {
            var settings = BridgeRimTalkSettings.Get();

            if (settings.injectPersonaToTraits)
            {
                RimTalkApiShim.RegisterPawnHook(
                    RimTalkSourceModId,
                    "Traits",
                    "Append",
                    (pawn, existing) =>
                    {
                        var formatted = PersonaFormatter.BuildFullProfile(
                            RimMindProviderReader.GetPawn(
                                RimMindProviderReader.PersonalityDescription,
                                pawn),
                            RimMindProviderReader.GetPawn(
                                RimMindProviderReader.PersonalityWorkTendencies,
                                pawn),
                            RimMindProviderReader.GetPawn(
                                RimMindProviderReader.PersonalitySocialTendencies,
                                pawn));
                        if (string.IsNullOrEmpty(formatted)) return existing;
                        return existing + "\n" + formatted;
                    },
                    90
                );
            }

            if (settings.injectPersonaToMood)
            {
                RimTalkApiShim.RegisterPawnHook(
                    RimTalkSourceModId,
                    "Mood",
                    "Append",
                    (pawn, existing) =>
                    {
                        var narrative = RimMindProviderReader.GetPawn(
                            RimMindProviderReader.PersonalityNarrative,
                            pawn);
                        if (string.IsNullOrEmpty(narrative))
                            return existing;

                        return existing + "\n[AI Narrative] " + narrative;
                    },
                    90
                );
            }
        }

        public void Unregister()
        {
            if (!IsRegistered) return;
            RimTalkApiShim.Cleanup(RimTalkSourceModId);
            IsRegistered = false;
        }
    }
}
