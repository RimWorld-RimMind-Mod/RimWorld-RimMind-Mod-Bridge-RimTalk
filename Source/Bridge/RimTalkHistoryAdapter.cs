using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using RimMind.Application.Features.Bridges;

namespace RimMind.Bridge.RimTalk.Bridge
{
    internal readonly struct RimTalkMessageEntry
    {
        public RimTalkMessageEntry(string roleLabel, string content, long? tick)
        {
            RoleLabel = roleLabel;
            Content = content;
            Tick = tick;
        }

        public string RoleLabel { get; }
        public string Content { get; }
        public long? Tick { get; }
    }

    /// <summary>
    /// Typed adapter for reading RimTalk history message items without fragile inline tuple field probing.
    /// Resolution order per runtime type:
    /// 1. Named contract properties/fields (Role/Speaker/Sender + Message/Content/Text + optional Tick/Timestamp).
    /// 2. Typed <see cref="ITuple"/> interface (covers ValueTuple and Tuple directly without per-field reflection).
    /// 3. Validated legacy Item1/Item2(/Item3) structural fallback cached once per runtime type.
    /// </summary>
    internal sealed class RimTalkHistoryAdapter
    {
        private static readonly string[] RoleMemberNames = { "Role", "role", "Speaker", "speaker", "Sender", "sender" };
        private static readonly string[] MessageMemberNames = { "Message", "message", "Content", "content", "Text", "text" };
        private static readonly string[] TickMemberNames = { "Tick", "tick", "Timestamp", "timestamp", "CreatedTick", "Item3" };

        private readonly ReflectionAccessor _accessor;
        private readonly ConcurrentDictionary<Type, MessageBinding> _bindingCache =
            new ConcurrentDictionary<Type, MessageBinding>();

        public RimTalkHistoryAdapter(ReflectionAccessor accessor)
        {
            _accessor = accessor ?? throw new ArgumentNullException(nameof(accessor));
        }

        public void ClearCache() => _bindingCache.Clear();

        public bool TryReadMessage(object item, out RimTalkMessageEntry entry)
        {
            entry = default;
            if (item == null) return false;

            // Fast path: typed ITuple (covers C# ValueTuple<TRole, string> and ValueTuple<TRole, string, long/int>)
            // without reflecting on Item1/Item2/Item3 fields.
            if (item is ITuple tuple)
            {
                if (tuple.Length < 2)
                    return false;

                string roleLabel = FormatRoleLabel(tuple[0]);
                string content = tuple[1]?.ToString() ?? string.Empty;
                long? tick = tuple.Length >= 3 ? TryConvertTick(tuple[2]) : null;
                entry = new RimTalkMessageEntry(roleLabel, content, tick);
                return true;
            }

            var binding = _bindingCache.GetOrAdd(item.GetType(), ResolveBinding);
            if (!binding.IsValid)
                return false;

            string boundRole = FormatRoleLabel(binding.ReadRole(item));
            string boundContent = binding.ReadMessage(item)?.ToString() ?? string.Empty;
            long? boundTick = TryConvertTick(binding.ReadTick(item));
            entry = new RimTalkMessageEntry(boundRole, boundContent, boundTick);
            return true;
        }

        private MessageBinding ResolveBinding(Type type)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;

            // 1. Prefer explicit semantic contract members (Role/Message/Tick)
            var roleReader = FindMemberReader(type, RoleMemberNames, flags);
            var msgReader = FindMemberReader(type, MessageMemberNames, flags);

            // 2. Fallback to validated Item1/Item2 for legacy duck-typed message classes
            if (roleReader == null || msgReader == null)
            {
                roleReader = FindMemberReader(type, new[] { "Item1" }, flags);
                msgReader = FindMemberReader(type, new[] { "Item2" }, flags);
            }

            if (roleReader == null || msgReader == null)
                return MessageBinding.Invalid;

            var tickReader = FindMemberReader(type, TickMemberNames, flags);
            return new MessageBinding(roleReader, msgReader, tickReader);
        }

        private Func<object, object?>? FindMemberReader(Type type, string[] names, BindingFlags flags)
        {
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                var prop = _accessor.GetCachedProperty(type, name, flags, warnIfMissing: false);
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0)
                    return instance => prop.GetValue(instance);

                var field = _accessor.GetCachedField(type, name, flags, warnIfMissing: false);
                if (field != null)
                    return instance => field.GetValue(instance);
            }
            return null;
        }

        private static string FormatRoleLabel(object? roleValue)
        {
            string? label = roleValue?.ToString();
            return string.IsNullOrWhiteSpace(label) ? "?" : label!;
        }

        private static long? TryConvertTick(object? raw)
        {
            if (raw is int i) return i;
            if (raw is long l) return l;
            return null;
        }

        private sealed class MessageBinding
        {
            public static readonly MessageBinding Invalid = new MessageBinding(null, null, null);

            private readonly Func<object, object?>? _roleReader;
            private readonly Func<object, object?>? _messageReader;
            private readonly Func<object, object?>? _tickReader;

            public MessageBinding(
                Func<object, object?>? roleReader,
                Func<object, object?>? messageReader,
                Func<object, object?>? tickReader)
            {
                _roleReader = roleReader;
                _messageReader = messageReader;
                _tickReader = tickReader;
            }

            public bool IsValid => _roleReader != null && _messageReader != null;
            public object? ReadRole(object instance) => _roleReader?.Invoke(instance);
            public object? ReadMessage(object instance) => _messageReader?.Invoke(instance);
            public object? ReadTick(object instance) => _tickReader?.Invoke(instance);
        }
    }
}
