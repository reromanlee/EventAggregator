using System;
using System.Collections.Generic;
using System.Threading;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Non-generic control surface over <see cref="EventListeners{TEvent}"/> for uniform bus disposal.
    /// </summary>
    internal interface IEventListeners
    {
        /// <summary>Deactivates every subscription and releases all listener references.</summary>
        void Clear();
    }

    /// <summary>
    /// Subscriptions for one event type stored in an append-only array exposed via immutable
    /// <see cref="ListenerSnapshot{TEvent}"/> instances for lock-free, allocation-free publishing.
    /// </summary>
    /// <remarks>
    /// Mutations run strictly under the owning bus lock. Slots in one array are written once and only cleared
    /// on removal, and compaction always allocates a fresh array, so active publishers never visit newcomers or
    /// duplicate listeners. Compacting when holes exceed live listeners keeps subscribe and unsubscribe amortized O(1).
    /// </remarks>
    /// <typeparam name="TEvent">Event type handled by this group.</typeparam>
    internal sealed class EventListeners<TEvent> : IEventListeners
    {
        private const int MinimumCapacity = 4;

        // Linear scan beats dictionary hashing up to 8 listeners; larger groups promote to an identity hash map.
        private const int LookupThreshold = 8;

        // Written with release semantics; read plainly after the owning bus's acquire barrier on groups.
        private ListenerSnapshot<TEvent> snapshot = ListenerSnapshot<TEvent>.Empty;
        private int activeCount;
        private int holeCount;
        private Dictionary<IEventListener<TEvent>, Subscription<TEvent>> lookup;

        /// <summary>Current immutable dispatch view. Never null.</summary>
        public ListenerSnapshot<TEvent> Snapshot => snapshot;

        /// <summary>
        /// Atomic lock-free presence flag: <see cref="Reset"/> restores <see cref="ListenerSnapshot{TEvent}.Empty"/>
        /// whenever <see cref="activeCount"/> reaches zero, so <c>snapshot.Count &gt; 0</c> matches active presence.
        /// </summary>
        public bool HasActiveListeners => snapshot.Count > 0;

        /// <summary>Adds a listener unless already present. Returns false on duplicate.</summary>
        public bool Add(IEventListener<TEvent> listener)
        {
            if (Find(listener) != null)
            {
                return false;
            }

            Subscription<TEvent>[] subscriptions = snapshot.Subscriptions;
            int count = snapshot.Count;
            if (count == subscriptions.Length)
            {
                subscriptions = Compact(Math.Max(MinimumCapacity, (activeCount + 1) * 2), out count);
            }

            Subscription<TEvent> subscription = new(listener, count);
            subscriptions[count] = subscription;
            activeCount++;
            PublishSnapshot(subscriptions, count + 1);

            if (lookup != null)
            {
                lookup.Add(listener, subscription);
            }
            else if (activeCount > LookupThreshold)
            {
                BuildLookup();
            }
            return true;
        }

        /// <summary>Removes a listener by reference identity. Returns false when absent.</summary>
        public bool Remove(IEventListener<TEvent> listener)
        {
            Subscription<TEvent> subscription = Find(listener);
            return subscription != null && Remove(subscription);
        }

        /// <summary>Removes a specific subscription node. Returns false when already deactivated.</summary>
        public bool Remove(Subscription<TEvent> subscription)
        {
            if (!subscription.IsActive)
            {
                return false;
            }

            subscription.Deactivate();
            lookup?.Remove(subscription.Listener);
            activeCount--;

            if (activeCount == 0)
            {
                Reset();
                return true;
            }

            Subscription<TEvent>[] subscriptions = snapshot.Subscriptions;
            int slotIndex = subscription.Index;
            if ((uint)slotIndex < (uint)subscriptions.Length && ReferenceEquals(subscriptions[slotIndex], subscription))
            {
                subscriptions[slotIndex] = null;
                holeCount++;
            }

            if (holeCount > activeCount)
            {
                Subscription<TEvent>[] compacted = Compact(Math.Max(MinimumCapacity, activeCount * 2), out int count);
                PublishSnapshot(compacted, count);
            }
            return true;
        }

        public void Clear()
        {
            Subscription<TEvent>[] subscriptions = snapshot.Subscriptions;
            int count = snapshot.Count;
            for (int index = 0; index < count; index++)
            {
                subscriptions[index]?.Deactivate();
            }
            activeCount = 0;
            Reset();
        }

        private Subscription<TEvent> Find(IEventListener<TEvent> listener)
        {
            if (lookup != null)
            {
                return lookup.TryGetValue(listener, out Subscription<TEvent> found) ? found : null;
            }

            Subscription<TEvent>[] subscriptions = snapshot.Subscriptions;
            int count = snapshot.Count;
            for (int index = 0; index < count; index++)
            {
                Subscription<TEvent> subscription = subscriptions[index];
                if (subscription != null && ReferenceEquals(subscription.Listener, listener))
                {
                    return subscription;
                }
            }
            return null;
        }

        /// <summary>Copies active subscriptions in order into a fresh array; caller publishes the snapshot.</summary>
        private Subscription<TEvent>[] Compact(int capacity, out int count)
        {
            Subscription<TEvent>[] current = snapshot.Subscriptions;
            int used = snapshot.Count;
            Subscription<TEvent>[] next = new Subscription<TEvent>[capacity];
            count = 0;
            for (int index = 0; index < used; index++)
            {
                Subscription<TEvent> subscription = current[index];
                if (subscription != null)
                {
                    subscription.Index = count;
                    next[count++] = subscription;
                }
            }
            holeCount = 0;
            return next;
        }

        /// <summary>Release write ensuring publishers observing the snapshot see all populated slots.</summary>
        private void PublishSnapshot(Subscription<TEvent>[] subscriptions, int count)
        {
            Volatile.Write(ref snapshot, new ListenerSnapshot<TEvent>(subscriptions, count));
        }

        private void BuildLookup()
        {
            lookup = new Dictionary<IEventListener<TEvent>, Subscription<TEvent>>(
                activeCount * 2, IdentityComparer<IEventListener<TEvent>>.Instance);

            Subscription<TEvent>[] subscriptions = snapshot.Subscriptions;
            int count = snapshot.Count;
            for (int index = 0; index < count; index++)
            {
                Subscription<TEvent> subscription = subscriptions[index];
                if (subscription != null)
                {
                    lookup.Add(subscription.Listener, subscription);
                }
            }
        }

        /// <summary>Releases backing arrays and lookup when empty so idle event types retain minimal memory.</summary>
        private void Reset()
        {
            Volatile.Write(ref snapshot, ListenerSnapshot<TEvent>.Empty);
            holeCount = 0;
            lookup = null;
        }
    }
}
