### Testing

The package ships Edit Mode (`UnityPackage/Tests/Editor`, assembly `reromanlee.EventAggregator.Tests.Editor`) and Play Mode (`UnityPackage/Tests/Runtime`, assembly `reromanlee.EventAggregator.Tests.Runtime`) NUnit suites that compile only when a host project opts in via `testables`.

### Suite coverage

1. Runtime (`Tests/Runtime`): delivery order, exact type matching, contravariance, re-entrant publishing, mid-publish unsubscribe and subscribe, mass churn, reference identity, duplicate and struct rejection, large-group compaction, dispose idempotency, custom `errorHandler` routing and fault isolation, destroyed `MonoBehaviour` and `ScriptableObject` auto-pruning, destroyed-on-subscribe rejection, disabled Domain Reload thread-state reset, recursion and fan-out cancellation, multi-threaded publishing under churn, atomic single-warning post-dispose concurrency, background-thread publishing with Unity object listeners, and `0 B` allocation assertions (`Is.Not.AllocatingGCMemory()`).
2. Editor (`Tests/Editor`): `EventBusDebugger` recording gate, multi-bus chain depths and publisher attribution, bus naming and weak-reference pruning, `PruneGoneBuses` Domain Reload retention of active recorders, bounded `10,000`-row ring capacity, and `EventDebugger` window UI smoke tests.

### Running tests locally

Add the package to `testables` in `Packages/manifest.json` (or open the repository's minimal `UnityProject/` harness) and run EditMode and PlayMode suites from `Window -> General -> Test Runner`:

```json
{
  "dependencies": {
    "com.reromanlee.eventaggregator": "https://github.com/reromanlee/EventAggregator.git?path=/UnityPackage#2.0.0"
  },
  "testables": [
    "com.reromanlee.eventaggregator"
  ]
}
```

Close the Event Debugger window before running `AllocationTests` because active recording traces every publish by design.

### Continuous integration

Automated Unity `2022.3.62f3` and `6000.6.7f1` test runs, zero-warning `CS`/`UAC` gates, multi-platform sample player builds, and cache cleanup are documented in [CI.md](CI.md).
