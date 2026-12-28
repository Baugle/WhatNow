using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using WhatNow.Feeds.Models;

namespace WhatNow.Feeds.Providers;

/// <summary>
/// 抓取并解析 GitHub Trending 页面。GitHub 没有提供 Trending 的官方 API，
/// 因此这里读取公开的 HTML 页面并把每个项目转换为统一的 IdeaItem。
/// </summary>
internal sealed class GitHubTrendingProvider
{
    private const string GitHubOrigin = "https://github.com";
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex PeriodStarsRegex = new(
        @"([\d,]+)\s+stars?\s+(today|this\s+week|this\s+month)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly string[] AllowedSinceValues = ["daily", "weekly", "monthly"];

    private readonly HttpClient _httpClient;

    public GitHubTrendingProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<IdeaItem>> FetchAsync(
        IReadOnlyList<string> languages,
        string since,
        int maxItems,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (maxItems <= 0 || languages.Count == 0)
        {
            return [];
        }

        var pageTasks = new Task<IReadOnlyList<IdeaItem>>[languages.Count];
        for (var i = 0; i < languages.Count; i++)
        {
            pageTasks[i] = FetchPageSafelyAsync(languages[i], since, timeout, cancellationToken);
        }

        var pages = await Task.WhenAll(pageTasks).ConfigureAwait(false);
        return MergeRoundRobin(pages, maxItems);
    }

    private async Task<IReadOnlyList<IdeaItem>> FetchPageSafelyAsync(
        string language,
        string since,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        try
        {
            return await FetchPageAsync(language, since, timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Trace.TraceWarning($"GitHub Trending 页面请求超时：language='{language}'，since='{since}'。");
            return [];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"GitHub Trending 页面抓取失败：language='{language}'，since='{since}'，{ex.Message}");
            return [];
        }
    }

    private async Task<IReadOnlyList<IdeaItem>> FetchPageAsync(
        string language,
        string since,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var uri = BuildTrendingUri(language, since);
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("WhatNow/1.0");
        request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml");
        request.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.9");

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var html = await response.Content.ReadAsStringAsync(timeoutSource.Token).ConfigureAwait(false);
        return Parse(html);
    }

    internal static Uri BuildTrendingUri(string language, string since)
    {
        var normalizedLanguage = (language ?? string.Empty).Trim().Trim('/').ToLowerInvariant();
        var path = normalizedLanguage.Length == 0
            ? "/trending"
            : "/trending/" + Uri.EscapeDataString(normalizedLanguage);

        return new Uri($"{GitHubOrigin}{path}?since={Uri.EscapeDataString(since)}");
    }

    internal static IReadOnlyList<IdeaItem> Parse(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        var document = new HtmlDocument();
        document.LoadHtml(html);

        var articles = document.DocumentNode.SelectNodes(
            "//article[contains(concat(' ', normalize-space(@class), ' '), ' Box-row ')]");
        if (articles is null)
        {
            return [];
        }

        var items = new List<IdeaItem>(articles.Count);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var article in articles)
        {
            var repoLink = article.SelectSingleNode(".//h2//a[@href]");
            if (!TryGetRepoPath(repoLink?.GetAttributeValue("href", string.Empty), out var repoPath))
            {
                continue;
            }

            var id = "github:" + repoPath;
            if (!seenIds.Add(id))
            {
                continue;
            }

            var description = DecodeText(article.SelectSingleNode(".//p[contains(@class,'color-fg-muted')]"))
                ?? DecodeText(article.SelectSingleNode(".//p"));
            var language = DecodeText(article.SelectSingleNode(".//*[@itemprop='programmingLanguage']"));
            var totalStars = ParseCount(DecodeText(article.SelectSingleNode(".//a[contains(@href,'/stargazers')]")));
            var periodStars = ParsePeriodStars(article);

            items.Add(new IdeaItem(
                Id: id,
                Source: "github",
                Title: repoPath,
                Summary: BuildSummary(description, language, periodStars, totalStars),
                Url: $"{GitHubOrigin}/{repoPath}",
                ImageUrl: null,
                Tag: "热榜",
                PublishedAt: null));
        }

        return items;
    }

    private static IReadOnlyList<IdeaItem> MergeRoundRobin(IReadOnlyList<IdeaItem>[] pages, int maxItems)
    {
        var result = new List<IdeaItem>(maxItems);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var maxPageLength = pages.Length == 0 ? 0 : pages.Max(page => page.Count);

        for (var rank = 0; rank < maxPageLength && result.Count < maxItems; rank++)
        {
            foreach (var page in pages)
            {
                if (rank >= page.Count)
                {
                    continue;
                }

                var item = page[rank];
                if (seenIds.Add(item.Id))
                {
                    result.Add(item);
                }

                if (result.Count >= maxItems)
                {
                    break;
                }
            }
        }

        return result;
    }

    private static bool TryGetRepoPath(string? href, out string repoPath)
    {
        repoPath = string.Empty;
        if (string.IsNullOrWhiteSpace(href))
        {
            return false;
        }

        var value = href.Trim();
        const string absolutePrefix = GitHubOrigin + "/";
        if (value.StartsWith(absolutePrefix, StringComparison.OrdinalIgnoreCase))
        {
            value = value[absolutePrefix.Length..];
        }
        else if (!value.StartsWith('/'))
        {
            return false;
        }

        var queryIndex = value.IndexOfAny(['?', '#']);
        if (queryIndex >= 0)
        {
            value = value[..queryIndex];
        }

        var cleaned = Uri.UnescapeDataString(value.Trim('/'));
        var segments = cleaned.Split('/');
        if (segments.Length != 2 ||
            segments.Any(segment => string.IsNullOrWhiteSpace(segment) || segment is "." or ".."))
        {
            return false;
        }

        repoPath = cleaned;
        return true;
    }

    private static PeriodStarGain? ParsePeriodStars(HtmlNode article)
    {
        var nodes = article.SelectNodes(".//span[contains(@class,'float-sm-right')]");
        if (nodes is null)
        {
            return null;
        }

        foreach (var node in nodes)
        {
            var text = NormalizeText(node.InnerText);
            var match = PeriodStarsRegex.Match(text);
            if (match.Success)
            {
                var count = ParseCount(match.Groups[1].Value);
                if (!count.HasValue)
                {
                    continue;
                }

                var label = NormalizeText(match.Groups[2].Value).ToLowerInvariant() switch
                {
                    "this week" => "本周",
                    "this month" => "本月",
                    _ => "今日",
                };
                return new PeriodStarGain(count.Value, label);
            }
        }

        return null;
    }

    private static string BuildSummary(
        string? description,
        string? language,
        PeriodStarGain? periodStars,
        long? totalStars)
    {
        var highlights = new List<string>();
        if (periodStars is { } starGain)
        {
            highlights.Add($"{starGain.Label} +{starGain.Count.ToString("N0", CultureInfo.InvariantCulture)} 星");
        }

        if (totalStars.HasValue)
        {
            highlights.Add($"总星 {totalStars.Value.ToString("N0", CultureInfo.InvariantCulture)}");
        }

        if (!string.IsNullOrWhiteSpace(language))
        {
            highlights.Add(language);
        }

        var summary = string.Join(" · ", highlights);
        if (!string.IsNullOrWhiteSpace(description))
        {
            summary = summary.Length == 0 ? description : $"{summary} · {description}";
        }

        return summary.Length == 0 ? "GitHub Trending 热门项目" : summary;
    }

    private static long? ParseCount(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var digits = new string(text.Where(char.IsDigit).ToArray());
        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static string? DecodeText(HtmlNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var text = NormalizeText(node.InnerText);
        if (text.Length == 0)
        {
            return null;
        }

        return WebUtility.HtmlDecode(text);
    }

    private static string NormalizeText(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? string.Empty : WhitespaceRegex.Replace(text, " ").Trim();
    }

    internal static string NormalizeSince(string? since)
    {
        var normalized = (since ?? string.Empty).Trim().ToLowerInvariant();
        return AllowedSinceValues.Contains(normalized, StringComparer.Ordinal) ? normalized : "daily";
    }

    internal static IReadOnlyList<string> NormalizeLanguages(IReadOnlyList<string>? configuredLanguages)
    {
        var languages = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var configured in configuredLanguages is { Count: > 0 } ? configuredLanguages : [string.Empty])
        {
            var normalized = (configured ?? string.Empty).Trim().Trim('/').ToLowerInvariant();
            if (seen.Add(normalized))
            {
                languages.Add(normalized);
            }
        }

        if (languages.Count == 0)
        {
            languages.Add(string.Empty);
        }

        return languages;
    }

    private readonly record struct PeriodStarGain(long Count, string Label);
}
