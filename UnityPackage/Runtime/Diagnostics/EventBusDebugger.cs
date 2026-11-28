#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Editor-only trace hub powering the Event Debugger window. Bus instances register as weak references
    /// and emit publish/delivery records only while at least one recorder is active.
    /// </summary>
    /// <remarks>
    /// Compiled only in the Unity Editor (zero footprint in player builds). All public/internal members are
    /// thread-safe. Holds <see cref="WeakReference{T}"/> of <see cref="object"/> so diagnostics never couple
    /// upward to concrete bus implementations.
    /// </remarks>
    internal static class EventBusDebugger
    {
        internal enum EntryKind : byte
        {
            /// <summary>Publish call: subject fired the event.</summary>
            Publish,

            /// <summary>Delivery call: event reached the subject listener.</summary>
            Delivery,
        }

        /// <summary>Immutable trace entry storing <see cref="Type"/> references so capture formats zero strings.</summary>
        internal readonly struct TraceEntry
        {
            /// <summary>Monotonically increasing contiguous sequence number for incremental polling.</summary>
            public readonly long Sequence;

            /// <summary>Correlates a root publish with all chained publishes and deliveries across buses.</summary>
            public readonly long ChainId;

            /// <summary>UTC ticks captured when the entry was recorded.</summary>
            public readonly long TimestampTicks;

            public readonly Type EventType;

            /// <summary>Publisher for <see cref="EntryKind.Publish"/> (null when unresolved), listener for <see cref="EntryKind.Delivery"/>.</summary>
            public readonly Type SubjectType;

            public readonly int BusId;

            /// <summary>Chain nesting depth: 0 for root publishes, +1 per nested publish or delivery.</summary>
            public readonly int Depth;

            public readonly EntryKind Kind;

            public TraceEntry(long sequence, long chainId, long timestampTicks, Type eventType, Type subjectType, int busId, int depth, EntryKind kind)
            {
                Sequence = sequence;
                ChainId = chainId;
                TimestampTicks = timestampTicks;
                EventType = eventType;
                SubjectType = subjectType;
                BusId = busId;
                Depth = depth;
                Kind = kind;
            }
        }

        /// <summary>Snapshot of one bus entry shown in the Event Debugger filter menu.</summary>
        internal readonly struct BusSnapshot
        {
            public readonly int Id;

            /// <summary>Custom name assigned by the bus, or default "EventBus N".</summary>
            public readonly string DisplayName;

            public readonly bool IsDisposed;

            public BusSnapshot(int id, string displayName, bool isDisposed)
            {
                Id = id;
                DisplayName = displayName;
                IsDisposed = isDisposed;
            }
        }

        private sealed class BusRecord
        {
            public int Id;
            public string DefaultName;
            public string CustomName;
            public bool IsDisposed;
            public int EntryCount;

            // Weak reference avoids pinning abandoned buses and keeps Diagnostics decoupled from concrete bus types.
            public WeakReference<object> Bus;

            public string DisplayName => CustomName ?? DefaultName;

            public bool IsGone => IsDisposed || !Bus.TryGetTarget(out _);
        }

        /// <summary>Fixed ring-buffer ceiling so long Editor sessions never grow unbounded.</summary>
        internal const int Capacity = 10000;

        private static readonly object gate = new();

        private static readonly List<BusRecord> buses = new();
        private static readonly Dictionary<int, BusRecord> busesById = new();

        // Lazily allocated on first recorded entry so sessions without the window allocate 0 B.
        private static TraceEntry[] entries;
        private static int oldestIndex;
        private static int entryCount;

        private static long nextSequence;
        private static long nextChain;
        private static int nextBusId;
        private static int version;
        private static int clearCount;
        private static int recorderCount;

        // Active listener executing on this thread so nested publishes attribute their publisher without stack walks.
        [ThreadStatic] private static Type currentHandler;

        // Active chain identifier minted at depth 0 on this thread.
        [ThreadStatic] private static long currentChain;

        /// <summary>True while at least one recorder is active. Single flag check on the editor publish path.</summary>
        internal static bool IsRecording => Volatile.Read(ref recorderCount) > 0;

        /// <summary>Monotonic change counter polled cheaply by UI windows before copying entries.</summary>
        internal static int Version => Volatile.Read(ref version);

        /// <summary>Incremented on <see cref="Clear"/> so windows discard cached rows.</summary>
        internal static int ClearCount => Volatile.Read(ref clearCount);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration()
        {
            // Reset stale main-thread context and reclaim gone buses across disabled-Domain-Reload Play Mode runs.
            // recorderCount is deliberately preserved because open EditorWindow instances remain active across Play Mode.
            currentHandler = null;
            currentChain = 0;
            PruneGoneBuses();
        }

        /// <summary>Activates recording for one consumer. Pair with <see cref="RemoveRecorder"/>.</summary>
        internal static void AddRecorder()
        {
            Interlocked.Increment(ref recorderCount);
        }

        /// <summary>Deactivates recording for one consumer. Clamped at zero so unbalanced calls stay safe.</summary>
        internal static void RemoveRecorder()
        {
            int current;
            do
            {
                current = Volatile.Read(ref recorderCount);
                if (current == 0)
                {
                    return;
                }
            }
            while (Interlocked.CompareExchange(ref recorderCount, current - 1, current) != current);
        }

        /// <summary>Registers a bus instance and returns its debugger identifier.</summary>
        internal static int Register(object bus)
        {
            lock (gate)
            {
                int id = ++nextBusId;

                // Omit '#' from default names because Unity editor menus parse trailing "#N" as Shift+N shortcuts.
                BusRecord record = new() { Id = id, DefaultName = $"EventBus {id}", Bus = new WeakReference<object>(bus) };
                buses.Add(record);
                busesById.Add(id, record);
                version++;
                return id;
            }
        }

        /// <summary>Marks a bus disposed; retains it while trace entries still reference it.</summary>
        internal static void Unregister(int busId)
        {
            lock (gate)
            {
                if (busesById.TryGetValue(busId, out BusRecord record) && !record.IsDisposed)
                {
                    record.IsDisposed = true;
                    PruneIfUnreferenced(record);
                    version++;
                }
            }
        }

        /// <summary>Assigns a custom display name; null or whitespace restores the default.</summary>
        internal static void SetBusName(int busId, string name)
        {
            lock (gate)
            {
                if (busesById.TryGetValue(busId, out BusRecord record))
                {
                    record.CustomName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
                    version++;
                }
            }
        }

        /// <summary>Removes disposed or garbage-collected buses that have zero retained trace entries.</summary>
        internal static void PruneGoneBuses()
        {
            lock (gate)
            {
                bool hasRemoved = false;
                for (int index = buses.Count - 1; index >= 0; index--)
                {
                    BusRecord record = buses[index];
                    if (record.EntryCount <= 0 && record.IsGone)
                    {
                        buses.RemoveAt(index);
                        busesById.Remove(record.Id);
                        hasRemoved = true;
                    }
                }
                if (hasRemoved)
                {
                    version++;
                }
            }
        }

        /// <summary>Populates <paramref name="target"/> with known buses in creation order after pruning gone entries.</summary>
        internal static void GetBuses(List<BusSnapshot> target)
        {
            target.Clear();
            lock (gate)
            {
                for (int index = buses.Count - 1; index >= 0; index--)
                {
                    PruneIfUnreferenced(buses[index]);
                }
                foreach (BusRecord record in buses)
                {
                    target.Add(new BusSnapshot(record.Id, record.DisplayName, record.IsGone));
                }
            }
        }

        /// <summary>Records one publish event and resolves its publisher from active handler state or the call stack.</summary>
        internal static void RecordPublish(int busId, Type eventType, int depth)
        {
            if (depth == 0)
            {
                currentChain = Interlocked.Increment(ref nextChain);
            }
            Type publisher = currentHandler ?? ResolveExternalPublisher();
            Append(busId, EntryKind.Publish, depth, eventType, publisher);
        }

        /// <summary>Records one delivery to a listener.</summary>
        internal static void RecordDelivery(int busId, Type eventType, Type listenerType, int depth)
        {
            Append(busId, EntryKind.Delivery, depth, eventType, listenerType);
        }

        /// <summary>Sets the active handler type on this thread and returns the prior value for <see cref="EndHandler"/>.</summary>
        internal static Type BeginHandler(Type listenerType)
        {
            Type previous = currentHandler;
            currentHandler = listenerType;
            return previous;
        }

        internal static void EndHandler(Type previous)
        {
            currentHandler = previous;
        }

        /// <summary>Discards retained trace entries and prunes disposed or collected buses; live buses remain registered.</summary>
        internal static void Clear()
        {
            lock (gate)
            {
                oldestIndex = 0;
                entryCount = 0;
                for (int index = buses.Count - 1; index >= 0; index--)
                {
                    BusRecord record = buses[index];
                    record.EntryCount = 0;
                    PruneIfUnreferenced(record);
                }
                clearCount++;
                version++;
            }
        }

        /// <summary>
        /// Appends all retained entries newer than <paramref name="sinceSequence"/> to <paramref name="target"/>
        /// in chronological order and returns the newest sequence observed. Pass -1 to read all retained entries.
        /// </summary>
        internal static long CopyEntriesSince(long sinceSequence, List<TraceEntry> target)
        {
            lock (gate)
            {
                if (entryCount == 0)
                {
                    return sinceSequence;
                }

                long oldestSequence = entries[oldestIndex].Sequence;
                long newestSequence = oldestSequence + entryCount - 1;
                long firstSequence = Math.Max(sinceSequence + 1, oldestSequence);
                for (long sequence = firstSequence; sequence <= newestSequence; sequence++)
                {
                    target.Add(entries[(oldestIndex + (int)(sequence - oldestSequence)) % Capacity]);
                }
                return Math.Max(sinceSequence, newestSequence);
            }
        }

        private static void Append(int busId, EntryKind kind, int depth, Type eventType, Type subjectType)
        {
            long timestampTicks = DateTime.UtcNow.Ticks;
            lock (gate)
            {
                entries ??= new TraceEntry[Capacity];
                if (entryCount == Capacity)
                {
                    if (busesById.TryGetValue(entries[oldestIndex].BusId, out BusRecord evicted))
                    {
                        evicted.EntryCount--;
                        PruneIfUnreferenced(evicted);
                    }
                    oldestIndex = (oldestIndex + 1) % Capacity;
                    entryCount--;
                }

                entries[(oldestIndex + entryCount) % Capacity] =
                    new TraceEntry(nextSequence++, currentChain, timestampTicks, eventType, subjectType, busId, depth, kind);
                entryCount++;
                if (busesById.TryGetValue(busId, out BusRecord record))
                {
                    record.EntryCount++;
                }
                version++;
            }
        }

        /// <summary>Caller must hold <see cref="gate"/>.</summary>
        private static void PruneIfUnreferenced(BusRecord record)
        {
            if (record.EntryCount <= 0 && record.IsGone)
            {
                buses.Remove(record);
                busesById.Remove(record.Id);
            }
        }

        /// <summary>Walks past package frames and unwraps compiler-generated closures/state machines to name the caller.</summary>
        private static Type ResolveExternalPublisher()
        {
            StackTrace stackTrace = new(2, false);
            for (int index = 0; index < stackTrace.FrameCount; index++)
            {
                Type type = stackTrace.GetFrame(index)?.GetMethod()?.DeclaringType;
                if (type == null || type.Assembly == typeof(EventBusDebugger).Assembly)
                {
                    continue;
                }
                while (type.DeclaringType != null && type.Name.IndexOf('<') >= 0)
                {
                    type = type.DeclaringType;
                }
                return type;
            }
            return null;
        }
    }
}
#endif
