using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;

namespace KeeperAssistantMod.Core
{
    // Capture on the Unity thread, serialize only the private detached copy on the worker.
    // Export DTOs deliberately contain public fields, primitive values, lists and dictionaries.
    public sealed class ExportCopy
    {
        readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
        static readonly ReferenceComparer referenceComparer = new ReferenceComparer();
        sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b)
            {
                return ReferenceEquals(a, b);
            }
            public int GetHashCode(object value)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
            }
        }
        public T Capture<T>(T value)
        {
            return (T)Copy(value, new Dictionary<object, object>(referenceComparer));
        }
        object Copy(object value, Dictionary<object, object> seen)
        {
            if (value == null)
                return null;
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is string || value is decimal)
                return value;
            object clone;
            if (seen.TryGetValue(value, out clone))
                return clone;
            // Exact types only: derived DTOs still need the reflection fallback.
            if (type == typeof(Store))
            {
                var source = (Store)value;
                var result = new Store
                {
                    id = source.id, objId = source.objId, name = source.name,
                    zone = source.zone, zoneId = source.zoneId,
                    x = source.x, y = source.y, z = source.z
                };
                seen[value] = result;
                result.items = (List<ItemAmount>)Copy(source.items, seen);
                return result;
            }
            if (type == typeof(ItemAmount))
            {
                var source = (ItemAmount)value;
                var result = new ItemAmount
                {
                    id = source.id, name = source.name, icon = source.icon,
                    quantityRule = source.quantityRule, count = source.count, uncertain = source.uncertain
                };
                seen[value] = result;
                result.acceptedItems = (List<string>)Copy(source.acceptedItems, seen);
                return result;
            }
            if (type == typeof(List<ItemAmount>))
            {
                var source = (List<ItemAmount>)value;
                var result = new List<ItemAmount>(source.Count);
                seen[value] = result;
                foreach (var item in source)
                    result.Add((ItemAmount)Copy(item, seen));
                return result;
            }
            if (type == typeof(List<string>))
            {
                var result = new List<string>((List<string>)value);
                seen[value] = result;
                return result;
            }
            var array = value as Array;
            if (array != null)
            {
                var result = Array.CreateInstance(type.GetElementType(), array.Length);
                seen[value] = result;
                for (int i = 0; i < array.Length; i++)
                    result.SetValue(Copy(array.GetValue(i), seen), i);
                return result;
            }
            var dictionary = value as IDictionary;
            if (dictionary != null)
            {
                var result = (IDictionary)Activator.CreateInstance(type);
                seen[value] = result;
                foreach (DictionaryEntry entry in dictionary)
                    result.Add(Copy(entry.Key, seen), Copy(entry.Value, seen));
                return result;
            }
            var list = value as IList;
            if (list != null)
            {
                var result = (IList)Activator.CreateInstance(type);
                seen[value] = result;
                foreach (var item in list)
                    result.Add(Copy(item, seen));
                return result;
            }
            FieldInfo[] members;
            if (!fields.TryGetValue(type, out members))
            {
                if (type.Assembly != typeof(GameSnapshot).Assembly || type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Length != 0)
                    throw new InvalidOperationException("Export copy supports field-only DTOs: " + type.FullName);
                members = Array.FindAll(type.GetFields(BindingFlags.Public | BindingFlags.Instance),
                    field => !Attribute.IsDefined(field, typeof(JsonIgnoreAttribute)));
                fields[type] = members;
            }
            clone = Activator.CreateInstance(type);
            seen[value] = clone;
            foreach (var field in members)
                field.SetValue(clone, Copy(field.GetValue(value), seen));
            return clone;
        }
    }
}
