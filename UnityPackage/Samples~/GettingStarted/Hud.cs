using UnityEngine;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>Displays live match telemetry in the Inspector and logs notifications to the Console.</summary>
    public sealed class Hud : MonoBehaviour, IEventListener<HudChanged>, IEventListener<NotificationRequested>
    {
        [SerializeField] private int score;
        [SerializeField] private int enemiesAlive;

        private IEventBus eventBus;

        public void Construct(IEventBus bus)
        {
            eventBus = bus;
        }

        private void OnEnable()
        {
            eventBus.Subscribe<HudChanged>(this);
            eventBus.Subscribe<NotificationRequested>(this);
        }

        private void OnDisable()
        {
            eventBus.Unsubscribe<HudChanged>(this);
            eventBus.Unsubscribe<NotificationRequested>(this);
        }

        public void Handle(HudChanged payload)
        {
            score = payload.Score;
            enemiesAlive = payload.EnemiesAlive;
        }

        public void Handle(NotificationRequested payload)
        {
            string message = payload.Kind switch
            {
                NotificationKind.MatchStarted => $"Match {payload.Value} started.",
                NotificationKind.MilestoneReached => $"Milestone: {payload.Value} points!",
                NotificationKind.MatchEnded => $"Match over with {payload.Value} points.",
                NotificationKind.NewBestScore => $"New best score: {payload.Value} points!",
                _ => payload.Kind.ToString(),
            };
            Debug.Log(message, this);
        }
    }
}
