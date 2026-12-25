using WhatNow.Feeds.Models;

namespace WhatNow.Feeds;

/// <summary>
/// 本地规则引擎对外暴露的统一接口。
/// </summary>
public interface IFeedService
{
    /// <summary>
    /// 按 rules/pipeline.json 的默认顺序获取一批新点子。
    /// </summary>
    Task<IReadOnlyList<IdeaItem>> FetchNextAsync(
        string rulesDirectory,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 指定单个数据源抓取（如 "github"、"steam"、"netease"、"bilibili"）。
    /// </summary>
    Task<IReadOnlyList<IdeaItem>> FetchBySourceAsync(
        string sourceId,
        string rulesDirectory,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 返回当前支持的全部数据源 ID。
    /// </summary>
    IReadOnlyList<string> GetSupportedSources();
}
