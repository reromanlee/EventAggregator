### What's new

1. Type-keyed publish/subscribe event bus (`IEventBus`, `EventBus`, and contravariant `IEventListener<in TEvent>`) supporting multiple event interfaces per listener class.
2. Zero-allocation, lock-free `Publish<TEvent>` using a single per-type array read and one memory fence, safe from any thread.
3. Amortized `O(1)` `Subscribe` and `Unsubscribe` with identity hash lookup promotion above 8 listeners and batched hole compaction.
4. Mid-publish unsubscribes halt remaining deliveries immediately; mid-publish subscribes take effect on the next publish.
5. Automatic skipping and unsubscription of destroyed `MonoBehaviour` and `ScriptableObject` listeners.
6. Teardown-safe `Dispose`: post-dispose `Publish`, `Unsubscribe`, and `HasListeners` are no-ops, and `Dispose` halts in-flight deliveries.
7. Per-listener fault isolation through `Debug.LogException` with clickable stack traces and listener log context.
8. Lock-free `HasListeners<TEvent>()` to skip expensive payload construction when no listener is registered.
9. Per-thread recursion guard (depth limit 64) cancelling runaway publish cycles in editor and development builds.
10. Event Debugger window (`Window -> Analysis -> Event Debugger`) with 10,000-row virtualized chain tracing, Record/Clear on Play/Search/Bus filters, `EventBus.SetDebugName`, and Light/Dark themes.
11. Reference-identity listener tracking immune to `Equals` overrides, with struct listeners rejected via `ArgumentException`.
12. Getting Started sample, Edit Mode and Play Mode test suites, and Unity `2022.3` LTS / Unity `6` support under `?path=/UnityPackage`.
