using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Domain.Tenant;
using Shark.SharedKernel.Abstractions;

namespace Shark.Platform.Infrastructure.Caching;

/// <summary>B07: dictionary cache with explicit invalidation when a dictionary changes.</summary>
public sealed class DictionaryCache : IDictionaryCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private readonly IMemoryCache _cache;
    private readonly IRepository<SysDictItem> _items;
    private readonly ConcurrentDictionary<string, byte> _keys = new();

    public DictionaryCache(IMemoryCache cache, IRepository<SysDictItem> items)
    {
        _cache = cache;
        _items = items;
    }

    public async Task<string?> GetAsync(string dictType, string dictCode, CancellationToken ct = default)
    {
        var key = Key(dictType, dictCode);
        if (_cache.TryGetValue(key, out string? cached))
        {
            return cached;
        }

        var item = await _items.FirstOrDefaultAsync(
            d => d.DictType == dictType && d.DictCode == dictCode && d.Status == "Active", ct);
        var value = item?.DictLabel;
        await SetAsync(dictType, dictCode, value ?? string.Empty, ct);
        return value;
    }

    public Task SetAsync(string dictType, string dictCode, string value, CancellationToken ct = default)
    {
        var key = Key(dictType, dictCode);
        _keys.TryAdd(key, 0);
        _cache.Set(key, value, Ttl);
        return Task.CompletedTask;
    }

    public Task InvalidateAsync(string dictType, CancellationToken ct = default)
    {
        var prefix = dictType + ":";
        foreach (var key in _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)))
        {
            _cache.Remove(key);
            _keys.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }

    private static string Key(string dictType, string dictCode) => $"{dictType}:{dictCode}";
}
