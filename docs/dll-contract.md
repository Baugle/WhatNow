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

## 5. 当前实现（GitHub Trending 已接入）

- `FeedService` 是读取 `rules/` 的真实实现；`MockFeedService` 只保留作离线演示，客户端默认已改用 `FeedService`。
- 当前仅实现 `github` 数据源：`GetSupportedSources()` 返回 `["github"]`。`pipeline.json` 中尚未实现的 Steam、网易云、B 站步骤会被安全跳过，对应 `FetchBySourceAsync` 返回空列表，不会影响 GitHub 的结果。
- GitHub 数据来自公开页面 `https://github.com/trending`（GitHub 没有 Trending 官方 API，因此用 HtmlAgilityPack 解析 HTML）。

### GitHub 返回字段约定

| 字段 | 当前取值 |
| --- | --- |
| `Id` | `github:owner/repo`，用于去重，大小写不敏感比较 |
| `Source` | `"github"` |
| `Title` | `owner/repo` |
| `Summary` | 所选周期新增星数、总星数、语言和项目简介的组合；`daily` 用“今日”、`weekly` 用“本周”、`monthly` 用“本月”，如 `今日 +1,295 星 · 总星 18,978 · Python · 项目简介` |
| `Url` | `https://github.com/owner/repo` |
| `ImageUrl` | `null`（Trending 列表页没有稳定的封面图字段） |
| `Tag` | `"热榜"` |
| `PublishedAt` | `null`（Trending 列表没有可靠的发布时间） |

### rules 配置如何生效

- `pipeline.json` 的 `steps`：按顺序处理已启用且已实现的步骤；`github.json` 的 `enabled: false` 也会让该源返回空。
- `github.json` 的 `since`：支持 `daily`、`weekly`、`monthly`，其他值回退到 `daily`；页面的 `stars today` / `stars this week` / `stars this month` 分别解析为 `今日` / `本周` / `本月` 新增星数。
- `github.json` 的 `languages`：每个语言取一页（空字符串表示全语言总榜），并发请求后按“各页第 1 名、各页第 2 名……”轮转合并，按 `Id` 去重，最后截断到 `maxItems`（缺省或小于等于 0 时按 10 条处理）。
- `execution.requestTimeoutSeconds`：单个页面的请求超时；某个语言失败或超时只会跳过该页，不会让整次调用抛异常。全部失败时返回空列表，客户端会显示异常状态。
- 缓存：`FeedService` 实例内缓存成功且非空的结果，有效期取 `execution.cacheMinutes` 与 `github.json` 的 `refreshMinutes` 中较小的正数；两者都不大于 0 时不缓存。当前客户端在内存里还会轮播这一批结果，重新获取由客户端下次重建池时触发。
- `execution.itemsPerTrigger` 暂不用于截断 `FetchNextAsync` 的返回列表：当前客户端需要一批结果自己轮播，若只返回一条会导致“换一个”一直重复同一条。
