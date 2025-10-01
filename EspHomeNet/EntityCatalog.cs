using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;

namespace EspHomeNet;

internal static class EntityCatalog
{
    private static readonly IReadOnlyDictionary<Type, EntityKindDefinition> _byListType;
    private static readonly IReadOnlyDictionary<Type, EntityKindDefinition> _byStateType;
    private static readonly IReadOnlyDictionary<string, EntityKindDefinition> _byEntityType;

    static EntityCatalog()
    {
        var definitions = EspHomeNet.Generated.EntityCatalog.Definitions;
        Definitions = definitions;

        _byListType = definitions.ToDictionary(def => def.ListMessageType);
        _byEntityType = definitions.ToDictionary(def => def.EntityType, StringComparer.OrdinalIgnoreCase);
        _byStateType = definitions
            .Where(def => def.StateMessageType is not null)
            .ToDictionary(def => def.StateMessageType!, def => def);
    }

    public static IReadOnlyList<EntityKindDefinition> Definitions { get; }

    public static EntityKindDefinition GetByListMessage(IMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var messageType = message.GetType();
        if (_byListType.TryGetValue(messageType, out var definition))
        {
            return definition;
        }

        throw new InvalidOperationException($"Unsupported entity list message type '{messageType.FullName}'.");
    }

    public static EntityKindDefinition GetByStateMessage(IMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var messageType = message.GetType();
        if (_byStateType.TryGetValue(messageType, out var definition))
        {
            return definition;
        }

        throw new InvalidOperationException($"Unsupported entity state message type '{messageType.FullName}'.");
    }

    public static EntityKindDefinition? TryGetByEntityType(string entityType)
    {
        if (entityType is null)
        {
            return null;
        }

        return _byEntityType.TryGetValue(entityType, out var definition) ? definition : null;
    }
}
