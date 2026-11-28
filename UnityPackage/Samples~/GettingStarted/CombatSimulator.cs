using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace reromanlee.EventAggregator.Samples.GettingStarted
{
    /// <summary>Spawns enemies on a fixed interval and defeats each after a fixed lifetime.</summary>
    public sealed class CombatSimulator : MonoBehaviour
    {
        private readonly struct Enemy
        {
            public readonly int Id;
            public readonly float DefeatTimeSeconds;

            public Enemy(int id, float defeatTimeSeconds)
            {
                Id = id;
                DefeatTimeSeconds = defeatTimeSeconds;
            }
        }

        [FormerlySerializedAs("spawnInterval")]
        [SerializeField] private float spawnIntervalSeconds = 0.6f;
        [FormerlySerializedAs("enemyLifetime")]
        [SerializeField] private float enemyLifetimeSeconds = 1.5f;
        [SerializeField] private int minimumPoints = 10;
        [SerializeField] private int maximumPoints = 30;

        // Uniform lifetime preserves FIFO defeat order.
        private readonly Queue<Enemy> aliveEnemies = new();
        private IEventBus eventBus;
        private int nextEnemyId;
        private float nextSpawnTimeSeconds;

        public void Construct(IEventBus bus)
        {
            eventBus = bus;
        }

        private void Update()
        {
            float currentTimeSeconds = Time.time;
            if (currentTimeSeconds >= nextSpawnTimeSeconds)
            {
                nextSpawnTimeSeconds = currentTimeSeconds + spawnIntervalSeconds;
                int enemyId = ++nextEnemyId;
                aliveEnemies.Enqueue(new Enemy(enemyId, currentTimeSeconds + enemyLifetimeSeconds));
                eventBus.Publish(new EnemySpawned(enemyId));
            }

            while (aliveEnemies.Count > 0 && aliveEnemies.Peek().DefeatTimeSeconds <= currentTimeSeconds)
            {
                Enemy enemy = aliveEnemies.Dequeue();
                eventBus.Publish(new EnemyDefeated(enemy.Id, Random.Range(minimumPoints, maximumPoints + 1)));
            }
        }
    }
}
