using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using Google.Protobuf;

namespace EspHomeNet;

public class EntityRegistry
{
    private readonly ConcurrentDictionary<int, EntityRecord> _byKey = new();
    private readonly ConcurrentDictionary<string, EntityRecord> _byObjectId = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<EntityRecord> GetAll() => _byKey.Values;

    public bool Register(IMessage listMessage, EntityKindDefinition definition, out EntityRecord? record)
    {
        ArgumentNullException.ThrowIfNull(listMessage);
        ArgumentNullException.ThrowIfNull(definition);

        record = null;

        var key = definition.GetKeyFromList(listMessage);
        var objectId = definition.GetObjectId(listMessage);
        var objectIdToUse = string.IsNullOrWhiteSpace(objectId)
            ? FormFallbackObjectId(definition.EntityType, key)
            : objectId;
        var name = definition.GetName(listMessage);

        var entity = new EntityRecord(definition, key, objectIdToUse!, name, listMessage);

        if (!_byKey.TryAdd(key, entity))
        {
            return false;
        }

        if (!_byObjectId.TryAdd(objectIdToUse!, entity))
        {
            _byKey.TryRemove(key, out _);
            return false;
        }

        record = entity;
        return true;
    }

    public bool UpdateState(IMessage stateMessage, EntityKindDefinition definition, out EntityRecord? record)
    {
        ArgumentNullException.ThrowIfNull(stateMessage);
        ArgumentNullException.ThrowIfNull(definition);

        record = null;
        if (definition.StateMessageType is null)
        {
            return false;
        }

        var key = definition.GetKeyFromState(stateMessage);
        if (!_byKey.TryGetValue(key, out var existing))
        {
            return false;
        }

        existing.UpdateState(stateMessage);
        record = existing;
        return true;
    }

    public bool TryGetByKey(int key, out EntityRecord? entity) => _byKey.TryGetValue(key, out entity);

    public bool TryGetByObjectId(string objectId, out EntityRecord? entity) => _byObjectId.TryGetValue(objectId, out entity);

    private static string FormFallbackObjectId(string entityType, int key)
    {
        var slug = entityType.Replace(' ', '_');
        slug = slug.Length > 0 ? slug : "entity";
        return string.Create(CultureInfo.InvariantCulture, $"{slug.ToLowerInvariant()}_{key}");
    }
}
