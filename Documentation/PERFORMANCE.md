### Performance

Measured runtime costs across Unity IL2CPP and Mono runtimes. Timings are best-of-five averages across `1,000,000` publishes of a small `readonly struct` payload to listeners accumulating an integer field.

### Measurement environment

1. IL2CPP: Unity `6000.0.85f1` Windows x64 Release player, Managed Stripping Level `High`, Intel Core i7-12700K.
2. Mono: Unity `2022.3.62f3` Editor Play Mode with Release code optimization on the same machine.
3. Allocations: measured with exact byte counters on `.NET` x64 and verified at `0 B` in Unity via `Is.Not.AllocatingGCMemory()` and IL2CPP players.

Absolute latencies scale higher on mobile and WebGL CPUs while preserving the linear per-listener profile.

### Publish hot path

| Listeners | IL2CPP | Mono | Allocated |
| --- | --- | --- | --- |
| 0 | 10 ns | 4 ns | 0 B |
| 1 | 13 ns | 16 ns | 0 B |
| 10 | 43 ns | 55 ns | 0 B |
| 100 | 316 ns | 376 ns | 0 B |

Fixed publish cost is one array lookup (`groups[EventTypeIndex<TEvent>.Value]`). Each live listener adds ~`3-4 ns`: one interface dispatch plus active-flag and destroyed-object checks. Plain C# listeners short-circuit `UnityObject is not null` without touching thread checks or native equality; single-threaded WebGL players constant-fold `UnityMainThread.IsCurrentRelaxed` to `true`.

Single memory fence invariant: IL2CPP lowers every volatile read to a full fence (`mfence` on x64, `dmb` on ARM). `Publish<TEvent>` executes strictly `1` acquire read (`groups`) regardless of listener count and reads `ListenerSnapshot`, `Subscription.IsActive`, and `UnityMainThread.IsCurrentRelaxed` without additional barriers.

### Subscribe and unsubscribe scaling

| Burst into one event type | IL2CPP | Mono | Allocated |
| --- | --- | --- | --- |
| 1,000 subscribes | 0.31 ms | 0.20 ms | ~150 KB |
| 5,000 subscribes | 2.3 ms | 1.1 ms | ~1 MB |
| 5,000 unsubscribes | 0.58 ms | 0.34 ms | ~80 KB |

Both operations are amortized `O(1)`. One `Subscribe` allocates one `Subscription` (~`40 B`) and one `ListenerSnapshot` (~`32 B`) plus geometric array growth. `Unsubscribe` allocates `0 B` except periodic compaction when cleared slots exceed live listeners, keeping spawn-wave garbage linear on WebGL.

### Memory footprint

| Item | Approximate size |
| --- | --- |
| `EventBus` with 1 event type and 1 listener | ~270 B |
| Additional event type on a bus | ~120 B plus 8 B slot per type index |
| Listener in small group (`<= 8`) | ~50 B |
| Listener in large group (`> 8`) | ~70 B including identity map entry |
| `Publish<TEvent>` call | 0 B |

Emptying an event type releases its backing array and identity lookup via `Reset()`. Destroyed Unity objects release automatically on the next main-thread publish of their event type.

### Operation complexity summary

| Operation | Complexity and bounds |
| --- | --- |
| `Publish<TEvent>` | `O(listeners)`, lock-free, `1` memory fence, `0 B` |
| `Subscribe<TEvent>` | Amortized `O(1)` under short lock, ~`72 B` plus geometric growth |
| `Unsubscribe<TEvent>` | Amortized `O(1)` under short lock, `0 B` plus amortized compaction |
| `HasListeners<TEvent>` | `O(1)`, lock-free, `1` memory fence, `0 B` |
| Value-type events | `0` boxing |

### Editor instrumentation cost

When the Event Debugger window is closed or paused, Editor builds pay `1` `Volatile.Read` check per publish. While open and recording, entries append to a fixed `10,000`-element ring buffer and root publishes capture a `StackTrace` to identify the external publisher. Pause Record while profiling. Checked and Editor builds also execute the per-thread depth-64 recursion guard, which compiles out of Release player builds.
