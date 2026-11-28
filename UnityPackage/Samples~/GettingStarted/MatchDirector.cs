using UnityEngine;
using UnityEngine.Serialization;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>
    /// Runs consecutive matches, creating and disposing one scoped <see cref="EventBus"/> per match.
    /// </summary>
    public sealed class MatchDirector : MonoBehaviour
    {
        [FormerlySerializedAs("matchDuration")]
        [SerializeField] private float matchDurationSeconds = 15f;
        [FormerlySerializedAs("breakDuration")]
        [SerializeField] private float breakDurationSeconds = 3f;

        private IEventBus applicationBus;
        private IEventBus interfaceBus;
        private EventBus matchBus;
        private GameObject matchRoot;
        private ScoreKeeper scoreKeeper;
        private int matchNumber;
        private float nextTransitionTimeSeconds;

        public void Construct(IEventBus application, IEventBus userInterface)
        {
            applicationBus = application;
            interfaceBus = userInterface;
        }

        private void Update()
        {
            if (Time.time < nextTransitionTimeSeconds)
            {
                return;
            }

            if (matchBus == null)
            {
                StartMatch();
            }
            else
            {
                EndMatch();
            }
        }

        private void OnDestroy()
        {
            matchBus?.Dispose();
        }

        private void StartMatch()
        {
            matchNumber++;
            matchBus = new EventBus();
            matchBus.SetDebugName($"Match {matchNumber}");

            matchRoot = ComponentHierarchy.CreateInactiveRoot($"Match {matchNumber}", transform);
            scoreKeeper = ComponentHierarchy.AddChild<ScoreKeeper>(matchRoot, "Score Keeper");
            scoreKeeper.Construct(matchBus);
            ComponentHierarchy.AddChild<MilestoneTracker>(matchRoot, "Milestone Tracker").Construct(matchBus);
            ComponentHierarchy.AddChild<MatchPresenter>(matchRoot, "Match Presenter").Construct(matchBus, interfaceBus);
            ComponentHierarchy.AddChild<CombatSimulator>(matchRoot, "Combat Simulator").Construct(matchBus);
            matchRoot.SetActive(true);

            applicationBus.Publish(new MatchStarted(matchNumber));
            nextTransitionTimeSeconds = Time.time + matchDurationSeconds;
        }

        private void EndMatch()
        {
            int finalScore = scoreKeeper.Score;

            // Deactivate first so every component runs OnDisable and unsubscribes before matchBus disposes.
            matchRoot.SetActive(false);
            Destroy(matchRoot);
            matchBus.Dispose();
            matchBus = null;
            matchRoot = null;
            scoreKeeper = null;

            applicationBus.Publish(new MatchEnded(matchNumber, finalScore));
            nextTransitionTimeSeconds = Time.time + breakDurationSeconds;
        }
    }
}
