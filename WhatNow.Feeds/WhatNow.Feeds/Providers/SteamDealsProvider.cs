using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using WhatNow.Feeds.Models;

namespace WhatNow.Feeds.Providers;

/// <summary>
/// 读取 Steam 商店搜索的折扣结果，并转换为统一的 IdeaItem。
/// Steam 没有提供“按折扣筛选全站游戏”的官方 JSON API；商店搜索页在
/// infinite=1 时会返回包含 results_html 的 JSON，因此这里解析其中每个折扣条目。
/// </summary>
internal sealed class SteamDealsProvider
{
    private const string SteamStoreOrigin = "https://store.steampowered.com";
    private const string StoreLanguage = "schinese";
    private const int SearchPageSize = 100;
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    private readonly HttpClient _httpClient;

    public SteamDealsProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<IdeaItem>> FetchAsync(
        string region,
        int minDiscountPercent,
        int maxItems,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (maxItems <= 0)
        {
            return [];
        }

        var uri = BuildSearchUri(region);
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("WhatNow/1.0");
        request.Headers.Accept.ParseAdd("application/json,text/html;q=0.9");
        request.Headers.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8");

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(timeoutSource.Token).ConfigureAwait(false);
        return ParseSearchResponse(json, minDiscountPercent, maxItems);
    }

    internal static Uri BuildSearchUri(string region)
    {
        var normalizedRegion = NormalizeRegion(region);
        var query = $"?query&start=0&count={SearchPageSize}&specials=1&infinite=1"
            + $"&cc={Uri.EscapeDataString(normalizedRegion)}&l={StoreLanguage}";
        return new Uri($"{SteamStoreOrigin}/search/results/{query}");
    }

    internal static string NormalizeRegion(string? region)
    {
        var normalized = (region ?? string.Empty).Trim().ToUpperInvariant();
        return normalized.Length == 0 ? "CN" : normalized;
    }

    internal static IReadOnlyList<IdeaItem> ParseSearchResponse(string json, int minDiscountPercent, int maxItems)
    {
        if (maxItems <= 0 || string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !IsSuccessfulResponse(root) ||
            !root.TryGetProperty("results_html", out var resultsHtml) ||
            resultsHtml.ValueKind != JsonValueKind.String)
        {
            return [];
        }

        return ParseResultsHtml(resultsHtml.GetString(), minDiscountPercent, maxItems);
    }

    private static bool IsSuccessfulResponse(JsonElement root)
    {
        if (!root.TryGetProperty("success", out var success))
        {
            return false;
        }

        return success.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.Number => success.TryGetInt32(out var value) && value == 1,
            _ => false,
        };
    }

    private static IReadOnlyList<IdeaItem> ParseResultsHtml(string? resultsHtml, int minDiscountPercent, int maxItems)
    {
        if (string.IsNullOrWhiteSpace(resultsHtml))
        {
            return [];
        }

        var threshold = Math.Clamp(minDiscountPercent, 0, 100);
        var document = new HtmlDocument();
        document.LoadHtml(resultsHtml);

        var rows = document.DocumentNode.SelectNodes(
            "//a[contains(concat(' ', normalize-space(@class), ' '), ' search_result_row ')]");
        if (rows is null)
        {
            return [];
        }

        var items = new List<IdeaItem>(maxItems);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            if (items.Count >= maxItems)
            {
                break;
            }

            var appId = row.GetAttributeValue("data-ds-appid", string.Empty).Trim();
            if (appId.Length == 0 || !appId.All(char.IsAsciiDigit))
            {
                continue;
            }

            var discountNode = row.SelectSingleNode(".//*[@data-discount]");
            if (!int.TryParse(
                    discountNode?.GetAttributeValue("data-discount", string.Empty),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var discountPercent) ||
                discountPercent < threshold)
            {
                continue;
            }

            var id = "steam:" + appId;
            if (!seenIds.Add(id))
            {
                continue;
            }

            var title = DecodeText(row.SelectSingleNode(".//span[contains(@class,'title')]"));
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var originalPrice = DecodeText(
                row.SelectSingleNode(".//div[contains(@class,'discount_original_price')]"));
            var finalPrice = DecodeText(
                row.SelectSingleNode(".//div[contains(@class,'discount_final_price')]"));
            var imageUrl = ResolveImageUrl(
                row.SelectSingleNode(".//div[contains(@class,'search_capsule')]//img"));

            items.Add(new IdeaItem(
                Id: id,
                Source: "steam",
                Title: title,
                Summary: string.Empty,
                Url: $"{SteamStoreOrigin}/app/{appId}/",
                ImageUrl: imageUrl,
                Tag: "折扣",
                PublishedAt: null,
                Attributes: BuildAttributes(discountPercent, finalPrice, originalPrice)));
        }

        return items;
    }

    private static IReadOnlyDictionary<string, string> BuildAttributes(
        int discountPercent,
        string? finalPrice,
        string? originalPrice)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["discountPercent"] = discountPercent.ToString(CultureInfo.InvariantCulture),
        };

        if (!string.IsNullOrWhiteSpace(finalPrice))
        {
            attributes["finalPrice"] = finalPrice;
        }

        if (!string.IsNullOrWhiteSpace(originalPrice))
        {
            attributes["originalPrice"] = originalPrice;
        }

        return attributes;
    }

    private static string? ResolveImageUrl(HtmlNode? imageNode)
    {
        var rawSource = imageNode?.GetAttributeValue("src", string.Empty);
        if (string.IsNullOrWhiteSpace(rawSource))
        {
            return null;
        }

        var source = WebUtility.HtmlDecode(rawSource.Trim());
        if (Uri.TryCreate(source, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeHttp))
        {
            return absolute.AbsoluteUri;
        }

        if (Uri.TryCreate(new Uri(SteamStoreOrigin), source, out var relative) &&
            relative.Scheme == Uri.UriSchemeHttps)
        {
            return relative.AbsoluteUri;
        }

        return null;
    }

    private static string? DecodeText(HtmlNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var text = WhitespaceRegex.Replace(node.InnerText, " ").Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return WebUtility.HtmlDecode(text);
    }
}
