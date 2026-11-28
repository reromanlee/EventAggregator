### Usage

Composition root ownership, payload design, subscription lifecycle, custom error routing, and debugging patterns for `EventAggregator` `2.0.0`. Import the Getting Started sample (`Package Manager -> EventAggregator -> Samples`, scene `GettingStarted.unity`) for a running multi-bus reference.

### Owning scoped buses

Create `EventBus` instances at the lowest common composition root, expose them as `IEventBus`, and call `Dispose` on teardown. Scoped buses cost ~`270 B`, making per-scene, per-match, or per-screen buses preferable to one global bus.

```csharp
using reromanlee.EventAggregator;
using UnityEngine;

public sealed class GameBootstrap : MonoBehaviour
{
    private EventBus gameplayBus;

    private void Awake()
    {
        gameplayBus = new EventBus();
        gameplayBus.SetDebugName("Gameplay");
    }

    private void OnDestroy()
    {
        gameplayBus.Dispose();
    }
}
```

With dependency injection containers, register `EventBus` as a scoped or singleton binding implementing `IEventBus` and `IDisposable` (for example `builder.Register<EventBus>(Lifetime.Singleton).AsImplementedInterfaces();` in VContainer).

### Custom error handling for telemetry or dedicated servers

Pass an `Action<Exception, object>` to `new EventBus(errorHandler)` to capture listener exceptions in crash reporters or headless server loggers instead of only `Debug.LogException`. The handler runs exclusively inside `catch` (`0 B` happy-path cost), and exceptions thrown by the handler itself are caught and logged so remaining listeners still execute.

```csharp
EventBus serverBus = new EventBus((exception, listener) =>
{
    Telemetry.ReportException(exception, listener.GetType().FullName);
});
```

### Defining event payloads

Prefer small `readonly struct` payloads for zero boxing and `0 B` publishing. Use sealed reference types only when payloads are large or shared.

```csharp
public readonly struct DamageDealt
{
    public readonly int TargetId;
    public readonly float Amount;

    public DamageDealt(int targetId, float amount)
    {
        TargetId = targetId;
        Amount = amount;
    }
}
```

`Publish<TEvent>` matches the compile-time type argument inferred from the variable's static type. Pass the type argument explicitly (`Publish<DamageDealt>(value)`) whenever publishing through a base reference.

### Subscribing and unsubscribing

Pair `Subscribe` with `Unsubscribe` symmetrically (`OnEnable`/`OnDisable` for `MonoBehaviour`, construction/`Dispose` for plain C# services). Listeners must be reference types.

```csharp
public sealed class HealthBar : MonoBehaviour, IEventListener<DamageDealt>, IEventListener<HealthRestored>
{
    private IEventBus eventBus;

    public void Construct(IEventBus bus) => eventBus = bus;

    private void OnEnable()
    {
        eventBus.Subscribe<DamageDealt>(this);
        eventBus.Subscribe<HealthRestored>(this);
    }

    private void OnDisable()
    {
        eventBus.Unsubscribe<DamageDealt>(this);
        eventBus.Unsubscribe<HealthRestored>(this);
    }

    public void Handle(DamageDealt payload) { /* update bar */ }
    public void Handle(HealthRestored payload) { /* update bar */ }
}
```

### Publishing and listener guards

Gate expensive payload construction behind `HasListeners<TEvent>()`, which is lock-free and allocates `0 B`:

```csharp
if (eventBus.HasListeners<LevelReport>())
{
    eventBus.Publish(new LevelReport(BuildStatistics()));
}
```

Handlers run synchronously on the publishing thread. Marshal Unity scene/transform calls back to the main thread when publishing from worker threads or thread-pool continuations.

### Diagnostics and Event Debugger

Open `Window -> Analysis -> Event Debugger` and enter Play Mode. Use `SetDebugName` (`"Gameplay/Combat"`) to group buses into filter submenus; calls compile away in player builds. Toggle Record off while profiling.

| Diagnostic message | Cause and build scope |
| --- | --- |
| Listener exception (or `errorHandler`) | `Handle` threw; isolated so subsequent listeners still execute. All builds. |
| `... is already subscribed to ...; duplicate subscription ignored.` | Duplicate `Subscribe` for the same instance and `TEvent`. All builds. |
| `... is already destroyed and was not subscribed to ...` | Destroyed `UnityEngine.Object` passed to `Subscribe` on main thread. Editor and checked/dev builds. |
| `... was destroyed while still subscribed to ...` | Subscribed `UnityEngine.Object` was destroyed without `Unsubscribe`; auto-pruned on main-thread `Publish`. Editor and checked/dev builds. |
| `... was published on a disposed EventBus and ignored.` | Publish after `Dispose` (teardown order); logged once atomically per bus. Editor and checked/dev builds. |
| `Publish depth exceeded 64 while publishing ...` | Runaway recursive publish cycle; remaining chain cancelled. Editor and checked/dev builds. |

### Testing consumer systems

Inject `IEventBus` into domain systems and instantiate a fresh `EventBus` per unit test with a recording listener, disposing it in teardown.
