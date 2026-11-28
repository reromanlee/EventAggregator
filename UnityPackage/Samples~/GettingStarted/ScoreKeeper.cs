using UnityEngine;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>Accumulates points on <see cref="EnemyDefeated"/> and publishes chained <see cref="ScoreChanged"/> events.</summary>
    public sealed class ScoreKeeper : MonoBehaviour, IEventListener<EnemyDefeated>
    {
        private IEventBus eventBus;
        private int score;

        public int Score => score;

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

        public void Handle(EnemyDefeated payload)
        {
            score += payload.Points;
            eventBus.Publish(new ScoreChanged(score, payload.Points));
        }
    }
}
