using System.Diagnostics;
using System.Globalization;
using WhatNow.Feeds.Models;
using WhatNow.Feeds.Providers;
using WhatNow.Feeds.Rules;

namespace WhatNow.Feeds;

/// <summary>
/// 读取 rules 目录并按配置抓取真实数据的数据源服务。
/// 目前实现 GitHub Trending；Steam、网易云、B 站在实现前会被安全跳过。
/// </summary>
public sealed class FeedService : IFeedService
{
    private const string GitHubSourceId = "github";
    private static readonly string[] SupportedSourceIds = [GitHubSourceId];

    private readonly GitHubTrendingProvider _gitHubProvider;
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
            if (!step.Enabled || !string.Equals(step.Id, GitHubSourceId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            IReadOnlyList<IdeaItem> items;
            try
            {
                items = await FetchGitHubAsync(rulesDirectory, step, pipeline.Execution, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Trace.TraceWarning($"数据源 github 抓取失败：{ex.Message}");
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

        if (!string.Equals(sourceId.Trim(), GitHubSourceId, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var pipeline = RuleFileLoader.LoadPipeline(rulesDirectory);
        var step = pipeline.Steps.FirstOrDefault(candidate =>
            candidate.Enabled && string.Equals(candidate.Id, GitHubSourceId, StringComparison.OrdinalIgnoreCase));
        if (step is null)
        {
            return [];
        }

        try
        {
            return await FetchGitHubAsync(rulesDirectory, step, pipeline.Execution, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"数据源 github 抓取失败：{ex.Message}");
            return [];
        }
    }

    private async Task<IReadOnlyList<IdeaItem>> FetchGitHubAsync(
        string rulesDirectory,
        PipelineStepRules step,
        ExecutionRules execution,
        CancellationToken cancellationToken)
    {
        var relativeConfigPath = string.IsNullOrWhiteSpace(step.Config)
            ? "sources/github.json"
            : step.Config;
        var configPath = Path.GetFullPath(Path.Combine(
            rulesDirectory,
            relativeConfigPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));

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

        var cacheKey = BuildCacheKey(configPath, since, languages, maxItems);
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

    private static TimeSpan GetCacheLifetime(int cacheMinutes, int refreshMinutes)
    {
        var lifetimes = new[] { cacheMinutes, refreshMinutes }
            .Where(minutes => minutes > 0)
            .Select(minutes => TimeSpan.FromMinutes(minutes))
            .ToArray();

        return lifetimes.Length == 0 ? TimeSpan.Zero : lifetimes.Min();
    }

    private static string BuildCacheKey(string configPath, string since, IReadOnlyList<string> languages, int maxItems)
    {
        var configStamp = File.GetLastWriteTimeUtc(configPath).Ticks;
        return string.Join(
            '|',
            GitHubSourceId,
            configPath.ToLowerInvariant(),
            configStamp.ToString(CultureInfo.InvariantCulture),
            since,
            string.Join(',', languages),
            maxItems.ToString(CultureInfo.InvariantCulture));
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
