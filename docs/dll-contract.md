# WhatNow.Feeds DLL 接口契约

`WhatNow.Feeds` 是一个独立的 C# 类库项目，编译生成 `WhatNow.Feeds.dll` 供 WPF 客户端（`WhatNow.Client`）直接引用调用。

## 1. 环境与约定

- **语言**：C#
- **目标框架**：与 `WhatNow.Client` 保持一致（建议均使用同一个 .NET 版本，如 `net10.0` 或 `net8.0`）。
- **命名空间**：`WhatNow.Feeds`
- **异步要求**：涉及网络请求的方法统一使用 `async Task<...>` 并支持 `CancellationToken`。
- **异常约定**：单个数据源抓取失败时不要让整个调用崩溃，建议记录原因并返回空列表或在结果对象里标记状态。

## 2. 统一返回模型 `IdeaItem`

无论数据来自 GitHub、Steam、网易云还是 B 站，统一封装为以下结构返回给客户端展示：

```csharp
namespace WhatNow.Feeds.Models;

public sealed record IdeaItem(
    string Id,                 // 唯一标识（用于客户端去重，例如 "github:owner/repo"）
    string Source,             // 来源标识："github" | "steam" | "netease" | "bilibili"
    string Title,              // 标题（项目名 / 游戏名 / 歌名 / 番剧名）
    string Summary,            // 一句话简介或核心亮点（如折扣、星标、更新集数）
    string Url,                // 用户点击卡片后用浏览器打开的链接
    string? ImageUrl = null,   // 封面图 URL（可为 null）
    string? Tag = null,        // 标签（如 "热榜"、"史低"、"新歌"、"新番"）
    DateTimeOffset? PublishedAt = null
);
```

## 3. 建议暴露的服务接口 `IFeedService`

```csharp
namespace WhatNow.Feeds;

public interface IFeedService
{
    /// <summary>
    /// 按 rules/pipeline.json 的默认顺序获取一批新点子
    /// </summary>
    Task<IReadOnlyList<IdeaItem>> FetchNextAsync(
        string rulesDirectory,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 指定单个数据源抓取（如 "github"、"steam"、"netease"、"bilibili"）
    /// </summary>
    Task<IReadOnlyList<IdeaItem>> FetchBySourceAsync(
        string sourceId,
        string rulesDirectory,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 返回当前支持的全部数据源 ID
    /// </summary>
    IReadOnlyList<string> GetSupportedSources();
}
```

## 4. DLL 交付方式

1. `WhatNow.Feeds` 在 **Release**（或联调期 Debug）模式下编译。
2. 将输出目录中的 `WhatNow.Feeds.dll`（以及它依赖的任何**非系统自带**的第三方 NuGet DLL）复制到 `WhatNow.Client/libs/`。
3. 如果只改了 `rules/*.json` 里的筛选条件，**不需要重新编译 DLL**。
4. 如需变更 `IdeaItem` 字段或接口签名，请先在本文件中更新并通知客户端开发者。
