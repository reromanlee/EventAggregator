using UnityEngine;

namespace reromanlee.EventAggregator.Tests
{
    [AddComponentMenu("")]
    internal sealed class DestroyableBehaviourListener : MonoBehaviour, IEventListener<Ping>
    {
        public int Count;

        public void Handle(Ping payload)
        {
            Count++;
        }
    }
}
