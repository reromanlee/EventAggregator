using UnityEngine;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>Bridges a scoped match bus to the user interface bus without coupling gameplay to UI.</summary>
    public sealed class MatchPresenter : MonoBehaviour,
        IEventListener<EnemySpawned>, IEventListener<EnemyDefeated>, IEventListener<ScoreChanged>, IEventListener<MilestoneReached>
    {
        private IEventBus matchBus;
        private IEventBus interfaceBus;
        private int score;
        private int enemiesAlive;

        public void Construct(IEventBus match, IEventBus userInterface)
        {
            matchBus = match;
            interfaceBus = userInterface;
        }

        private void OnEnable()
        {
            matchBus.Subscribe<EnemySpawned>(this);
            matchBus.Subscribe<EnemyDefeated>(this);
            matchBus.Subscribe<ScoreChanged>(this);
            matchBus.Subscribe<MilestoneReached>(this);
            PublishHud();
        }

        private void OnDisable()
        {
            matchBus.Unsubscribe<EnemySpawned>(this);
            matchBus.Unsubscribe<EnemyDefeated>(this);
            matchBus.Unsubscribe<ScoreChanged>(this);
            matchBus.Unsubscribe<MilestoneReached>(this);
        }

        public void Handle(EnemySpawned payload)
        {
            enemiesAlive++;
            PublishHud();
        }

        public void Handle(EnemyDefeated payload)
        {
            enemiesAlive--;
            PublishHud();
        }

        public void Handle(ScoreChanged payload)
        {
            score = payload.Score;
            PublishHud();
        }

        public void Handle(MilestoneReached payload)
        {
            interfaceBus.Publish(new NotificationRequested(NotificationKind.MilestoneReached, payload.Milestone));
        }

        private void PublishHud()
        {
            interfaceBus.Publish(new HudChanged(score, enemiesAlive));
        }
    }
}
