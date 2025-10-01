using System;
using System.Globalization;
using System.Reflection;
using Esphome.Api;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace EspHomeNet;

/// <summary>
/// Immutable metadata describing how to interpret ESPHome list/state protobuf messages for a given entity type.
/// Generated data is supplied by <c>EspHomeNet.Generated.EntityCatalog</c>.
/// </summary>
public sealed class EntityKindDefinition
{
    private readonly FieldDescriptor _listKeyField;
    private readonly FieldDescriptor? _stateKeyField;
    private readonly FieldDescriptor? _listObjectIdField;
    private readonly FieldDescriptor? _listNameField;

    public EntityKindDefinition(string entityType, Type listMessageType, Type? stateMessageType, bool hasObjectId, bool hasName)
    {
        EntityType = entityType ?? throw new ArgumentNullException(nameof(entityType));
        ListMessageType = listMessageType ?? throw new ArgumentNullException(nameof(listMessageType));
        StateMessageType = stateMessageType;
        HasObjectId = hasObjectId;
        HasName = hasName;

        ListDescriptor = ResolveDescriptor(ListMessageType);
        ListMessageTypeId = ListDescriptor.GetOptions()?.GetExtension(ApiOptionsExtensions.Id) ?? 0;
        if (ListMessageTypeId == 0)
        {
            throw new InvalidOperationException($"Entity type '{EntityType}' does not expose a valid message id option.");
        }

        _listKeyField = ResolveField(ListDescriptor, "key");
        if (hasObjectId)
        {
            _listObjectIdField = ResolveField(ListDescriptor, "object_id");
        }
        if (hasName)
        {
            _listNameField = ResolveField(ListDescriptor, "name");
        }

        if (StateMessageType is not null)
        {
            StateDescriptor = ResolveDescriptor(StateMessageType);
            if (StateDescriptor is not null)
            {
                var stateId = StateDescriptor.GetOptions()?.GetExtension(ApiOptionsExtensions.Id) ?? 0;
                if (stateId != 0)
                {
                    StateMessageTypeId = stateId;
                    _stateKeyField = ResolveField(StateDescriptor, "key");
                }
            }
        }
    }

    public string EntityType { get; }
    public Type ListMessageType { get; }
    public Type? StateMessageType { get; }
    public bool HasObjectId { get; }
    public bool HasName { get; }
    public MessageDescriptor ListDescriptor { get; }
    public MessageDescriptor? StateDescriptor { get; }
    public uint ListMessageTypeId { get; }
    public uint? StateMessageTypeId { get; }

    public int GetKeyFromList(IMessage listMessage)
    {
        ArgumentNullException.ThrowIfNull(listMessage);
        EnsureMessageType(listMessage, ListMessageType);
        var raw = _listKeyField.Accessor.GetValue(listMessage);
        return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
    }

    public int GetKeyFromState(IMessage stateMessage)
    {
        if (StateMessageType is null || _stateKeyField is null)
        {
            throw new InvalidOperationException($"Entity type '{EntityType}' does not expose a state message.");
        }

        ArgumentNullException.ThrowIfNull(stateMessage);
        EnsureMessageType(stateMessage, StateMessageType);
        var raw = _stateKeyField.Accessor.GetValue(stateMessage);
        return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
    }

    public string? GetObjectId(IMessage listMessage)
    {
        ArgumentNullException.ThrowIfNull(listMessage);
        EnsureMessageType(listMessage, ListMessageType);
        return _listObjectIdField is null ? null : _listObjectIdField.Accessor.GetValue(listMessage) as string;
    }

    public string? GetName(IMessage listMessage)
    {
        ArgumentNullException.ThrowIfNull(listMessage);
        EnsureMessageType(listMessage, ListMessageType);
        return _listNameField is null ? null : _listNameField.Accessor.GetValue(listMessage) as string;
    }

    private static void EnsureMessageType(IMessage message, Type expectedType)
    {
        if (!expectedType.IsInstanceOfType(message))
        {
            throw new ArgumentException($"Message instance is not of expected type '{expectedType.FullName}'.", nameof(message));
        }
    }

    private static MessageDescriptor ResolveDescriptor(Type messageType)
    {
        var descriptorProperty = messageType.GetProperty("Descriptor", BindingFlags.Public | BindingFlags.Static);
        if (descriptorProperty?.GetValue(null) is MessageDescriptor descriptor)
        {
            return descriptor;
        }

        throw new InvalidOperationException($"Unable to locate Descriptor for protobuf type '{messageType.FullName}'.");
    }

    private static FieldDescriptor ResolveField(MessageDescriptor descriptor, string fieldName)
    {
        var field = descriptor.FindFieldByName(fieldName);
        if (field is null)
        {
            throw new InvalidOperationException($"Descriptor '{descriptor.FullName}' does not define field '{fieldName}'.");
        }

        return field;
    }
}

public sealed class EntityRecord
{
    public EntityRecord(EntityKindDefinition definition, int key, string objectId, string? name, IMessage listMessage)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        Key = key;
        ObjectId = objectId ?? throw new ArgumentNullException(nameof(objectId));
        Name = name;
        ListMessage = listMessage ?? throw new ArgumentNullException(nameof(listMessage));
    }

    public EntityKindDefinition Definition { get; }
    public int Key { get; }
    public string ObjectId { get; }
    public string? Name { get; }
    public IMessage ListMessage { get; }
    public IMessage? LastState { get; private set; }

    internal void UpdateState(IMessage stateMessage)
    {
        LastState = stateMessage ?? throw new ArgumentNullException(nameof(stateMessage));
    }
}

public sealed class EntityRegisteredEventArgs : EventArgs
{
    public EntityRegisteredEventArgs(EntityRecord entity)
    {
        Entity = entity ?? throw new ArgumentNullException(nameof(entity));
    }

    public EntityRecord Entity { get; }
}

public sealed class EntityUpdatedEventArgs : EventArgs
{
    public EntityUpdatedEventArgs(EntityRecord entity, IMessage stateMessage)
    {
        Entity = entity ?? throw new ArgumentNullException(nameof(entity));
        StateMessage = stateMessage ?? throw new ArgumentNullException(nameof(stateMessage));
    }

    public EntityRecord Entity { get; }
    public IMessage StateMessage { get; }
}


