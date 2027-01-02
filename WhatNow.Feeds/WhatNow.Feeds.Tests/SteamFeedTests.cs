using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using WhatNow.Feeds.Models;

namespace WhatNow.Feeds.Tests;

public sealed class SteamFeedTests : IDisposable
{
    private readonly string _rulesDirectory = Path.Combine(
        Path.GetTempPath(),
        "WhatNow.Feeds.Tests",
        Guid.NewGuid().ToString("N"));

    public SteamFeedTests()
    {
        Directory.CreateDirectory(Path.Combine(_rulesDirectory, "sources"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_rulesDirectory, recursive: true);
        }
        catch
        {
            // 清理临时规则目录失败不影响测试结果。
        }
    }

    [Fact]
    public async Task FetchBySourceAsync_ParsesRealSteamSearchSnapshot()
    {
        WriteSteamRules();
        var json = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "SteamSearchSample.json"));

        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal("store.steampowered.com", request.RequestUri!.Host);
            Assert.Contains("WhatNow/", request.Headers.UserAgent.ToString());
            return JsonResponse(json);
        });
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchBySourceAsync("steam", _rulesDirectory);

        Assert.Equal(10, items.Count);
        Assert.Equal(
            [
                "steam:4080220",
                "steam:1091500",
                "steam:1426210",
                "steam:1771300",
                "steam:1086940",
                "steam:413150",
                "steam:3240220",
                "steam:1174180",
                "steam:1245620",
                "steam:4356430",
            ],
            items.Select(item => item.Id));
        Assert.DoesNotContain(items, item => item.Id == "steam:3932890");

        var first = items[0];
        Assert.Equal("steam", first.Source);
        Assert.Equal("EA SPORTS FC™ 27", first.Title);
        Assert.Equal(string.Empty, first.Summary);
        Assert.Equal("https://store.steampowered.com/app/4080220/", first.Url);
        Assert.Equal("折扣", first.Tag);
        Assert.Null(first.PublishedAt);
        Assert.NotNull(first.ImageUrl);
        Assert.Contains("/store_item_assets/steam/apps/4080220/", first.ImageUrl);
        Assert.NotNull(first.Attributes);
        Assert.Equal(3, first.Attributes.Count);
        Assert.Equal("60", first.Attributes["discountPercent"]);
        Assert.Equal("¥99.20", first.Attributes["finalPrice"]);
        Assert.Equal("¥248.00", first.Attributes["originalPrice"]);
        Assert.All(items, item => Assert.Equal(string.Empty, item.Summary));

        var requested = Assert.Single(handler.Requests);
        Assert.Equal("/search/results/", requested.AbsolutePath);
        Assert.Contains("count=100", requested.Query);
        Assert.Contains("specials=1", requested.Query);
        Assert.Contains("infinite=1", requested.Query);
        Assert.Contains("cc=CN", requested.Query);
        Assert.Contains("l=schinese", requested.Query);
    }

    [Fact]
    public async Task FetchBySourceAsync_AppliesDiscountRegionDedupeAndMaxItems()
    {
        WriteSteamRules(region: "us", minDiscountPercent: 30, maxItems: 3);
        var json = SteamJson(
            SteamRow("100", "Below threshold", 29),
            SteamRow("200", "Exactly thirty", 30, originalPrice: "¥100.00", finalPrice: "¥70.00"),
            SteamRow("300", "Fifty percent", 50),
            SteamRow("200", "Duplicate must be skipped", 70),
            SteamRow("400", "Forty percent", 40),
            SteamRow("500", "Should not fit", 90));

        using var handler = new StubHttpMessageHandler(_ => JsonResponse(json));
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchBySourceAsync("steam", _rulesDirectory);

        Assert.Equal(["steam:200", "steam:300", "steam:400"], items.Select(item => item.Id));
        var exactlyThirty = items[0].Attributes!;
        Assert.Equal("30", exactlyThirty["discountPercent"]);
        Assert.Equal("¥70.00", exactlyThirty["finalPrice"]);
        Assert.Equal("¥100.00", exactlyThirty["originalPrice"]);
        Assert.Equal(string.Empty, items[0].Summary);
        var fiftyPercent = items[1].Attributes!;
        Assert.Equal("50", fiftyPercent["discountPercent"]);
        Assert.Equal("¥39.60", fiftyPercent["finalPrice"]);
        Assert.Equal("¥198.00", fiftyPercent["originalPrice"]);
        Assert.Equal(string.Empty, items[1].Summary);
        Assert.Contains("cc=US", Assert.Single(handler.Requests).Query);
    }

    [Fact]
    public async Task FetchBySourceAsync_OmitsMissingSteamPriceAttributes()
    {
        WriteSteamRules(minDiscountPercent: 0);
        var json = SteamJson(
            SteamRow("700", "Missing original price", 45, originalPrice: null, finalPrice: "¥54.00"),
            SteamRow("800", "Missing final price", 50, originalPrice: "¥100.00", finalPrice: null));
        using var handler = new StubHttpMessageHandler(_ => JsonResponse(json));
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchBySourceAsync("steam", _rulesDirectory);

        Assert.Equal(2, items.Count);
        var missingOriginal = items[0].Attributes!;
        Assert.Equal(2, missingOriginal.Count);
        Assert.Equal("45", missingOriginal["discountPercent"]);
        Assert.Equal("¥54.00", missingOriginal["finalPrice"]);
        Assert.False(missingOriginal.ContainsKey("originalPrice"));
        Assert.Equal(string.Empty, items[0].Summary);

        var missingFinal = items[1].Attributes!;
        Assert.Equal(2, missingFinal.Count);
        Assert.Equal("50", missingFinal["discountPercent"]);
        Assert.Equal("¥100.00", missingFinal["originalPrice"]);
        Assert.False(missingFinal.ContainsKey("finalPrice"));
        Assert.Equal(string.Empty, items[1].Summary);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task FetchNextAsync_SteamDisabledByConfigOrPipelineDoesNotSendHttp(
        bool sourceEnabled,
        bool stepEnabled)
    {
        WriteSteamRules(enabled: sourceEnabled, stepEnabled: stepEnabled);
        using var handler = new StubHttpMessageHandler(_ => JsonResponse(
            SteamJson(SteamRow("200", "Should not be requested", 50))));
        var service = new FeedService(new HttpClient(handler));

        Assert.Empty(await service.FetchNextAsync(_rulesDirectory));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task FetchNextAsync_CombinesSteamAndGitHubInPipelineOrder()
    {
        WriteSteamConfig(maxItems: 1);
        WriteGitHubConfig(maxItems: 1);
        WritePipeline(
            timeoutSeconds: 5,
            cacheMinutes: 0,
            new { id = "steam", enabled = true, config = "sources/steam.json" },
            new { id = "github", enabled = true, config = "sources/github.json" });

        using var handler = new StubHttpMessageHandler(request => request.RequestUri!.Host switch
        {
            "store.steampowered.com" => JsonResponse(
                SteamJson(SteamRow("200", "Steam first", 50))),
            "github.com" => HtmlResponse(
                GitHubPage(GitHubArticle("acme/gh-only"))),
            _ => throw new InvalidOperationException($"Unexpected host: {request.RequestUri.Host}"),
        });
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchNextAsync(_rulesDirectory);

        Assert.Equal(["steam:200", "github:acme/gh-only"], items.Select(item => item.Id));
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public async Task FetchBySourceAsync_SteamCachesSuccessfulResultsPerServiceInstance()
    {
        WriteSteamRules(cacheMinutes: 60, refreshMinutes: 360);
        var callCount = 0;
        using var handler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref callCount);
            return JsonResponse(SteamJson(SteamRow("600", "Cached deal", 50)));
        });
        var service = new FeedService(new HttpClient(handler));

        var first = await service.FetchBySourceAsync("steam", _rulesDirectory);
        var second = await service.FetchBySourceAsync("steam", _rulesDirectory);

        Assert.Equal("steam:600", Assert.Single(first).Id);
        Assert.Equal("steam:600", Assert.Single(second).Id);
        Assert.Equal(1, callCount);

        var anotherService = new FeedService(new HttpClient(handler));
        var third = await anotherService.FetchBySourceAsync("steam", _rulesDirectory);
        Assert.Equal("steam:600", Assert.Single(third).Id);
        Assert.Equal(2, callCount);
    }

    [Fact]
    public async Task FetchBySourceAsync_SteamReturnsEmptyWhenStoreReturnsError()
    {
        WriteSteamRules();
        using var handler = new StubHttpMessageHandler(
            _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var service = new FeedService(new HttpClient(handler));

        Assert.Empty(await service.FetchBySourceAsync("steam", _rulesDirectory));
        Assert.Single(handler.Requests);
    }

    private void WriteSteamRules(
        bool enabled = true,
        string region = "CN",
        int minDiscountPercent = 30,
        int maxItems = 10,
        int refreshMinutes = 0,
        bool stepEnabled = true,
        int timeoutSeconds = 5,
        int cacheMinutes = 60)
    {
        WriteSteamConfig(enabled, region, minDiscountPercent, maxItems, refreshMinutes);
        WritePipeline(
            timeoutSeconds,
            cacheMinutes,
            new { id = "steam", enabled = stepEnabled, config = "sources/steam.json" });
    }

    private void WriteSteamConfig(
        bool enabled = true,
        string region = "CN",
        int minDiscountPercent = 30,
        int maxItems = 10,
        int refreshMinutes = 0)
    {
        File.WriteAllText(
            Path.Combine(_rulesDirectory, "sources", "steam.json"),
            JsonSerializer.Serialize(new
            {
                source = "steam",
                enabled,
                displayName = "Steam 最近折扣",
                refreshMinutes,
                region,
                minDiscountPercent,
                maxItems,
            }));
    }

    private void WriteGitHubConfig(int maxItems = 10)
    {
        File.WriteAllText(
            Path.Combine(_rulesDirectory, "sources", "github.json"),
            JsonSerializer.Serialize(new
            {
                source = "github",
                enabled = true,
                displayName = "GitHub 热门项目",
                refreshMinutes = 0,
                since = "daily",
                languages = new[] { "csharp" },
                maxItems,
            }));
    }

    private void WritePipeline(int timeoutSeconds, int cacheMinutes, params object[] steps)
    {
        File.WriteAllText(
            Path.Combine(_rulesDirectory, "pipeline.json"),
            JsonSerializer.Serialize(new
            {
                version = "1.0",
                execution = new
                {
                    mode = "sequential_round_robin",
                    itemsPerTrigger = 1,
                    requestTimeoutSeconds = timeoutSeconds,
                    cacheMinutes,
                },
                steps,
            }));
    }

    private static string SteamJson(params string[] rows)
    {
        return JsonSerializer.Serialize(new
        {
            success = 1,
            results_html = string.Concat(rows),
            total_count = rows.Length,
            start = 0,
        });
    }

    private static string SteamRow(
        string appId,
        string title,
        int discountPercent,
        string? originalPrice = "¥198.00",
        string? finalPrice = "¥39.60",
        string imageUrl = "https://cdn.example.test/capsule.jpg")
    {
        var originalPriceHtml = string.IsNullOrWhiteSpace(originalPrice)
            ? string.Empty
            : $"<div class=\"discount_original_price\">{WebUtility.HtmlEncode(originalPrice)}</div>";
        var finalPriceHtml = string.IsNullOrWhiteSpace(finalPrice)
            ? string.Empty
            : $"<div class=\"discount_final_price\">{WebUtility.HtmlEncode(finalPrice)}</div>";

        return $"""
            <a href="https://store.steampowered.com/app/{appId}/?snr=test"
               data-ds-appid="{appId}" class="search_result_row ds_collapse_flag ">
              <div class="search_capsule"><img src="{WebUtility.HtmlEncode(imageUrl)}"></div>
              <div class="responsive_search_name_combined">
                <div class="search_name ellipsis"><span class="title">{WebUtility.HtmlEncode(title)}</span></div>
                <div class="search_price_discount_combined responsive_secondrow" data-price-final="3960">
                  <div class="discount_block search_discount_block" data-discount="{discountPercent}" data-bundlediscount="0">
                    <div class="discount_pct" aria-hidden="true">-{discountPercent}%</div>
                    <div class="discount_prices" aria-hidden="true">
                      {originalPriceHtml}
                      {finalPriceHtml}
                    </div>
                  </div>
                </div>
              </div>
            </a>
            """;
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private static HttpResponseMessage HtmlResponse(string html)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(html, Encoding.UTF8, "text/html"),
        };
    }

    private static string GitHubPage(params string[] articles)
    {
        return "<!DOCTYPE html><html><body>" + string.Concat(articles) + "</body></html>";
    }

    private static string GitHubArticle(string repo)
    {
        return $"""
            <article class="Box-row">
              <h2><a href="/{repo}">{repo}</a></h2>
              <p class="color-fg-muted">An example GitHub project.</p>
              <a href="/{repo}/stargazers">1,000</a>
              <span class="d-inline-block float-sm-right">10 stars today</span>
            </article>
            """;
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public ConcurrentQueue<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Enqueue(request.RequestUri!);
            return Task.FromResult(responder(request));
        }
    }
}
