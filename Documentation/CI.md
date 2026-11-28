### Continuous integration

Three workflows in `.github/workflows` run tree-SHA-deduplicated Unity test suites, verify zero-warning compilation and multi-platform sample player builds, and reclaim stale Action caches and artifacts.

| Workflow | File | Automatic triggers | Manual trigger | Timeout | Artifact retention |
| --- | --- | --- | --- | --- | --- |
| `Continuous integration` | `continuous-integration.yml` | Pull requests and pushes to `main` (ignoring `.md` and media) | `workflow_dispatch` | 5 min gate | `passed-files-<tree>` (7d) |
| `Unity` | `unity.yml` | Invoked by `continuous-integration.yml` via `workflow_call` | Via `continuous-integration.yml` | 60 min tests / 90 min builds | `test-results-<version>` (7d) |
| `Cleanup` | `cleanup.yml` | Nightly at `04:00 UTC` | `workflow_dispatch` (`olderThanHours`) | 10 min | Reclaims stale caches and artifacts |

### Tree-SHA deduplication

When a pull request passes, `continuous-integration.yml` uploads a 41-byte `passed-files-<tree>` artifact keyed by the commit's Git tree SHA. After a squash merge into `main`, `gate` detects an unexpired marker from the same repository matching `github.event.head_commit.tree_id` and skips re-running `unity.yml`.

### Unity test and build matrix

1. Test matrix (`unity.yml` `tests` job): runs all EditMode and PlayMode tests against `UnityProject` on Unity `2022.3.62f3` and `6000.6.7f1` with `GAME_CI_COVERAGE_ENABLED=false`, then fails the job if any `warning CS` or `warning UAC` diagnostic appears for `UnityPackage`.
2. Sample player builds (`unity.yml` `builds` job): copies `UnityPackage/Samples~` into `UnityProject/Assets/Samples`, strips `testables`, and builds `GettingStarted.unity` via `reromanlee.EventAggregator.ContinuousIntegration.PlayerBuild.Build` across `WebGL` and `Android` (IL2CPP ARM64) on `2022.3.62f3`, plus `WebGL`, `Android`, `iOS`, `StandaloneOSX`, `StandaloneLinux64`, and `StandaloneWindows64` on `6000.6.7f1`.
3. License guard: jobs require repository secrets `UNITY_LICENSE` (or `UNITY_SERIAL`), `UNITY_EMAIL`, and `UNITY_PASSWORD`. Forks and unconfigured repositories skip Unity steps cleanly with a `::notice::` annotation.

### Storage cleanup

`cleanup.yml` queries active workflow runs first and exits immediately if any other run is not `completed`. When idle, it deletes caches and artifacts belonging to deleted branches and entries older than `olderThanHours` (`24` default, `0` sweeps everything), while keeping `passed-files-*` markers and `test-results-*` logs on active branches for their 7-day retention.
