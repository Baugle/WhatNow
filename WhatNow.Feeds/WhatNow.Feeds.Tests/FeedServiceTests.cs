using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using WhatNow.Feeds.Models;

namespace WhatNow.Feeds.Tests;

public sealed class FeedServiceTests : IDisposable
{
    private readonly string _rulesDirectory = Path.Combine(
        Path.GetTempPath(),
        "WhatNow.Feeds.Tests",
        Guid.NewGuid().ToString("N"));

    public FeedServiceTests()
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
    public void GetSupportedSources_ReportsImplementedSourcesInOrder()
    {
        using var handler = new StubHttpMessageHandler(_ => HtmlResponse(string.Empty));
        var service = new FeedService(new HttpClient(handler));

        Assert.Equal(["github", "steam"], service.GetSupportedSources());
    }

    [Fact]
    public async Task FetchNextAsync_ParsesRealTrendingSnapshot()
    {
        WriteRules(languages: ["csharp", "cpp", "python", ""], maxItems: 10);
        var realHtml = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "GitHubTrendingRealSample.html"));

        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal("github.com", request.RequestUri!.Host);
            Assert.Contains("WhatNow/", request.Headers.UserAgent.ToString());
            Assert.Contains("en-US", request.Headers.AcceptLanguage.ToString());
            return HtmlResponse(realHtml);
        });
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchNextAsync(_rulesDirectory);

        var item = Assert.Single(items);
        Assert.Equal("github:Thysrael/Horizon", item.Id);
        Assert.Equal("github", item.Source);
        Assert.Equal("Thysrael/Horizon", item.Title);
        Assert.Equal("https://github.com/Thysrael/Horizon", item.Url);
        Assert.Equal("热榜", item.Tag);
        Assert.Null(item.ImageUrl);
        Assert.Null(item.PublishedAt);
        Assert.Equal(
            "📡 Your own AI-powered news radar. Generates daily briefings in English & Chinese. | 用 AI 构建你专属的新闻雷达",
            item.Summary);
        Assert.NotNull(item.Attributes);
        Assert.Equal(4, item.Attributes.Count);
        Assert.Equal("今日", item.Attributes["periodLabel"]);
        Assert.Equal("1295", item.Attributes["periodStars"]);
        Assert.Equal("18978", item.Attributes["totalStars"]);
        Assert.Equal("Python", item.Attributes["language"]);

        var requested = handler.Requests.Select(uri => uri.ToString()).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(
            [
                "https://github.com/trending/cpp?since=daily",
                "https://github.com/trending/csharp?since=daily",
                "https://github.com/trending/python?since=daily",
                "https://github.com/trending?since=daily",
            ],
            requested);
    }

    [Fact]
    public async Task FetchBySourceAsync_RoundRobinsLanguagesDeduplicatesAndCapsAtMaxItems()
    {
        WriteRules(languages: ["csharp", "cpp", "python", ""], since: "weekly", maxItems: 6);
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/trending/csharp"] = HtmlPage(
                Article("acme/cs-a", today: "10 stars this week", total: "100", language: "C#"),
                Article("acme/shared-x", today: "20 stars this week", total: "200", language: "C#"),
                Article("acme/cs-b", today: "30 stars this week", total: "300", language: "C#")),
            ["/trending/cpp"] = HtmlPage(
                Article("acme/cpp-a", today: "11 stars this week", total: "110", language: "C++"),
                Article("acme/shared-x", today: "20 stars this week", total: "200", language: "C++"),
                Article("acme/cpp-b", today: "31 stars this week", total: "310", language: "C++")),
            ["/trending/python"] = HtmlPage(
                Article("acme/py-a", today: "12 stars this week", total: "120", language: "Python")),
            ["/trending"] = HtmlPage(
                Article("acme/all-a", today: "13 stars this week", total: "130", language: "Go"),
                Article("acme/shared-x", today: "20 stars this week", total: "200", language: "C#"),
                Article("acme/all-b", today: "33 stars this week", total: "330", language: "Rust")),
        };

        using var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal("?since=weekly", request.RequestUri!.Query);
            return HtmlResponse(pages[request.RequestUri.AbsolutePath]);
        });
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchBySourceAsync("GITHUB", _rulesDirectory);

        Assert.Equal(
            [
                "github:acme/cs-a",
                "github:acme/cpp-a",
                "github:acme/py-a",
                "github:acme/all-a",
                "github:acme/shared-x",
                "github:acme/cs-b",
            ],
            items.Select(item => item.Id));
        Assert.Equal(6, items.Count);
        Assert.Equal(4, handler.Requests.Count);
        var csA = Assert.Single(items, item => item.Id == "github:acme/cs-a");
        Assert.Equal("An example project.", csA.Summary);
        Assert.DoesNotContain("本周", csA.Summary);
        Assert.NotNull(csA.Attributes);
        Assert.Equal(4, csA.Attributes.Count);
        Assert.Equal("本周", csA.Attributes["periodLabel"]);
        Assert.Equal("10", csA.Attributes["periodStars"]);
        Assert.Equal("100", csA.Attributes["totalStars"]);
        Assert.Equal("C#", csA.Attributes["language"]);
        Assert.Equal(
            [
                "https://github.com/trending/cpp?since=weekly",
                "https://github.com/trending/csharp?since=weekly",
                "https://github.com/trending/python?since=weekly",
                "https://github.com/trending?since=weekly",
            ],
            handler.Requests.Select(uri => uri.ToString()).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("daily", "7,764 stars today", "今日", "7764")]
    [InlineData("weekly", "7,764 stars this week", "本周", "7764")]
    [InlineData("monthly", "32,184 stars this month", "本月", "32184")]
    public async Task FetchBySourceAsync_FormatsStarGainForConfiguredPeriod(
        string since,
        string starGainText,
        string expectedPeriodLabel,
        string expectedPeriodStars)
    {
        WriteRules(languages: ["csharp"], since: since);
        using var handler = new StubHttpMessageHandler(_ => HtmlResponse(
            Article("acme/period-star", today: starGainText, total: "100,000", language: "C#")));
        var service = new FeedService(new HttpClient(handler));

        var item = Assert.Single(await service.FetchBySourceAsync("github", _rulesDirectory));

        Assert.Equal("An example project.", item.Summary);
        Assert.NotNull(item.Attributes);
        Assert.Equal(4, item.Attributes.Count);
        Assert.Equal(expectedPeriodLabel, item.Attributes["periodLabel"]);
        Assert.Equal(expectedPeriodStars, item.Attributes["periodStars"]);
        Assert.Equal("100000", item.Attributes["totalStars"]);
        Assert.Equal("C#", item.Attributes["language"]);
        Assert.Contains($"since={since}", Assert.Single(handler.Requests).Query);
    }

    [Fact]
    public async Task FetchBySourceAsync_OmitsMissingGitHubAttributesAndKeepsSummaryEmpty()
    {
        WriteRules(languages: ["csharp"]);
        const string html = """
            <!DOCTYPE html><html><body>
            <article class="Box-row">
              <h2><a href="/acme/no-description">acme/no-description</a></h2>
              <a href="/acme/no-description/stargazers">1,234</a>
              <span class="d-inline-block float-sm-right">9 stars today</span>
            </article>
            </body></html>
            """;
        using var handler = new StubHttpMessageHandler(_ => HtmlResponse(html));
        var service = new FeedService(new HttpClient(handler));

        var item = Assert.Single(await service.FetchBySourceAsync("github", _rulesDirectory));

        Assert.Equal(string.Empty, item.Summary);
        Assert.NotNull(item.Attributes);
        Assert.Equal(3, item.Attributes.Count);
        Assert.Equal("今日", item.Attributes["periodLabel"]);
        Assert.Equal("9", item.Attributes["periodStars"]);
        Assert.Equal("1234", item.Attributes["totalStars"]);
        Assert.False(item.Attributes.ContainsKey("language"));
    }

    [Fact]
    public async Task FetchBySourceAsync_ReturnsEmptyForUnsupportedOrDisabledSourceWithoutHttp()
    {
        WriteRules(languages: ["csharp"], enabled: false);
        using var handler = new StubHttpMessageHandler(_ => HtmlResponse(string.Empty));
        var service = new FeedService(new HttpClient(handler));

        Assert.Empty(await service.FetchBySourceAsync("netease", _rulesDirectory));
        Assert.Empty(await service.FetchBySourceAsync("github", _rulesDirectory));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task FetchNextAsync_SkipsDisabledAndUnimplementedSteps()
    {
        WriteRules(
            languages: ["csharp"],
            steps:
            [
                new { id = "netease", enabled = true, config = "sources/netease.json" },
                new { id = "github", enabled = false, config = "sources/github.json" },
                new { id = "github", enabled = true, config = "sources/github.json" },
            ]);
        using var handler = new StubHttpMessageHandler(_ => HtmlResponse(
            Article("acme/only-github", today: "9 stars today", total: "90", language: "C#")));
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchNextAsync(_rulesDirectory);

        var item = Assert.Single(items);
        Assert.Equal("github:acme/only-github", item.Id);
        Assert.Equal("https://github.com/trending/csharp?since=daily", Assert.Single(handler.Requests).ToString());
    }

    [Fact]
    public async Task FetchNextAsync_ReturnsEmptyWhenGitHubStepIsDisabled()
    {
        WriteRules(languages: ["csharp"], stepEnabled: false);
        using var handler = new StubHttpMessageHandler(_ => HtmlResponse(string.Empty));
        var service = new FeedService(new HttpClient(handler));

        Assert.Empty(await service.FetchNextAsync(_rulesDirectory));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task FetchAsync_ReturnsSuccessfulLanguagesWhenAnotherLanguageFails()
    {
        WriteRules(languages: ["csharp", "cpp", "python", ""], maxItems: 10);
        using var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/trending/csharp" => HtmlResponse(Article("acme/cs-a")),
            "/trending/cpp" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            "/trending/python" => throw new HttpRequestException("模拟网络失败"),
            "/trending" => HtmlResponse(Article("acme/all-a")),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var service = new FeedService(new HttpClient(handler));

        var items = await service.FetchBySourceAsync("github", _rulesDirectory);

        Assert.Equal(["github:acme/cs-a", "github:acme/all-a"], items.Select(item => item.Id));
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task FetchAsync_UsesConfiguredTimeoutAndReturnsEmptyInsteadOfThrowing()
    {
        WriteRules(languages: ["csharp"], timeoutSeconds: 1);
        using var handler = new SlowHttpMessageHandler();
        var service = new FeedService(new HttpClient(handler));
        var stopwatch = Stopwatch.StartNew();

        var items = await service.FetchBySourceAsync("github", _rulesDirectory);

        stopwatch.Stop();
        Assert.Empty(items);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(8), $"请求应在超时后返回，实际耗时 {stopwatch.Elapsed}。");
    }

    [Fact]
    public async Task FetchNextAsync_CachesSuccessfulResultsPerServiceInstance()
    {
        WriteRules(languages: ["csharp"], cacheMinutes: 60, refreshMinutes: 360);
        var callCount = 0;
        using var handler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref callCount);
            return HtmlResponse(Article("acme/cached"));
        });

        var service = new FeedService(new HttpClient(handler));
        var first = await service.FetchNextAsync(_rulesDirectory);
        var second = await service.FetchNextAsync(_rulesDirectory);

        Assert.Equal("github:acme/cached", Assert.Single(first).Id);
        Assert.Equal("github:acme/cached", Assert.Single(second).Id);
        Assert.Equal(1, callCount);

        var anotherService = new FeedService(new HttpClient(handler));
        var third = await anotherService.FetchNextAsync(_rulesDirectory);
        Assert.Equal("github:acme/cached", Assert.Single(third).Id);
        Assert.Equal(2, callCount);
    }

    [Fact]
    public async Task FetchAsync_DoesNotCacheWhenCacheIsDisabled()
    {
        WriteRules(languages: ["csharp"], cacheMinutes: 0, refreshMinutes: 0);
        var callCount = 0;
        using var handler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref callCount);
            return HtmlResponse(Article("acme/not-cached"));
        });
        var service = new FeedService(new HttpClient(handler));

        await service.FetchNextAsync(_rulesDirectory);
        await service.FetchNextAsync(_rulesDirectory);

        Assert.Equal(2, callCount);
    }

    private void WriteRules(
        string[]? languages = null,
        string since = "daily",
        int maxItems = 10,
        bool enabled = true,
        int refreshMinutes = 0,
        bool stepEnabled = true,
        int timeoutSeconds = 5,
        int cacheMinutes = 60,
        object[]? steps = null)
    {
        File.WriteAllText(
            Path.Combine(_rulesDirectory, "sources", "github.json"),
            JsonSerializer.Serialize(new
            {
                source = "github",
                enabled,
                displayName = "GitHub 热门项目",
                refreshMinutes,
                since,
                languages = languages ?? ["csharp", "cpp", "python", ""],
                maxItems,
            }));

        steps ??=
        [
            new { id = "github", enabled = stepEnabled, config = "sources/github.json" },
        ];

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

    private static HttpResponseMessage HtmlResponse(string html)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(html, Encoding.UTF8, "text/html"),
        };
    }

    private static string HtmlPage(params string[] articles)
    {
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"></head><body>"
            + string.Concat(articles)
            + "</body></html>";
    }

    private static string Article(
        string repo,
        string today = "10 stars today",
        string total = "100",
        string language = "C#",
        string description = "An example project.")
    {
        return $"""
            <article class="Box-row">
              <h2 class="h3 lh-condensed"><a href="/{repo}"><span>{repo}</span></a></h2>
              <p class="col-9 color-fg-muted my-1 tmp-pr-4">{WebUtility.HtmlEncode(description)}</p>
              <div class="f6 color-fg-muted mt-2">
                <span itemprop="programmingLanguage">{WebUtility.HtmlEncode(language)}</span>
                <a href="/{repo}/stargazers">{total}</a>
                <a href="/{repo}/forks">10</a>
                <span class="d-inline-block float-sm-right">{today}</span>
              </div>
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

    private sealed class SlowHttpMessageHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
