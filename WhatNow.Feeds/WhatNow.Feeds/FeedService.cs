using System.Diagnostics;
using System.Globalization;
using WhatNow.Feeds.Models;
using WhatNow.Feeds.Providers;
using WhatNow.Feeds.Rules;

namespace WhatNow.Feeds;

/// <summary>
/// 读取 rules 目录并按配置抓取真实数据的数据源服务。
/// 目前实现 GitHub Trending 和 Steam 折扣；网易云、B 站在实现前会被安全跳过。
/// </summary>
public sealed class FeedService : IFeedService
{
    private const string GitHubSourceId = "github";
    private const string SteamSourceId = "steam";
    private static readonly string[] SupportedSourceIds = [GitHubSourceId, SteamSourceId];

    private readonly GitHubTrendingProvider _gitHubProvider;
    private readonly SteamDealsProvider _steamProvider;
    private readonly Dictionary<string, CacheEntry> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cacheLock = new();

    /// <summary>
    /// 创建真实数据服务，使用默认的 <see cref="HttpClient"/>（会自动遵循系统代理设置）。
    /// </summary>
    public FeedService()
        : this(new HttpClient())
    {
    }

    /// <summary>
    /// 使用调用方提供的 <see cref="HttpClient"/> 创建真实数据服务，便于测试或统一管理网络配置。
    /// </summary>
    /// <param name="httpClient">用于请求数据源的 HTTP 客户端。</param>
    public FeedService(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _gitHubProvider = new GitHubTrendingProvider(httpClient);
        _steamProvider = new SteamDealsProvider(httpClient);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetSupportedSources() => SupportedSourceIds;

    /// <inheritdoc />
    public async Task<IReadOnlyList<IdeaItem>> FetchNextAsync(
        string rulesDirectory,
        CancellationToken cancellationToken = default)
    {
        var pipeline = RuleFileLoader.LoadPipeline(rulesDirectory);
        var result = new List<IdeaItem>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var step in pipeline.Steps)
        {
            var sourceId = step.Id?.Trim().ToLowerInvariant();
            if (!step.Enabled || string.IsNullOrEmpty(sourceId) || !IsSupportedSource(sourceId))
            {
                continue;
            }

            IReadOnlyList<IdeaItem> items;
            try
            {
                items = await FetchSourceAsync(sourceId, rulesDirectory, step, pipeline.Execution, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Trace.TraceWarning($"数据源 {sourceId} 抓取失败：{ex.Message}");
                continue;
            }

            foreach (var item in items)
            {
                if (seenIds.Add(item.Id))
                {
                    result.Add(item);
                }
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IdeaItem>> FetchBySourceAsync(
        string sourceId,
        string rulesDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);

        var normalizedSourceId = sourceId.Trim().ToLowerInvariant();
        if (!IsSupportedSource(normalizedSourceId))
        {
            return [];
        }

        var pipeline = RuleFileLoader.LoadPipeline(rulesDirectory);
        var step = pipeline.Steps.FirstOrDefault(candidate =>
            candidate.Enabled &&
            string.Equals(candidate.Id?.Trim(), normalizedSourceId, StringComparison.OrdinalIgnoreCase));
        if (step is null)
        {
            return [];
        }

        try
        {
            return await FetchSourceAsync(normalizedSourceId, rulesDirectory, step, pipeline.Execution, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"数据源 {normalizedSourceId} 抓取失败：{ex.Message}");
            return [];
        }
    }

    private static bool IsSupportedSource(string sourceId)
    {
        return SupportedSourceIds.Contains(sourceId, StringComparer.OrdinalIgnoreCase);
    }

    private Task<IReadOnlyList<IdeaItem>> FetchSourceAsync(
        string sourceId,
        string rulesDirectory,
        PipelineStepRules step,
        ExecutionRules execution,
        CancellationToken cancellationToken)
    {
        return sourceId switch
        {
            GitHubSourceId => FetchGitHubAsync(rulesDirectory, step, execution, cancellationToken),
            SteamSourceId => FetchSteamAsync(rulesDirectory, step, execution, cancellationToken),
            _ => Task.FromResult<IReadOnlyList<IdeaItem>>([]),
        };
    }

    private async Task<IReadOnlyList<IdeaItem>> FetchGitHubAsync(
        string rulesDirectory,
        PipelineStepRules step,
        ExecutionRules execution,
        CancellationToken cancellationToken)
    {
        var configPath = ResolveConfigPath(rulesDirectory, step.Config, "sources/github.json");

        var config = RuleFileLoader.LoadGitHubSource(configPath);
        if (!config.Enabled)
        {
            return [];
        }

        var maxItems = config.MaxItems > 0 ? config.MaxItems : 10;
        var since = GitHubTrendingProvider.NormalizeSince(config.Since);
        var languages = GitHubTrendingProvider.NormalizeLanguages(config.Languages);
        var timeoutSeconds = execution.RequestTimeoutSeconds > 0 ? execution.RequestTimeoutSeconds : 10;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        var cacheLifetime = GetCacheLifetime(execution.CacheMinutes, config.RefreshMinutes);

        var cacheKey = BuildCacheKey(
            GitHubSourceId,
            configPath,
            string.Join('|', since, string.Join(',', languages), maxItems.ToString(CultureInfo.InvariantCulture)));
        if (cacheLifetime > TimeSpan.Zero && TryGetCached(cacheKey, out var cached))
        {
            return cached;
        }

        var items = await _gitHubProvider
            .FetchAsync(languages, since, maxItems, timeout, cancellationToken)
            .ConfigureAwait(false);

        if (items.Count > 0 && cacheLifetime > TimeSpan.Zero)
        {
            SetCached(cacheKey, items, cacheLifetime);
        }

        return items;
    }

    private async Task<IReadOnlyList<IdeaItem>> FetchSteamAsync(
        string rulesDirectory,
        PipelineStepRules step,
        ExecutionRules execution,
        CancellationToken cancellationToken)
    {
        var configPath = ResolveConfigPath(rulesDirectory, step.Config, "sources/steam.json");
        var config = RuleFileLoader.LoadSteamSource(configPath);
        if (!config.Enabled)
        {
            return [];
        }

        var maxItems = config.MaxItems > 0 ? config.MaxItems : 10;
        var region = SteamDealsProvider.NormalizeRegion(config.Region);
        var minDiscountPercent = Math.Clamp(config.MinDiscountPercent, 0, 100);
        var timeoutSeconds = execution.RequestTimeoutSeconds > 0 ? execution.RequestTimeoutSeconds : 10;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        var cacheLifetime = GetCacheLifetime(execution.CacheMinutes, config.RefreshMinutes);

        var cacheKey = BuildCacheKey(
            SteamSourceId,
            configPath,
            string.Join(
                '|',
                region,
                minDiscountPercent.ToString(CultureInfo.InvariantCulture),
                maxItems.ToString(CultureInfo.InvariantCulture)));
        if (cacheLifetime > TimeSpan.Zero && TryGetCached(cacheKey, out var cached))
        {
            return cached;
        }

        var items = await _steamProvider
            .FetchAsync(region, minDiscountPercent, maxItems, timeout, cancellationToken)
            .ConfigureAwait(false);

        if (items.Count > 0 && cacheLifetime > TimeSpan.Zero)
        {
            SetCached(cacheKey, items, cacheLifetime);
        }

        return items;
    }

    private static string ResolveConfigPath(string rulesDirectory, string? configuredPath, string defaultRelativePath)
    {
        var relativeConfigPath = string.IsNullOrWhiteSpace(configuredPath) ? defaultRelativePath : configuredPath;
        return Path.GetFullPath(Path.Combine(
            rulesDirectory,
            relativeConfigPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
    }

    private static TimeSpan GetCacheLifetime(int cacheMinutes, int refreshMinutes)
    {
        var lifetimes = new[] { cacheMinutes, refreshMinutes }
            .Where(minutes => minutes > 0)
            .Select(minutes => TimeSpan.FromMinutes(minutes))
            .ToArray();

        return lifetimes.Length == 0 ? TimeSpan.Zero : lifetimes.Min();
    }

    private static string BuildCacheKey(string sourceId, string configPath, string fingerprint)
    {
        var configStamp = File.GetLastWriteTimeUtc(configPath).Ticks;
        return string.Join(
            '|',
            sourceId,
            configPath.ToLowerInvariant(),
            configStamp.ToString(CultureInfo.InvariantCulture),
            fingerprint);
    }

    private bool TryGetCached(string key, out IReadOnlyList<IdeaItem> items)
    {
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(key, out var entry))
            {
                if (entry.ExpiresAt > DateTimeOffset.UtcNow)
                {
                    items = entry.Items;
                    return true;
                }

                _cache.Remove(key);
            }
        }

        items = [];
        return false;
    }

    private void SetCached(string key, IReadOnlyList<IdeaItem> items, TimeSpan lifetime)
    {
        lock (_cacheLock)
        {
            _cache[key] = new CacheEntry(items.ToArray(), DateTimeOffset.UtcNow + lifetime);
        }
    }

    private sealed record CacheEntry(IReadOnlyList<IdeaItem> Items, DateTimeOffset ExpiresAt);
}
