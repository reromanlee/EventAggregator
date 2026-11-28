### Getting Started

Self-contained multi-bus session wired from one composition root, demonstrating scoped bus lifetimes, cross-bus presenters, chained events, and live Event Debugger tracing.

### Run the sample

1. Open `GettingStarted.unity` from the imported sample folder.
2. Open `Window -> Analysis -> Event Debugger`.
3. Enter Play Mode.

`CombatSimulator` spawns an enemy every `0.6 s` and defeats each after `1.5 s`, raising score and emitting a milestone every `100` points. Each match runs for `15 s`, tears down its scoped bus and objects, waits `3 s`, and launches the next match on a new bus. Notifications print to the Console and `Hud` exposes live counters in the Inspector.

### Scoped buses

| Bus | Lifetime | Events |
| --- | --- | --- |
| `Application` | Whole session | `MatchStarted`, `MatchEnded` |
| `User Interface` | Whole session | `HudChanged`, `NotificationRequested` |
| `Match 1`, `Match 2`, ... | Single match, then disposed | `EnemySpawned`, `EnemyDefeated`, `ScoreChanged`, `MilestoneReached` |

### Event Debugger observations

1. Bus attribution: each publish row displays its owning bus on the right, and the bus filter scopes the trace by bus name.
2. Event chains: `EnemyDefeated -> ScoreChanged -> MilestoneReached` indents under the handler that triggered each step.
3. Cross-bus chains: `MatchPresenter` translates match gameplay events onto the `User Interface` bus inside the same chain ID.
4. Disposed bus retention: completed match buses remain filterable as `(disposed)` until their trace rows age out or clear.

### Script layout

| File | Responsibility |
| --- | --- |
| `GettingStarted.unity` | Pre-wired scene with `Main Camera` and `GettingStartedBootstrap` |
| `ApplicationEvents.cs`, `MatchEvents.cs`, `InterfaceEvents.cs` | Immutable `readonly struct` payloads grouped by bus scope |
| `GettingStartedBootstrap.cs` | Composition root owning long-lived buses, naming them, injecting before `OnEnable`, and disposing on `OnDestroy` |
| `MatchDirector.cs` | Scoped per-match bus creation and teardown (`SetActive(false) -> Destroy -> Dispose`) |
| `ComponentHierarchy.cs` | Inactive-root construction helper ensuring injection completes before `OnEnable` |
| `CombatSimulator.cs` | Fixed-interval publisher |
| `ScoreKeeper.cs`, `MilestoneTracker.cs` | Symmetric `OnEnable`/`OnDisable` listeners publishing chained events |
| `MatchPresenter.cs`, `SessionTracker.cs` | Multi-event listeners bridging domain buses to `User Interface` |
| `Hud.cs` | Terminal consumer displaying live state |
