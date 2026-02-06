using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using TwitchLib.Api;
using TwitchLib.Api.Helix.Models.Streams.GetStreams;
using TwitchScanAPI.Global;

namespace TwitchScanAPI.HostedServices;

public class TwitchStreamBatcherv2(IConfiguration config)
{
    private readonly TwitchAPI _api = new()
    {
        Settings =
        {
            ClientId = config.GetValue<string>(Variables.TwitchClientId),
            Secret = config.GetValue<string>(Variables.TwitchClientSecret)
        }
    };
    private readonly TimeSpan _cacheDuration = TimeSpan.FromSeconds(30);           // e.g. TimeSpan.FromSeconds(45)
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    // In-memory cache: login → (stream info or null if offline, last fetch time)
    private readonly Dictionary<string, (Stream? Stream, DateTime FetchedAt)> _cache
        = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets fresh-enough stream info for one channel.
    /// Triggers a batched refresh of all stale channels if needed.
    /// </summary>
    public async Task<(Stream? Stream, bool IsFresh)> GetStreamInfoAsync(string channelLogin, bool force = false)
    {
        channelLogin = channelLogin.ToLowerInvariant();

        lock (_cache)
        {
            if (_cache.TryGetValue(channelLogin, out var entry) &&
                !force &&
                DateTime.UtcNow - entry.FetchedAt < _cacheDuration)
            {
                return (entry.Stream, true);
            }
        }

        await RefreshStaleChannelsAsync();

        lock (_cache)
        {
            return _cache.TryGetValue(channelLogin, out var entry) ? (entry.Stream, DateTime.UtcNow - entry.FetchedAt < _cacheDuration) : (null, false);
        }
    }

    /// <summary>
    /// Refreshes ALL channels that are currently considered stale.
    /// Batches in chunks of 100.
    /// </summary>
    private async Task RefreshStaleChannelsAsync()
    {
        if (!await _semaphore.WaitAsync(0)) return; // already refreshing → skip
        try
        {
            List<string> staleLogins;

            lock (_cache)
            {
                staleLogins = _cache
                    .Where(kv => DateTime.UtcNow - kv.Value.FetchedAt >= _cacheDuration)
                    .Select(kv => kv.Key)
                    .ToList();

                // Also include channels never seen before? → usually you register them first
            }

            if (staleLogins.Count == 0) return;
            const int batchSize = 100;

            for (var offset = 0; offset < staleLogins.Count; offset += batchSize)
            {
                var batch = staleLogins.Skip(offset).Take(batchSize).ToList();

                GetStreamsResponse response;
                try
                {
                    response = await _api.Helix.Streams.GetStreamsAsync(
                        userLogins: batch,
                        first: 100);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Batch fetch error ({batch.Count} channels): {ex.Message}");
                    continue; // or implement retry
                }

                var liveDict = response.Streams
                    .ToDictionary(s => s.UserLogin.ToLowerInvariant(), s => s);

                lock (_cache)
                {
                    var now = DateTime.UtcNow;
                    foreach (var login in batch)
                    {
                        liveDict.TryGetValue(login, out var stream);
                        _cache[login] = (stream, now);
                    }
                }
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    // Optional: call this when you first add a channel you care about
    public void RegisterChannel(string channelLogin)
    {
        channelLogin = channelLogin.ToLowerInvariant();
        lock (_cache)
        {
            if (!_cache.ContainsKey(channelLogin))
                _cache[channelLogin] = (null, DateTime.MinValue);
        }
    }
}