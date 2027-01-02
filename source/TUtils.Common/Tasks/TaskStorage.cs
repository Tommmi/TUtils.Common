using System;
using System.Collections.Concurrent;
using System.Threading;

namespace TUtils.Common.Tasks;

public sealed class TaskStorage<T> where T : class
{
    private static readonly AsyncLocal<ConcurrentDictionary<string, object>> LocalValues = new();

    private readonly string _storageKey;

    public TaskStorage(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        _storageKey = $"{typeof(T).FullName}:{id}";
    }

    public T Value
    {
        get
        {
            var valuesByKey = GetOrInitializeValues();
            if (valuesByKey.TryGetValue(_storageKey, out var storedValue))
            {
                return storedValue as T;
            }

            return null;
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            GetOrInitializeValues()[_storageKey] = value;
        }
    }

    public void Clear()
    {
        LocalValues.Value?.TryRemove(_storageKey, out _);
    }

    private static ConcurrentDictionary<string, object> GetOrInitializeValues()
    {
        return LocalValues.Value ??= new ConcurrentDictionary<string, object>();
    }
}