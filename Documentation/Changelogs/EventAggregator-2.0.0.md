### What's new

1. Unity `6000.6+` Managed Code Variant compatibility: replaced deprecated `DEVELOPMENT_BUILD` directives across Runtime and Tests with `UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS` for zero `UAC0009` warnings from Unity `2022.3` LTS through `6000.6+`.
2. Optional `EventBus(Action<Exception, object> errorHandler)` constructor overload routing listener exceptions to telemetry or headless server sinks with `0 B` happy-path cost and nested-handler fault isolation.
3. Cross-platform main-thread guard (`UnityMainThread`) protecting `UnityEngine.Object` native liveness checks and log contexts during background-thread publishes without adding an IL2CPP memory fence.
4. Already-destroyed `UnityEngine.Object` listeners passed to `Subscribe` are ignored with a diagnostic warning instead of registering zombie listeners.
5. Disabled Domain Reload hygiene resetting main-thread recursion diagnostics in `EventBus` and pruning abandoned buses in `EventBusDebugger` on `SubsystemRegistration` while preserving active debugger window recorders and monotonic `EventTypeIndex` IDs.
6. Downward `CompositeHierarchy` package layout (`Contracts/`, `Subscriptions/`, `Threading/`, `Diagnostics/`) preserving all existing `.meta` GUIDs, zero upward dependency from `EventBusDebugger`, renamed `IEventBus` / `IEventListener` `payload` parameter, and standardized `Tests.Editor` / `Tests.Runtime` `.asmdef` names.
7. Self-contained `GettingStarted.unity` sample scene with tracked `.meta` files, serialized field rename preservation via `[FormerlySerializedAs]`, minimal `UnityProject/` CI harness with `PlayerBuild.cs`, tree-SHA-gated multi-platform CI workflows, and `1280x720` architecture overview SVG.

### Bugfixes

1. Eliminated all `11` Unity `6000.6.7f1` `warning UAC0009` diagnostics across `EventBus.cs`, `LifetimeTests.cs`, and `RecursionTests.cs`.
2. Made post-dispose single-warning tracking atomic via `Interlocked.Exchange` so concurrent background publishes to a disposed bus warn at most once.
3. Backed `HasListeners<TEvent>()` directly with `ListenerSnapshot.Count > 0` so presence queries stay atomically consistent with snapshot publication.
4. Removed redundant `UNITY_EDITOR` define constraint from `reromanlee.EventAggregator.Editor.asmdef`.
