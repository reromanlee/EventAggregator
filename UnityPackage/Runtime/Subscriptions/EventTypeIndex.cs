using System.Threading;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Assigns dense, process-wide integer indices per event type so <see cref="IEventBus.Publish{TEvent}"/>
    /// resolves listener groups by array offset instead of hashing <see cref="System.Type"/>.
    /// </summary>
    /// <remarks>
    /// Never reset <see cref="lastIndex"/> on <c>SubsystemRegistration</c>: generic static fields
    /// (<see cref="EventTypeIndex{TEvent}.Value"/>) persist across Play Mode entries when Domain Reload is
    /// disabled, so resetting the counter would cause duplicate indices and invalid casts.
    /// </remarks>
    internal static class EventTypeIndex
    {
        private static int lastIndex = -1;

        internal static int Next()
        {
            return Interlocked.Increment(ref lastIndex);
        }
    }

    /// <summary>
    /// Monotonic index of <typeparamref name="TEvent"/>, initialized once per AppDomain by the thread-safe type constructor.
    /// </summary>
    /// <typeparam name="TEvent">Event type.</typeparam>
    internal static class EventTypeIndex<TEvent>
    {
        internal static readonly int Value = EventTypeIndex.Next();
    }
}
