using System;

namespace EspHomeNet
{
    // Base entity model
    public abstract class Entity
    {
        public int Key { get; init; }
        public string ObjectId { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
    }

    public class SensorEntity : Entity
    {
        public string UnitOfMeasurement { get; init; } = string.Empty;
        public string DeviceClass { get; init; } = string.Empty;
        public int AccuracyDecimals { get; init; }
        public float? LastValue { get; internal set; }
        public string Icon { get; init; } = string.Empty;
    }

    public class EntityUpdatedEventArgs : EventArgs
    {
        public Entity Entity { get; }
        public object Value { get; }

        public EntityUpdatedEventArgs(Entity entity, object value)
        {
            Entity = entity;
            Value = value;
        }
    }

    public class EntityRegisteredEventArgs : EventArgs
    {
        public Entity Entity { get; }

        public EntityRegisteredEventArgs(Entity entity)
        {
            Entity = entity;
        }
    }
}