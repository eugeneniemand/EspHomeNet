using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace EsphomeNetdaemonServer
{
    public class EntityRegistry
    {
        private readonly ConcurrentDictionary<int, Entity> _byKey = new();
        private readonly ConcurrentDictionary<string, Entity> _byObjectId = new(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<Entity> GetAll() => _byKey.Values;

        public bool TryGetByKey(int key, out Entity? entity) => _byKey.TryGetValue(key, out entity);
        public bool TryGetByObjectId(string objectId, out Entity? entity) => _byObjectId.TryGetValue(objectId, out entity);

        public bool Register(Entity entity)
        {
            if (!_byKey.TryAdd(entity.Key, entity)) return false;
            if (!_byObjectId.TryAdd(entity.ObjectId, entity))
            {
                _byKey.TryRemove(entity.Key, out _);
                return false;
            }
            return true;
        }

        public bool UpdateValue(int key, object value)
        {
            if (_byKey.TryGetValue(key, out var ent))
            {
                if (ent is SensorEntity se)
                {
                    if (value is float f) se.LastValue = f;
                    else if (value is double d) se.LastValue = (float)d;
                    else if (value is int i) se.LastValue = i;
                    return true;
                }
            }
            return false;
        }
    }
}
