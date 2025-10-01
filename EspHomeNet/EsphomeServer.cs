using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Google.Protobuf;

namespace EspHomeNet;

public interface IEsphomeServer : IDisposable
{
    EntityRegistry Registry { get; }
    event EventHandler<EntityUpdatedEventArgs>? EntityUpdated;
    event EventHandler<EntityRegisteredEventArgs>? EntityRegistered;

    int SubscriberCount { get; }

    bool RegisterEntity(IMessage listMessage);
    bool UpdateEntityState(IMessage stateMessage);

    void SubscribeConnection(Func<IMessage, int, Task> sender);
    void UnsubscribeConnection(Func<IMessage, int, Task> sender);
}

public class EsphomeServer : IEsphomeServer
{
    public EntityRegistry Registry { get; } = new();

    private readonly ConcurrentDictionary<Func<IMessage, int, Task>, byte> _sinks = new();

    public int SubscriberCount => _sinks.Count;

    public event EventHandler<EntityUpdatedEventArgs>? EntityUpdated;
    public event EventHandler<EntityRegisteredEventArgs>? EntityRegistered;

    public bool RegisterEntity(IMessage listMessage)
    {
        ArgumentNullException.ThrowIfNull(listMessage);

        var definition = EntityCatalog.GetByListMessage(listMessage);
        if (!Registry.Register(listMessage, definition, out var record) || record is null)
        {
            return false;
        }

        EntityRegistered?.Invoke(this, new EntityRegisteredEventArgs(record));
        return true;
    }

    public bool UpdateEntityState(IMessage stateMessage)
    {
        ArgumentNullException.ThrowIfNull(stateMessage);

        var definition = EntityCatalog.GetByStateMessage(stateMessage);
        if (!Registry.UpdateState(stateMessage, definition, out var record) || record is null)
        {
            return false;
        }

        EntityUpdated?.Invoke(this, new EntityUpdatedEventArgs(record, stateMessage));

        if (definition.StateMessageTypeId is null)
        {
            return true;
        }

        var messageType = (int)definition.StateMessageTypeId.Value;
        foreach (var sink in _sinks.Keys)
        {
            _ = sink(stateMessage, messageType);
        }

        return true;
    }

    public void SubscribeConnection(Func<IMessage, int, Task> sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        _sinks.TryAdd(sender, 0);
    }

    public void UnsubscribeConnection(Func<IMessage, int, Task> sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        _sinks.TryRemove(sender, out _);
    }

    public void Dispose()
    {
        _sinks.Clear();
    }
}
