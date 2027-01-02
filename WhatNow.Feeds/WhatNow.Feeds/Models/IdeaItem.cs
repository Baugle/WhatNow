namespace WhatNow.Feeds.Models;

/// <summary>
/// 统一的新点子数据模型。无论数据来自 GitHub、Steam、网易云还是 B 站，都封装为此结构返回。
/// </summary>
public sealed record IdeaItem(
    string Id,
    string Source,
    string Title,
    string Summary,
    string Url,
    string? ImageUrl = null,
    string? Tag = null,
    DateTimeOffset? PublishedAt = null,
    IReadOnlyDictionary<string, string>? Attributes = null
);
