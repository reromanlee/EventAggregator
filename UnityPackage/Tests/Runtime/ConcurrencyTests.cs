using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace reromanlee.EventAggregator.Tests
{
    /// <summary>WebGL players are single-threaded, so multi-threaded tests exclude WebGL.</summary>
    [UnityPlatform(exclude = new[] { RuntimePlatform.WebGLPlayer })]
    public sealed class ConcurrencyTests
    {
        [Test]
        public void ConcurrentPublishWithChurn_DeliversEveryEventToStableListener()
        {
            const int PublisherCount = 4;
            const int PublishesPerThread = 50000;

            using EventBus bus = new();
            CountingListener<Ping> stable = new();
            bus.Subscribe(stable);

            int isStopping = 0;
            Exception failure = null;
            Thread churn = new(() =>
            {
                try
                {
                    CountingListener<Ping>[] pool = new CountingListener<Ping>[64];
                    for (int index = 0; index < pool.Length; index++)
                    {
                        pool[index] = new CountingListener<Ping>();
                    }
                    for (int round = 0; Volatile.Read(ref isStopping) == 0; round++)
                    {
                        bus.Subscribe(pool[round % pool.Length]);
                        bus.Unsubscribe(pool[(round + pool.Length / 2) % pool.Length]);
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });

            List<Thread> publishers = new();
            for (int threadIndex = 0; threadIndex < PublisherCount; threadIndex++)
            {
                publishers.Add(new Thread(() =>
                {
                    try
                    {
                        for (int publish = 0; publish < PublishesPerThread; publish++)
                        {
                            bus.Publish(new Ping(publish));
                        }
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                }));
            }

            churn.Start();
            publishers.ForEach(thread => thread.Start());
            publishers.ForEach(thread => thread.Join());
            Volatile.Write(ref isStopping, 1);
            churn.Join();

            Assert.That(failure, Is.Null, failure?.ToString());
            Assert.That(stable.Count, Is.EqualTo(PublisherCount * PublishesPerThread));
        }

        [Test]
        public void ConcurrentSubscribers_AreAllRegisteredExactlyOnce()
        {
            const int ThreadCount = 4;
            const int ListenersPerThread = 2500;

            using EventBus bus = new();
            CountingListener<Ping>[][] batches = new CountingListener<Ping>[ThreadCount][];
            List<Thread> threads = new();
            for (int threadIndex = 0; threadIndex < ThreadCount; threadIndex++)
            {
                CountingListener<Ping>[] batch = batches[threadIndex] = new CountingListener<Ping>[ListenersPerThread];
                for (int index = 0; index < batch.Length; index++)
                {
                    batch[index] = new CountingListener<Ping>();
                }
                threads.Add(new Thread(() =>
                {
                    foreach (CountingListener<Ping> listener in batch)
                    {
                        bus.Subscribe(listener);
                    }
                }));
            }

            threads.ForEach(thread => thread.Start());
            threads.ForEach(thread => thread.Join());
            bus.Publish(new Ping());

            foreach (CountingListener<Ping>[] batch in batches)
            {
                Assert.That(Array.TrueForAll(batch, listener => listener.Count == 1));
            }
        }

#if UNITY_EDITOR || UNITY_ASSERTIONS || UNITY_ENABLE_CHECKS
        [Test]
        public void ConcurrentPublishAfterDispose_LogsSingleWarning()
        {
            const int ThreadCount = 4;
            EventBus bus = new();
            bus.Dispose();

            LogAssert.Expect(LogType.Warning, new Regex("published on a disposed EventBus"));
            using ManualResetEventSlim startGate = new(false);
            List<Thread> threads = new();
            for (int threadIndex = 0; threadIndex < ThreadCount; threadIndex++)
            {
                threads.Add(new Thread(() =>
                {
                    startGate.Wait();
                    for (int attempt = 0; attempt < 50; attempt++)
                    {
                        bus.Publish(new Ping(attempt));
                    }
                }));
            }

            threads.ForEach(thread => thread.Start());
            startGate.Set();
            threads.ForEach(thread => thread.Join());
            LogAssert.NoUnexpectedReceived();
        }
#endif

        [Test]
        public void BackgroundThreadPublish_WithSubscribedUnityObject_DeliversWithoutMainThreadCheckFailure()
        {
            using EventBus bus = new();
            DestroyableAssetListener listener = ScriptableObject.CreateInstance<DestroyableAssetListener>();
            try
            {
                bus.Subscribe(listener);
                Exception failure = null;
                Thread worker = new(() =>
                {
                    try
                    {
                        bus.Publish(new Ping(1));
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                });
                worker.Start();
                worker.Join();

                Assert.That(failure, Is.Null, failure?.ToString());
                Assert.That(listener.Count, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(listener);
            }
        }
    }
}
