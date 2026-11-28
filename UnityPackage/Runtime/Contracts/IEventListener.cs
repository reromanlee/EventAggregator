namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Consumer contract for events of type <typeparamref name="TEvent"/> published via <see cref="IEventBus"/>.
    /// </summary>
    /// <remarks>
    /// Contravariant in <typeparamref name="TEvent"/> so a base-event listener may be explicitly subscribed to
    /// a derived reference-type event. Implementations must be reference types (classes).
    /// </remarks>
    /// <typeparam name="TEvent">Event payload type handled by this listener.</typeparam>
    public interface IEventListener<in TEvent>
    {
        /// <summary>
        /// Handles one published <typeparamref name="TEvent"/> synchronously on the publishing thread.
        /// Exceptions are isolated by the bus so other listeners still execute.
        /// </summary>
        /// <param name="payload">Published event payload.</param>
        void Handle(TEvent payload);
    }
}
