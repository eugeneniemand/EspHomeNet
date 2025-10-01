using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading.Tasks;
using Google.Protobuf;
using Esphome.Api;

namespace EspHomeNet
{
    public interface IEsphomeServer
    {
        EntityRegistry Registry { get; }
        event EventHandler<EntityUpdatedEventArgs>? EntityUpdated;
        event EventHandler<EntityRegisteredEventArgs>? EntityRegistered;

        // Number of currently subscribed connections (useful to know if any client has subscribed for states)
        int SubscriberCount { get; }

        bool RegisterEntity(Entity e);
        bool UpdateEntityValue(int key, object value);

        // Internal: register a connection to receive outgoing frames
        void SubscribeConnection(Func<IMessage, int, Task> sender);
        void UnsubscribeConnection(Func<IMessage, int, Task> sender);
    }

    public class EsphomeServer : IEsphomeServer, IDisposable
    {
        public EntityRegistry Registry { get; } = new();

        private readonly ConcurrentDictionary<Func<IMessage, int, Task>, byte> _sinks = new();

        public int SubscriberCount => _sinks.Count;

        public event EventHandler<EntityUpdatedEventArgs>? EntityUpdated;
        public event EventHandler<EntityRegisteredEventArgs>? EntityRegistered;

        public bool RegisterEntity(Entity e)
        {
            var added = Registry.Register(e);
            if (added)
            {
                EntityRegistered?.Invoke(this, new EntityRegisteredEventArgs(e));
            }
            return added;
        }

        public bool UpdateEntityValue(int key, object value)
        {
            var ok = Registry.UpdateValue(key, value);
            if (ok && Registry.TryGetByKey(key, out var ent) && ent is not null)
            {
                EntityUpdated?.Invoke(this, new EntityUpdatedEventArgs(ent, value));
                // Broadcast to all connected sinks
                foreach (var sink in _sinks.Keys)
                {
                    _ = sink(new SensorStateResponse { Key = (uint)key, State = Convert.ToSingle(value) }, 25);
                }
            }
            return ok;
        }

        public void SubscribeConnection(Func<IMessage, int, Task> sender) => _sinks.TryAdd(sender, 0);
        public void UnsubscribeConnection(Func<IMessage, int, Task> sender) => _sinks.TryRemove(sender, out _);

        public void Dispose()
        {
            _sinks.Clear();
        }
    }
}
