using System;
using System.Collections.Generic;
using System.Threading;

namespace reromanlee.EventAggregator.Tests
{
    internal readonly struct Ping
    {
        public readonly int Value;

        public Ping(int value)
        {
            Value = value;
        }
    }

    internal readonly struct Pong
    {
    }

    internal class BaseMessage
    {
    }

    internal sealed class DerivedMessage : BaseMessage
    {
    }

    internal sealed class RecordingListener<TEvent> : IEventListener<TEvent>
    {
        public readonly List<TEvent> Received = new();
        public Action<TEvent> OnHandle;

        public int Count => Received.Count;

        public void Handle(TEvent payload)
        {
            Received.Add(payload);
            OnHandle?.Invoke(payload);
        }
    }

    internal sealed class CountingListener<TEvent> : IEventListener<TEvent>
    {
        private int count;

        public int Count => Volatile.Read(ref count);

        public void Handle(TEvent payload)
        {
            Interlocked.Increment(ref count);
        }
    }

    internal sealed class MultiListener : IEventListener<Ping>, IEventListener<Pong>
    {
        public int PingCount;
        public int PongCount;

        public void Handle(Ping payload)
        {
            PingCount++;
        }

        public void Handle(Pong payload)
        {
            PongCount++;
        }
    }

    internal sealed class EqualsEverythingListener : IEventListener<Ping>
    {
        public int Count;

        public void Handle(Ping payload)
        {
            Count++;
        }

        public override bool Equals(object other)
        {
            return other is EqualsEverythingListener;
        }

        public override int GetHashCode()
        {
            return 1;
        }
    }

    internal struct StructListener : IEventListener<Ping>
    {
        public void Handle(Ping payload)
        {
        }
    }

    internal sealed class RepublishingListener : IEventListener<Ping>
    {
        private readonly IEventBus bus;
        public int Count;

        public RepublishingListener(IEventBus bus)
        {
            this.bus = bus;
        }

        public void Handle(Ping payload)
        {
            Count++;
            bus.Publish(new Ping(payload.Value + 1));
        }
    }
}
