namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Type-keyed publish/subscribe event bus decoupling producers from consumers.
    /// </summary>
    /// <remarks>
    /// Listeners match the exact compile-time <typeparamref name="TEvent"/> argument of
    /// <see cref="Publish{TEvent}"/>. Struct payloads flow generically with zero boxing.
    /// </remarks>
    public interface IEventBus
    {
        /// <summary>
        /// Synchronously delivers <paramref name="payload"/> to every listener currently subscribed to
        /// <typeparamref name="TEvent"/> in subscription order.
        /// </summary>
        /// <remarks>
        /// Publishing with no subscribers is a silent no-op. Exceptions thrown by one listener are isolated
        /// and reported while remaining listeners still execute. Listeners unsubscribed mid-publish stop
        /// immediately; listeners subscribed mid-publish receive from the next publish onward.
        /// </remarks>
        /// <typeparam name="TEvent">Exact event type used to select listeners.</typeparam>
        /// <param name="payload">Event value delivered to each subscribed listener.</param>
        void Publish<TEvent>(TEvent payload);

        /// <summary>
        /// Subscribes <paramref name="listener"/> to events of type <typeparamref name="TEvent"/>.
        /// Duplicate subscriptions of the same reference are ignored.
        /// </summary>
        /// <remarks>
        /// The bus holds a strong reference until <see cref="Unsubscribe{TEvent}"/> or disposal.
        /// Classes implementing multiple listener interfaces must specify the event type explicitly:
        /// <c>Subscribe&lt;ScoreChanged&gt;(this)</c>.
        /// </remarks>
        /// <typeparam name="TEvent">Event type to receive.</typeparam>
        /// <param name="listener">Reference-type listener identified by object identity.</param>
        void Subscribe<TEvent>(IEventListener<TEvent> listener);

        /// <summary>
        /// Unsubscribes <paramref name="listener"/> from <typeparamref name="TEvent"/>. No-op when absent.
        /// </summary>
        /// <remarks>
        /// Takes effect immediately on the calling thread, including remaining deliveries of an active publish.
        /// </remarks>
        /// <typeparam name="TEvent">Event type to stop receiving.</typeparam>
        /// <param name="listener">Previously subscribed listener reference.</param>
        void Unsubscribe<TEvent>(IEventListener<TEvent> listener);

        /// <summary>
        /// Returns whether at least one listener is currently subscribed to <typeparamref name="TEvent"/>.
        /// Lock-free and allocation-free.
        /// </summary>
        /// <typeparam name="TEvent">Event type to query.</typeparam>
        bool HasListeners<TEvent>();
    }
}
