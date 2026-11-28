using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using Debug = UnityEngine.Debug;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Thread-safe, lock-free <see cref="IEventBus"/> optimized for high-frequency publishing across Unity platforms.
    /// </summary>
    /// <remarks>
    /// <para>Publish hot path: O(listeners), 0 B steady-state allocation, 0 locks, and strictly 1 memory fence per
    /// publish (acquire read of <see cref="groups"/>) regardless of listener count. Subscribe and unsubscribe are
    /// amortized O(1) under an internal lock never held while listener handlers run.</para>
    /// <para>Delivery and lifetime: synchronous on the publishing thread in subscription order; unsubscribing mid-publish
    /// stops remaining deliveries immediately; subscribing mid-publish applies from the next publish onward. Destroyed
    /// Unity objects are skipped and pruned on the main thread; post-dispose Publish, Unsubscribe, and HasListeners are
    /// no-ops. Listener exceptions are isolated and routed to the optional error handler or <see cref="Debug.LogException"/>.</para>
    /// <para>Diagnostics: recursion guard (limit 64 per thread) compiles only in Editor, Checked, Debug, and legacy
    /// Development builds (<c>UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS</c>). Event Debugger tracing
    /// (Window -> Analysis -> Event Debugger) compiles only in the Unity Editor and costs one flag check when idle.</para>
    /// </remarks>
    public sealed class EventBus : IEventBus, IDisposable
    {
#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
        /// <summary>
        /// Maximum per-thread nested publish depth before cancelling a runaway cycle across all bus instances.
        /// </summary>
        private const int MaximumPublishDepth = 64;

        [ThreadStatic] private static int publishDepth;

        // Cancels remaining publishes in a runaway fan-out chain on this thread so unwinding stays linear.
        [ThreadStatic] private static bool isRunawayChainCancelled;
#endif

        // Indexed by EventTypeIndex<TEvent>.Value. Acquire read of this array is the publish path's sole memory fence.
        private volatile IEventListeners[] groups = Array.Empty<IEventListeners>();

        // Serializes mutations; never held while invoking listener handlers so re-entrant calls cannot deadlock.
        private readonly object mutationLock = new();

        // Optional exception sink invoked only inside catch (0 B happy-path overhead).
        private readonly Action<Exception, object> errorHandler;

        // Written under mutationLock before groups is cleared on Dispose; acquire of groups orders post-dispose checks.
        private bool isDisposed;
        private int hasWarnedPublishAfterDispose;

#if UNITY_EDITOR
        private readonly int debugId;
#endif

        /// <summary>
        /// Creates an empty event bus that reports listener exceptions through <see cref="Debug.LogException"/>.
        /// </summary>
        public EventBus() : this(null)
        {
        }

        /// <summary>
        /// Creates an empty event bus with an optional listener exception sink (for telemetry or headless servers).
        /// Pass null to use <see cref="Debug.LogException"/>.
        /// </summary>
        /// <param name="errorHandler">Optional callback receiving the thrown exception and the listener instance.</param>
        public EventBus(Action<Exception, object> errorHandler)
        {
            this.errorHandler = errorHandler;
#if UNITY_EDITOR
            debugId = EventBusDebugger.Register(this);
#endif
        }

#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetThreadDiagnostics()
        {
            publishDepth = 0;
            isRunawayChainCancelled = false;
        }
#endif

        /// <summary>
        /// Assigns a display name shown in the Event Debugger window in place of "EventBus N".
        /// Stripped from player builds at call sites by the compiler.
        /// </summary>
        /// <param name="name">Display name; null or whitespace restores the default. Use '/' to group submenus.</param>
        [Conditional("UNITY_EDITOR")]
        public void SetDebugName(string name)
        {
#if UNITY_EDITOR
            EventBusDebugger.SetBusName(debugId, name);
#endif
        }

        /// <inheritdoc/>
        public void Publish<TEvent>(TEvent payload)
        {
            EventListeners<TEvent> group = FindGroup<TEvent>();
            if (group == null && isDisposed)
            {
                WarnPublishAfterDispose<TEvent>();
                return;
            }

#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
            int depth = publishDepth;
            if (depth > 0 && isRunawayChainCancelled)
            {
                return;
            }
#endif

#if UNITY_EDITOR
            bool isRecording = EventBusDebugger.IsRecording;
            if (isRecording)
            {
                EventBusDebugger.RecordPublish(debugId, typeof(TEvent), depth);
            }
#endif

            if (group == null)
            {
                return;
            }

            ListenerSnapshot<TEvent> snapshot = group.Snapshot;
            int length = snapshot.Count;
            if (length == 0)
            {
                return;
            }
            Subscription<TEvent>[] subscriptions = snapshot.Subscriptions;

#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
            if (depth >= MaximumPublishDepth)
            {
                CancelRunawayChain<TEvent>();
                return;
            }

            publishDepth = depth + 1;
            try
            {
#endif
                for (int index = 0; index < length; index++)
                {
                    Subscription<TEvent> subscription = subscriptions[index];
                    if (subscription == null || !subscription.IsActive)
                    {
                        continue;
                    }

                    if (subscription.IsDestroyed)
                    {
                        RemoveDestroyedListener(group, subscription);
                        continue;
                    }

#if UNITY_EDITOR
                    if (isRecording)
                    {
                        DeliverRecorded(subscription, payload, depth + 1);
                        continue;
                    }
#endif

                    try
                    {
                        subscription.Listener.Handle(payload);
                    }
                    catch (Exception exception)
                    {
                        ReportListenerException(subscription, exception);
                    }
                }
#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
            }
            finally
            {
                publishDepth = depth;
                if (depth == 0)
                {
                    isRunawayChainCancelled = false;
                }
            }
#endif
        }

        /// <inheritdoc/>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="listener"/> is a value type.</exception>
        /// <exception cref="ObjectDisposedException">The bus has been disposed.</exception>
        public void Subscribe<TEvent>(IEventListener<TEvent> listener)
        {
            ValidateListener(listener);

            // Prevent zombie registrations when teardown invokes Subscribe on an already-destroyed Unity object.
            if (listener is UnityEngine.Object unityObject && UnityMainThread.IsCurrent && unityObject == null)
            {
                WarnSubscribeDestroyedListener<TEvent>(listener);
                return;
            }

            bool isDuplicate;
            lock (mutationLock)
            {
                if (isDisposed)
                {
                    throw new ObjectDisposedException(nameof(EventBus));
                }
                isDuplicate = !GetOrCreateGroup<TEvent>().Add(listener);
            }

            if (isDuplicate)
            {
                UnityEngine.Object context = UnityMainThread.IsCurrent ? listener as UnityEngine.Object : null;
                Debug.LogWarning(
                    $"Listener '{listener.GetType().Name}' is already subscribed to '{typeof(TEvent).Name}'; duplicate subscription ignored.",
                    context);
            }
        }

        /// <inheritdoc/>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> is null.</exception>
        public void Unsubscribe<TEvent>(IEventListener<TEvent> listener)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            if (isDisposed)
            {
                return;
            }

            lock (mutationLock)
            {
                if (!isDisposed)
                {
                    FindGroup<TEvent>()?.Remove(listener);
                }
            }
        }

        /// <inheritdoc/>
        public bool HasListeners<TEvent>()
        {
            EventListeners<TEvent> group = FindGroup<TEvent>();
            return group != null && group.HasActiveListeners;
        }

        /// <summary>
        /// Releases all subscriptions and halts any in-flight deliveries. Idempotent across repeated calls.
        /// Post-dispose Publish, Unsubscribe, and HasListeners are no-ops; Subscribe throws <see cref="ObjectDisposedException"/>.
        /// </summary>
        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            lock (mutationLock)
            {
                if (isDisposed)
                {
                    return;
                }
                isDisposed = true;

                IEventListeners[] current = groups;
                groups = Array.Empty<IEventListeners>();
                foreach (IEventListeners group in current)
                {
                    group?.Clear();
                }
            }

#if UNITY_EDITOR
            EventBusDebugger.Unregister(debugId);
#endif
        }

        private static void ValidateListener<TEvent>(IEventListener<TEvent> listener)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            if (listener.GetType().IsValueType)
            {
                throw new ArgumentException(
                    $"Listener '{listener.GetType().Name}' is a value type; listeners must be classes so they can be unsubscribed.",
                    nameof(listener));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private EventListeners<TEvent> FindGroup<TEvent>()
        {
            int typeIndex = EventTypeIndex<TEvent>.Value;
            IEventListeners[] current = groups;
            return (uint)typeIndex < (uint)current.Length ? (EventListeners<TEvent>)current[typeIndex] : null;
        }

        /// <summary>Caller must hold <see cref="mutationLock"/>.</summary>
        private EventListeners<TEvent> GetOrCreateGroup<TEvent>()
        {
            EventListeners<TEvent> group = FindGroup<TEvent>();
            if (group != null)
            {
                return group;
            }

            group = new EventListeners<TEvent>();
            int typeIndex = EventTypeIndex<TEvent>.Value;
            IEventListeners[] current = groups;
            if (typeIndex < current.Length)
            {
                Volatile.Write(ref current[typeIndex], group);
            }
            else
            {
                IEventListeners[] grown = new IEventListeners[Math.Max(typeIndex + 1, current.Length + current.Length / 2)];
                Array.Copy(current, grown, current.Length);
                grown[typeIndex] = group;
                groups = grown;
            }
            return group;
        }

        private void RemoveDestroyedListener<TEvent>(EventListeners<TEvent> group, Subscription<TEvent> subscription)
        {
            bool isRemoved;
            lock (mutationLock)
            {
                isRemoved = !isDisposed && group.Remove(subscription);
            }

            if (isRemoved)
            {
                WarnDestroyedListener<TEvent>(subscription);
            }
        }

        private void ReportListenerException<TEvent>(Subscription<TEvent> subscription, Exception exception)
        {
            if (errorHandler != null)
            {
                try
                {
                    errorHandler(exception, subscription.Listener);
                }
                catch (Exception handlerException)
                {
                    LogUnityException(handlerException, subscription.UnityObject);
                }
                return;
            }

            LogUnityException(exception, subscription.UnityObject);
        }

        private static void LogUnityException(Exception exception, UnityEngine.Object unityObject)
        {
            if (unityObject is not null && UnityMainThread.IsCurrent)
            {
                Debug.LogException(exception, unityObject);
            }
            else
            {
                Debug.LogException(exception);
            }
        }

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_ASSERTIONS"), Conditional("UNITY_ENABLE_CHECKS")]
        private void WarnPublishAfterDispose<TEvent>()
        {
            if (Interlocked.Exchange(ref hasWarnedPublishAfterDispose, 1) != 0)
            {
                return;
            }

            Debug.LogWarning(
                $"'{typeof(TEvent).Name}' was published on a disposed EventBus and ignored. This usually means an object " +
                "outlived the bus's owner, e.g. publishing from OnDisable or OnDestroy during teardown. " +
                "Further publishes on this bus are ignored without a warning.");
        }

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_ASSERTIONS"), Conditional("UNITY_ENABLE_CHECKS")]
        private static void WarnDestroyedListener<TEvent>(Subscription<TEvent> subscription)
        {
            Debug.LogWarning(
                $"Listener '{subscription.Listener.GetType().Name}' was destroyed while still subscribed to '{typeof(TEvent).Name}' " +
                "and has been unsubscribed automatically. Unsubscribe in OnDisable or OnDestroy to release it deterministically.");
        }

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_ASSERTIONS"), Conditional("UNITY_ENABLE_CHECKS")]
        private static void WarnSubscribeDestroyedListener<TEvent>(IEventListener<TEvent> listener)
        {
            Debug.LogWarning(
                $"Listener '{listener.GetType().Name}' is already destroyed and was not subscribed to '{typeof(TEvent).Name}'.");
        }

#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
        private static void CancelRunawayChain<TEvent>()
        {
            isRunawayChainCancelled = true;
            Debug.LogError(
                $"Publish depth exceeded {MaximumPublishDepth} while publishing '{typeof(TEvent).Name}': listeners are most likely " +
                "publishing events that recursively trigger each other. The rest of this event chain was cancelled. " +
                "This check compiles only in Editor, Checked, Debug, and Development builds; Release builds omit it.");
        }
#endif

#if UNITY_EDITOR
        private void DeliverRecorded<TEvent>(Subscription<TEvent> subscription, TEvent payload, int depth)
        {
            Type listenerType = subscription.Listener.GetType();
            EventBusDebugger.RecordDelivery(debugId, typeof(TEvent), listenerType, depth);

            Type previousHandler = EventBusDebugger.BeginHandler(listenerType);
            try
            {
                subscription.Listener.Handle(payload);
            }
            catch (Exception exception)
            {
                ReportListenerException(subscription, exception);
            }
            finally
            {
                EventBusDebugger.EndHandler(previousHandler);
            }
        }
#endif
    }
}
