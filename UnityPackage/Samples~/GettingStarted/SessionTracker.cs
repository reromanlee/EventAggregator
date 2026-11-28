using UnityEngine;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>Tracks best score across matches and bridges application events to UI notifications.</summary>
    public sealed class SessionTracker : MonoBehaviour, IEventListener<MatchStarted>, IEventListener<MatchEnded>
    {
        [SerializeField] private int bestScore;

        private IEventBus applicationBus;
        private IEventBus interfaceBus;

        public void Construct(IEventBus application, IEventBus userInterface)
        {
            applicationBus = application;
            interfaceBus = userInterface;
        }

        private void OnEnable()
        {
            applicationBus.Subscribe<MatchStarted>(this);
            applicationBus.Subscribe<MatchEnded>(this);
        }

        private void OnDisable()
        {
            applicationBus.Unsubscribe<MatchStarted>(this);
            applicationBus.Unsubscribe<MatchEnded>(this);
        }

        public void Handle(MatchStarted payload)
        {
            interfaceBus.Publish(new NotificationRequested(NotificationKind.MatchStarted, payload.MatchNumber));
        }

        public void Handle(MatchEnded payload)
        {
            interfaceBus.Publish(new NotificationRequested(NotificationKind.MatchEnded, payload.FinalScore));
            if (payload.FinalScore > bestScore)
            {
                bestScore = payload.FinalScore;
                interfaceBus.Publish(new NotificationRequested(NotificationKind.NewBestScore, bestScore));
            }
        }
    }
}
