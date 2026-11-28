### About EventAggregator

Type-keyed publish/subscribe event bus for Unity with 0 B, lock-free, single-fence publishing from any thread across Desktop, Mobile, WebGL, and Dedicated Server.

![EventAggregator architecture overview](Documentation/Assets/event-aggregator-overview.svg)

Producers publish `readonly struct` or class payloads; listeners implement `IEventListener<in TEvent>` and subscribe per exact event type. The public API stays two interfaces and one class with zero reflection, code generation, or package dependencies across Mono, IL2CPP, High managed code stripping, and disabled Domain Reloads.

Built for long-running production workloads: mid-publish unsubscribes stop immediately, destroyed `UnityEngine.Object` listeners auto-prune on the main thread, throwing listeners isolate via `Debug.LogException` or a custom error handler, and teardown never crashes on disposal order.

### Features

1. Zero-allocation, lock-free, 1-fence publish
2. Thread-safe and fully re-entrant dispatch
3. Unity 2022.3 LTS through Unity 6000.6+ safe
4. Live virtualized Event Debugger window
5. Immediate mid-publish unsubscribe cutoff
6. Destroyed Unity object pruning and guard
7. Isolated exceptions with optional error sink
8. Amortized O(1) subscribe and unsubscribe
9. Depth-64 cycle guard in checked builds

![Event Debugger live trace](Documentation/Assets/event-debugger-demo.gif)

Detailed about features - see [FEATURES.md](Documentation/FEATURES.md). Detailed about testing - see [TESTING.md](Documentation/TESTING.md). Detailed about continuous integration - see [CI.md](Documentation/CI.md).

### Performance

Publishing allocates `0 B` and takes `0` locks. On an Intel Core i7-12700K under IL2CPP Release (`High` stripping), a publish costs ~`10 ns` fixed plus ~`3 ns` per listener (`13 ns` for 1 listener, `43 ns` for 10). Strictly `1` memory fence runs per publish regardless of listener count, avoiding per-listener `dmb` / `mfence` stalls on ARM mobile hardware.

Subscribing and unsubscribing scale linearly at amortized `O(1)`: `5,000` subscriptions into one event type take ~`2.3 ms` and ~`1 MB` under IL2CPP, keeping spawn waves safe on WebGL. Closing or pausing the Event Debugger reduces editor overhead to one flag read per publish.

Detailed about performance - see [PERFORMANCE.md](Documentation/PERFORMANCE.md).

### Requirements

1. Unity `2022.3` LTS or newer, including Unity `6` (`6000.0` through `6000.6+`).
2. Mono or IL2CPP scripting backend (Desktop, Mobile, WebGL, Console, Dedicated Server).
3. Zero external package dependencies.

### Limitations

1. Events match the exact compile-time `TEvent` argument only.
2. Delivery is synchronous on the publishing thread.
3. Buses retain strong references to listeners until unsubscribed or pruned.
4. Listeners must be reference types (classes), not value types.
5. The depth-64 recursion guard compiles only in Editor, Checked, Debug, and Development builds.

### How to install

1. Git URL: in Unity Package Manager (`Window -> Package Manager -> + -> Add package from git URL`), enter `https://github.com/reromanlee/EventAggregator.git?path=/UnityPackage#2.0.0` (omit `#2.0.0` to track `main`).
2. Manifest: add the package to `Packages/manifest.json`:

   ```json
   {
     "dependencies": {
       "com.reromanlee.eventaggregator": "https://github.com/reromanlee/EventAggregator.git?path=/UnityPackage#2.0.0"
     }
   }
   ```

3. Tarball: download `com.reromanlee.eventaggregator-2.0.0.tgz` from the [latest release](https://github.com/reromanlee/EventAggregator/releases/latest) and import via `+ -> Add package from tarball`.

Import the self-contained Getting Started sample (`GettingStarted.unity`) from the package's Samples tab in Package Manager.

### How to use

Create scoped `EventBus` instances at your composition root, inject them as `IEventBus`, and call `Dispose` on teardown. Define events as small `readonly struct` types to publish with `0 B` allocation.

```csharp
using reromanlee.EventAggregator;

public readonly struct ScoreChanged
{
    public readonly int Score;
    public ScoreChanged(int score) => Score = score;
}

eventBus.Publish(new ScoreChanged(42));
```

Implement `IEventListener<TEvent>` and pair `Subscribe` with `Unsubscribe` in `OnEnable` and `OnDisable`. Specify the event type explicitly (`Subscribe<ScoreChanged>(this)`) when one class listens to multiple event types.

```csharp
public sealed class ScoreLabel : MonoBehaviour, IEventListener<ScoreChanged>
{
    private IEventBus eventBus;

    private void OnEnable() => eventBus.Subscribe(this);
    private void OnDisable() => eventBus.Unsubscribe(this);

    public void Handle(ScoreChanged payload) => Debug.Log($"Score: {payload.Score}");
}
```

Open `Window -> Analysis -> Event Debugger` to inspect live chains across buses, label buses via `bus.SetDebugName("Gameplay")` (stripped from players), pass an optional `Action<Exception, object>` to `new EventBus(errorHandler)` for telemetry routing, and gate expensive payloads with `bus.HasListeners<T>()`.

Detailed about usage - see [USAGE.md](Documentation/USAGE.md).

### License

Made by Roman Likhadievski (reromanlee.com).

Licensed under MIT - see [LICENSE.md](LICENSE.md).
