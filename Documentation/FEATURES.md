### Features

Runtime contracts, concurrency guarantees, platform envelopes, and Editor Debugger behavior for `EventAggregator` `2.0.0`. For integration patterns, see [USAGE.md](USAGE.md).

### Zero-allocation, lock-free publishing

`Publish<TEvent>` resolves the listener group via a monotonic integer index (`EventTypeIndex<TEvent>.Value`) into a volatile array and walks an immutable `ListenerSnapshot<TEvent>`. It allocates `0 B`, acquires `0` locks, and executes strictly `1` memory fence per publish regardless of listener count. Value-type payloads pass generically without boxing.

### Delivery semantics

1. Synchronous in-order delivery: handlers execute on the publishing thread in subscription order; `Publish` returns after the final listener completes.
2. Exact static type matching: listener selection uses the compile-time `TEvent` argument of `Publish<TEvent>`, not the runtime subtype. `Publish<BaseEvent>(derived)` targets `BaseEvent` listeners; `Publish(derived)` targets `DerivedEvent` listeners.
3. Empty publish no-op: publishing an event type with zero subscribers returns immediately without warnings.
4. Immediate mid-publish unsubscribe: a listener unsubscribed during an active publish stops receiving immediately on the calling thread, including the remainder of the active publish.
5. Deferred mid-publish subscribe: a listener subscribed during an active publish receives from the next publish onward.

### Subscriptions and identity

1. Reference identity: duplicate detection and removal use `ReferenceEquals` and `RuntimeHelpers.GetHashCode` (`IdentityComparer<T>`), ignoring `Equals` overrides and Unity's destroyed-object equality operator.
2. Duplicate suppression: re-subscribing an already-registered listener instance to the same `TEvent` is ignored with a console warning.
3. Reference-type enforcement: value-type listeners throw `ArgumentException` because boxing creates distinct instances that cannot be unsubscribed.
4. Contravariance: `IEventListener<in TEvent>` allows explicit subscription of a base-event listener to a derived reference-type event (`Subscribe<DerivedEvent>(baseListener)`).
5. Amortized `O(1)` mutations: groups up to `8` listeners scan linearly; larger groups promote to an identity `Dictionary`. Removals clear array slots in place and compact into a fresh array only when holes exceed live listeners.

### Lifetime, teardown, and Domain Reload

1. Strong references: the bus holds strong references until `Unsubscribe`, automatic destroyed-object pruning, or `Dispose`.
2. Destroyed Unity object pruning and guard: destroyed `MonoBehaviour` and `ScriptableObject` listeners are skipped and removed automatically on the main thread during `Publish`, logging one warning in checked/editor builds. Passing an already-destroyed `UnityEngine.Object` to `Subscribe` on the main thread is ignored with a warning instead of registering a dead listener.
3. Teardown-safe disposal: `Dispose` is idempotent, halts remaining in-flight deliveries, and turns subsequent `Publish`, `Unsubscribe`, and `HasListeners` calls into safe no-ops. Concurrent post-dispose publishes emit at most `1` warning per bus via `Interlocked.Exchange` in checked/editor builds. `Subscribe` after `Dispose` throws `ObjectDisposedException`.
4. Disabled Domain Reload safety: `UnityMainThread` re-captures the main thread ID, `EventBus` resets main-thread recursion state, and `EventBusDebugger` prunes abandoned buses on `SubsystemRegistration` without clearing active window recorders or resetting monotonic `EventTypeIndex` IDs.

### Fault isolation

Exceptions thrown by `IEventListener<TEvent>.Handle` are caught per listener so remaining listeners still execute. By default, exceptions log through `Debug.LogException` with the listener's `UnityEngine.Object` context on the main thread (and without Unity context off the main thread). Pass an `Action<Exception, object>` to `new EventBus(errorHandler)` to route exceptions to telemetry or headless server loggers; exceptions thrown by the custom error handler itself are isolated and logged so delivery continues.

### Recursion guard

In builds defining `UNITY_EDITOR`, `UNITY_ASSERTIONS`, or `UNITY_ENABLE_CHECKS` (Editor, Unity `6000.6+` `Checked`/`Debug` Managed Code Variants, and Unity `2022.3`..`6000.5` Development builds), `EventBus` tracks per-thread publish depth across all buses. Exceeding depth `64` logs one error naming the event type and cancels remaining publishes in that chain so fan-out loops (`A -> B -> A -> ...`) unwind in linear time. The guard compiles out of Release builds with zero runtime instructions and zero `UAC0009` deprecation warnings.

### Threading and cross-platform safety

All public members are thread-safe. Mutations serialize under one internal lock never held while invoking handlers, allowing re-entrant `Publish`, `Subscribe`, and `Unsubscribe` without deadlock. `HasListeners<TEvent>()` checks `ListenerSnapshot.Count > 0` atomically without locks. On background threads, `UnityMainThread.IsCurrentRelaxed` skips main-thread-affine `UnityEngine.Object` native checks without adding a memory fence; on single-threaded WebGL player builds it compiles to a constant `true`. The package uses pure `.NET Standard 2.1` C# 9.0 with zero reflection activation, zero P/Invoke, and zero `link.xml` / `[Preserve]` requirements across Desktop, Mobile, WebGL, Console, and headless Dedicated Servers.

### Event Debugger window

`Window -> Analysis -> Event Debugger` displays live publish and delivery chains across all active buses.

1. Record gate: buses trace only while at least one window is open and recording; closed or paused windows cost one `Volatile.Read` flag check per publish in Editor and `0` instructions in player builds.
2. Clear and Clear on Play: discards retained rows on demand or when exiting Edit Mode before `Awake`/`OnEnable` runs.
3. Search and bus filter: filters rows by event, publisher, or listener type name and scopes to one bus name (`/` groups names into submenus; disposed buses remain selectable until their rows evict or clear).
4. Bounded virtualized list: retains the newest `10,000` entries in a ring buffer with fixed-height UI Toolkit virtualization, scroll-follow preservation across resizes, and Light/Dark skin support.
