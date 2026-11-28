using System;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Immutable view pairing one event type's subscription array with its active prefix length.
    /// Publishing the pair as one reference guarantees readers observe a consistent array and length
    /// without a second IL2CPP memory fence.
    /// </summary>
    /// <typeparam name="TEvent">Event type handled by the subscriptions.</typeparam>
    internal sealed class ListenerSnapshot<TEvent>
    {
        public static readonly ListenerSnapshot<TEvent> Empty = new(Array.Empty<Subscription<TEvent>>(), 0);

        /// <summary>Slots at or beyond <see cref="Count"/> belong to later snapshots; null slots are removed listeners.</summary>
        public readonly Subscription<TEvent>[] Subscriptions;

        public readonly int Count;

        public ListenerSnapshot(Subscription<TEvent>[] subscriptions, int count)
        {
            Subscriptions = subscriptions;
            Count = count;
        }
    }
}
