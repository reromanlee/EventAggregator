using UnityEngine;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>Publishes <see cref="MilestoneReached"/> whenever cumulative score crosses a step boundary.</summary>
    public sealed class MilestoneTracker : MonoBehaviour, IEventListener<ScoreChanged>
    {
        [SerializeField] private int milestoneStep = 100;

        private IEventBus eventBus;

        public void Construct(IEventBus bus)
        {
            eventBus = bus;
        }

        private void OnEnable()
        {
            eventBus.Subscribe(this);
        }

        private void OnDisable()
        {
            eventBus.Unsubscribe(this);
        }

        public void Handle(ScoreChanged payload)
        {
            int previousScore = payload.Score - payload.Delta;
            int milestones = payload.Score / milestoneStep;
            if (milestones > previousScore / milestoneStep)
            {
                eventBus.Publish(new MilestoneReached(milestones * milestoneStep));
            }
        }
    }
}
