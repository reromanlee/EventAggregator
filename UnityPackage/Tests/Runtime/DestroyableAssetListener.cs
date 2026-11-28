using UnityEngine;

namespace reromanlee.EventAggregator.Tests
{
    internal sealed class DestroyableAssetListener : ScriptableObject, IEventListener<Ping>
    {
        public int Count;

        public void Handle(Ping payload)
        {
            Count++;
        }
    }
}
