using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using RimMind.Application.Common.Interfaces.Context;
using RimMind.Application.Common.Interfaces.Extension;
using RimMind.Application.Common.Models.Context;
using RimMind.Application.Features.Bridges;
using RimMind.Bridge.RimTalk.Detection;
using RimMind.Bridge.RimTalk.Settings;
using RimMind.Domain.ValueObjects;
using RimMind.Presentation.Api;
using Verse;

namespace RimMind.Bridge.RimTalk.Bridge
{
    public sealed class ContextPullBridge : IBridgeModule
    {
        public const string RimTalkHistoryKey = "rimtalk_history";
        private const string TalkHistoryTypeName = "RimTalk.Data.TalkHistory";
        private const string GetMessageHistoryMethodName = "GetMessageHistory";
        private const int MaxHistoryMessages = 6;

        internal static readonly IReadOnlyDictionary<string, float> ScenarioRelevanceWeights =
            new Dictionary<string, float>(StringComparer.Ordinal)
            {
                [ScenarioIds.Dialogue] = 0.85f,
                [ScenarioIds.CrisisDialogue] = 0.80f,
                [ScenarioIds.Personality] = 0.55f,
                [ScenarioIds.Decision] = 0.30f,
                [ScenarioIds.AgentDecision] = 0.30f,
                [ScenarioIds.AdvisorDecision] = 0.35f,
                [ScenarioIds.Memory] = 0.10f,
                [ScenarioIds.Storyteller] = 0.05f
            };

        internal static readonly ReflectionAccessor Accessor =
            RimMindAPI.Bridges.CreateReflectionAccessor("[RimMind-Bridge-RimTalk]");

        private static readonly RimTalkHistoryAdapter HistoryAdapter =
            new RimTalkHistoryAdapter(Accessor);

        public string Id => "context_pull";
        public string OwnerModId => RimTalkBridgeCoordinator.OwnerModId;
        public bool IsRegistered { get; private set; }

        internal static void ConfigureTypesForTesting(Type? talkHistoryType)
        {
            Accessor.ResetForTesting();
            Accessor.SetCachedType(TalkHistoryTypeName, talkHistoryType);
            HistoryAdapter.ClearCache();
        }

        public void Register()
        {
            if (IsRegistered) return;
            if (!RimTalkDetector.IsRimTalkActive) return;
            var settings = BridgeRimTalkSettings.Get();
            if (!settings.enableContextPull || !settings.pullRimTalkHistory) return;

            Accessor.ResetStructuralFailure();

            if (RegisterRimTalkHistoryProvider())
                IsRegistered = true;
        }

        private bool RegisterRimTalkHistoryProvider()
        {
            if (ResolveGetMessageHistoryMethod() == null)
            {
                Accessor.WarnOnce(
                    "history_unavailable",
                    "[RimMind-Bridge-RimTalk] RimTalk history types not available, skipping provider registration.");
                return false;
            }
            RimMindAPI.Context.ContextKeys.Register(new ContextProviderDef(
                RimTalkHistoryKey, ContextLayer.L4_History, 0.5f,
                async (ctx, ct) =>
                {
                    if (ctx.PawnId <= 0 || Accessor.IsStructurallyDisabled) return null;
                    return await RimMindAPI.MainThreadSnapshot.GetAsync<string?>(() =>
                    {
                        var pawn = RimMindPawnLookup.FindPawnByNumber(ctx.PawnId);
                        if (!RimMindPawnLookup.IsActiveSpawnedColonist(pawn)) return null;
                        return BuildRimTalkHistoryContext(pawn!);
                    }, null, ct: ct).ConfigureAwait(false);
                }, OwnerModId, stalenessTicks: 3000)); // RimTalk history changes are external (no bus event): staleness only

            foreach (var kvp in ScenarioRelevanceWeights)
            {
                RimMindAPI.Context.RelevanceTable.Register(kvp.Key, RimTalkHistoryKey, kvp.Value);
            }
            return true;
        }

        private static MethodInfo? ResolveGetMessageHistoryMethod()
        {
            var talkHistoryType = Accessor.GetCachedType(TalkHistoryTypeName, warnIfMissing: true);
            if (talkHistoryType == null) return null;

            return Accessor.GetCachedMethod(
                talkHistoryType,
                GetMessageHistoryMethodName,
                BindingFlags.Public | BindingFlags.Static,
                warnIfMissing: true);
        }

        private string? BuildRimTalkHistoryContext(Pawn pawn)
        {
            try
            {
                if (Accessor.IsStructurallyDisabled) return null;
                var getMessageHistoryMethod = ResolveGetMessageHistoryMethod();
                if (getMessageHistoryMethod == null) return null;

                string pawnName = pawn.Name?.ToStringShort ?? pawn.LabelShort ?? string.Empty;
                if (pawn.Map == null) return null;
                var spawnedColonists = RimMindPawnLookup.GetSpawnedColonistsSafe(pawn.Map);
                if (spawnedColonists.Count == 0) return null;

                var candidates = new List<RelevantMessageCandidate>();

                for (int cIdx = 0; cIdx < spawnedColonists.Count; cIdx++)
                {
                    var otherPawn = spawnedColonists[cIdx];
                    if (otherPawn == null) continue;

                    var messages = getMessageHistoryMethod.Invoke(null,
                        new object?[] { otherPawn, true }) as IList;
                    if (messages == null || messages.Count == 0) continue;

                    bool isSelf = ReferenceEquals(otherPawn, pawn) || otherPawn.thingIDNumber == pawn.thingIDNumber;
                    int distanceFromTail = 0;

                    for (int mIdx = messages.Count - 1; mIdx >= 0; mIdx--)
                    {
                        var msg = messages[mIdx];
                        if (msg == null) continue;

                        if (!HistoryAdapter.TryReadMessage(msg, out var entry))
                        {
                            Accessor.MarkStructuralFailure(
                                "ContextPullBridge: RimTalk message contract mismatch (expected named Role/Message members, ITuple, or Item1/Item2); disabling RimTalk history pull.");
                            return null;
                        }

                        string content = entry.Content;
                        if (string.IsNullOrEmpty(content)) continue;

                        bool isRelevant = isSelf
                            || (pawnName.Length >= 3 && content.Contains(pawnName))
                            || (!string.IsNullOrEmpty(pawnName) && (
                                content.Contains($"[{pawnName}]")
                                || content.Contains($"{pawnName}:")
                                || content.Contains($"{pawnName},")));

                        if (!isRelevant) continue;

                        candidates.Add(new RelevantMessageCandidate(
                            entry.RoleLabel,
                            content,
                            entry.Tick,
                            distanceFromTail,
                            isSelf,
                            cIdx,
                            mIdx));

                        distanceFromTail++;
                        if (distanceFromTail >= MaxHistoryMessages)
                            break;
                    }
                }

                if (candidates.Count == 0) return null;

                var selected = candidates
                    .OrderBy(c => c.Tick.HasValue ? 0 : 1)
                    .ThenByDescending(c => c.Tick ?? long.MinValue)
                    .ThenBy(c => c.DistanceFromTail)
                    .ThenBy(c => c.IsSelf ? 0 : 1)
                    .ThenBy(c => c.ColonistOrder)
                    .Take(MaxHistoryMessages)
                    .OrderBy(c => c.Tick.HasValue ? 0 : 1)
                    .ThenBy(c => c.Tick ?? long.MaxValue)
                    .ThenByDescending(c => c.DistanceFromTail)
                    .ThenBy(c => c.IsSelf ? 0 : 1)
                    .ThenBy(c => c.ColonistOrder)
                    .ThenBy(c => c.MessageIndex)
                    .ToList();

                var sb = new StringBuilder();
                sb.AppendLine("[RimTalk Dialog History]");
                for (int i = 0; i < selected.Count; i++)
                {
                    var m = selected[i];
                    sb.AppendLine($"[{m.RoleLabel}] {m.Content}");
                }
                return sb.ToString().TrimEnd();
            }
            catch (Exception ex)
            {
                string fallbackName = pawn.Name?.ToStringShort ?? pawn.LabelShort ?? "?";
                RimMindErrors.Warn($"[RimMind-Bridge-RimTalk] BuildRimTalkHistoryContext failed for {fallbackName}: {ex.Message}");
                return null;
            }
        }

        public void Unregister()
        {
            if (!IsRegistered) return;
            RimMindAPI.Context.ContextKeys.Unregister(RimTalkHistoryKey);
            foreach (var scenarioId in ScenarioRelevanceWeights.Keys)
            {
                RimMindAPI.Context.RelevanceTable.Unregister(scenarioId, RimTalkHistoryKey);
            }
            Accessor.ResetStructuralFailure();
            IsRegistered = false;
        }

        private readonly struct RelevantMessageCandidate
        {
            public RelevantMessageCandidate(
                string roleLabel,
                string content,
                long? tick,
                int distanceFromTail,
                bool isSelf,
                int colonistOrder,
                int messageIndex)
            {
                RoleLabel = roleLabel;
                Content = content;
                Tick = tick;
                DistanceFromTail = distanceFromTail;
                IsSelf = isSelf;
                ColonistOrder = colonistOrder;
                MessageIndex = messageIndex;
            }

            public string RoleLabel { get; }
            public string Content { get; }
            public long? Tick { get; }
            public int DistanceFromTail { get; }
            public bool IsSelf { get; }
            public int ColonistOrder { get; }
            public int MessageIndex { get; }
        }
    }
}
