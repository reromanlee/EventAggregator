namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Shared subscription record for one listener on one event type. All snapshots referencing the listener
    /// share this node so deactivation stops in-flight deliveries immediately on the calling thread.
    /// </summary>
    /// <typeparam name="TEvent">Event type handled by the listener.</typeparam>
    internal sealed class Subscription<TEvent>
    {
        public readonly IEventListener<TEvent> Listener;

        /// <summary>
        /// Cached Unity object reference, or null for plain C# listeners, avoiding a type cast per delivery.
        /// </summary>
        public readonly UnityEngine.Object UnityObject;

        /// <summary>Current slot index inside the owning group array; accessed strictly under the bus lock.</summary>
        public int Index;

        // Deliberately non-volatile: readers already executed the bus's acquire fence, and a volatile read
        // would emit a full IL2CPP memory fence per listener. Same-thread deactivation is always visible at once.
        private bool isActive = true;

        public Subscription(IEventListener<TEvent> listener, int index)
        {
            Listener = listener;
            UnityObject = listener as UnityEngine.Object;
            Index = index;
        }

        public bool IsActive => isActive;

        /// <summary>
        /// True when the listener is a destroyed Unity object checked on the Unity main thread.
        /// Plain C# listeners short-circuit on the first null check; off-main-thread publishes skip
        /// main-thread-affine native liveness checks without adding an IL2CPP memory fence.
        /// </summary>
        public bool IsDestroyed => UnityObject is not null && UnityMainThread.IsCurrentRelaxed && UnityObject == null;

        public void Deactivate()
        {
            isActive = false;
        }
    }
}
