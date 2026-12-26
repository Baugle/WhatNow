using WhatNow.Feeds.Models;

namespace WhatNow.Feeds;

/// <summary>
/// 最小可运行的占位实现，方便客户端先行联调。
/// API 负责人后续可直接替换为真实抓取逻辑，或按数据源拆分为多个 Provider。
/// </summary>
public sealed class MockFeedService : IFeedService
{
    private static readonly string[] SupportedSources = ["github", "steam", "netease", "bilibili"];

    private static readonly IdeaItem[] SampleItems =
    [
        new(
            Id: "github:sample-awesome-tool",
            Source: "github",
            Title: "GitHub 今日热门（示例）",
            Summary: "API 负责人接好真实规则后，这里会显示最新的高星开源项目与链接。",
            Url: string.Empty,
            Tag: "热榜",
            PublishedAt: DateTimeOffset.Now),
        new(
            Id: "steam:sample-discount",
            Source: "steam",
            Title: "Steam 近期特惠（示例）",
            Summary: "根据 rules/sources/steam.json 中的最低折扣阈值筛选近期打折游戏。",
            Url: string.Empty,
            Tag: "折扣",
            PublishedAt: DateTimeOffset.Now),
        new(
            Id: "netease:sample-new-song",
            Source: "netease",
            Title: "网易云新歌动态（示例）",
            Summary: "在 rules/sources/netease.json 填入关注的歌手后，这里会推送新歌提醒。",
            Url: string.Empty,
            Tag: "新歌",
            PublishedAt: DateTimeOffset.Now),
        new(
            Id: "bilibili:sample-bangumi",
            Source: "bilibili",
            Title: "B 站新番更新（示例）",
            Summary: "根据 rules/sources/bilibili.json 的追番名单提醒今日新更新。",
            Url: string.Empty,
            Tag: "新番",
            PublishedAt: DateTimeOffset.Now)
    ];

    /// <inheritdoc />
    public IReadOnlyList<string> GetSupportedSources() => SupportedSources;

    /// <inheritdoc />
    public async Task<IReadOnlyList<IdeaItem>> FetchNextAsync(
        string rulesDirectory,
        CancellationToken cancellationToken = default)
    {
        // 模拟短暂的异步请求耗时，方便客户端看到 thinking 动画状态
        await Task.Delay(500, cancellationToken).ConfigureAwait(false);
        return SampleItems;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IdeaItem>> FetchBySourceAsync(
        string sourceId,
        string rulesDirectory,
        CancellationToken cancellationToken = default)
    {
        await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        return SampleItems
            .Where(x => string.Equals(x.Source, sourceId, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }
}
