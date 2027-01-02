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
    string Summary,            // 仅放纯介绍/描述文本；没有介绍时为空字符串
    string Url,                // 用户点击卡片后用浏览器打开的链接
    string? ImageUrl = null,   // 封面图 URL（可为 null）
    string? Tag = null,        // 标签（如 "热榜"、"史低"、"新歌"、"新番"）
    DateTimeOffset? PublishedAt = null,
    IReadOnlyDictionary<string, string>? Attributes = null // 可选的结构化属性
);
```

`Attributes` 是向后兼容的可选字段，完整规范见 [idea-attributes-spec.md](idea-attributes-spec.md)。约定：Key 使用 camelCase；数值型字段传纯数字字符串，不加千分位逗号、单位或文字；某个字段抓不到时直接省略该 Key，不传空字符串或 `"N/A"`。`Summary` 只放纯介绍文字，没有介绍时传 `""`。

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

## 5. 当前实现（GitHub Trending 与 Steam 折扣已接入）

- `FeedService` 是读取 `rules/` 的真实实现；`MockFeedService` 只保留作离线演示，客户端默认已改用 `FeedService`。
- 当前已实现 `github` 与 `steam` 数据源：`GetSupportedSources()` 返回 `["github", "steam"]`。`pipeline.json` 中尚未实现的网易云、B 站步骤会被安全跳过，对应 `FetchBySourceAsync` 返回空列表，不会影响已实现数据源的结果。
- GitHub 数据来自公开页面 `https://github.com/trending`（GitHub 没有 Trending 官方 API，因此用 HtmlAgilityPack 解析 HTML）。
- Steam 数据来自商店搜索的折扣结果 `https://store.steampowered.com/search/results/`（`specials=1&infinite=1` 返回带 `results_html` 的 JSON，再用 HtmlAgilityPack 解析折扣条目）。

### GitHub 返回字段约定

| 字段 | 当前取值 |
| --- | --- |
| `Id` | `github:owner/repo`，用于去重，大小写不敏感比较 |
| `Source` | `"github"` |
| `Title` | `owner/repo` |
| `Summary` | 仅项目介绍原文，例如 `Your own AI-powered news radar`；没有介绍时为空字符串 |
| `Url` | `https://github.com/owner/repo` |
| `ImageUrl` | `null`（Trending 列表页没有稳定的封面图字段） |
| `Tag` | `"热榜"` |
| `PublishedAt` | `null`（Trending 列表没有可靠的发布时间） |
| `Attributes` | `periodLabel`（`今日` / `本周` / `本月`）、`periodStars`（纯数字，如 `"1295"`）、`totalStars`（`"18978"`）、`language`（`"Python"`）；抓不到的字段不写入 |

### Steam 返回字段约定

| 字段 | 当前取值 |
| --- | --- |
| `Id` | `steam:<appid>`，用于去重 |
| `Source` | `"steam"` |
| `Title` | Steam 商店的折扣游戏标题（`region: CN` 时通过中文页读取） |
| `Summary` | 空字符串（Steam 搜索结果当前没有可直接展示的纯文字简介） |
| `Url` | `https://store.steampowered.com/app/<appid>/` |
| `ImageUrl` | 商店搜索结果里的封面图 URL；没有时可为 `null` |
| `Tag` | `"折扣"`（未核验史低，不标“史低”） |
| `PublishedAt` | `null`（Steam 搜索结果没有可靠的发布时间） |
| `Attributes` | `discountPercent`（纯数字，如 `"60"`）、`finalPrice`（带币种，如 `"¥99.20"`）、`originalPrice`（带币种，如 `"¥248.00"`，缺失则省略）；抓不到的字段不写入 |

### rules 配置如何生效

- `pipeline.json` 的 `steps`：按顺序处理已启用且已实现的步骤，`FetchNextAsync` 按该顺序返回各源结果的合集；`github.json` 或 `steam.json` 的 `enabled: false` 也会让该源返回空。
- `github.json` 的 `since`：支持 `daily`、`weekly`、`monthly`，其他值回退到 `daily`；页面的 `stars today` / `stars this week` / `stars this month` 分别解析为 `今日` / `本周` / `本月` 新增星数。
- `github.json` 的 `languages`：每个语言取一页（空字符串表示全语言总榜），并发请求后按“各页第 1 名、各页第 2 名……”轮转合并，按 `Id` 去重，最后截断到 `maxItems`（缺省或小于等于 0 时按 10 条处理）。
- `steam.json` 的 `region`：作为 `cc` 参数（如 `CN`）传给 Steam 商店查询，同时以 `l=schinese` 获取中文标题和人民币价格。
- `steam.json` 的 `minDiscountPercent`：只保留折扣百分比大于等于该值的条目（`30` 表示含 30%）；`maxItems` 缺省或小于等于 0 时按 10 条处理。
- Steam 查询商店搜索折扣结果的前 100 条（`count=100&specials=1`），按 Steam 原始顺序过滤、按 `steam:<appid>` 去重，再截断到 `maxItems`。
- `execution.requestTimeoutSeconds`：单个 HTTP 请求的超时；GitHub 某个语言页失败只跳过该页，Steam 请求失败则返回空，不会让整次调用抛异常。全部失败时返回空列表，客户端会显示异常状态。
- 缓存：`FeedService` 实例内缓存成功且非空的结果，有效期取 `execution.cacheMinutes` 与对应源 `refreshMinutes` 中较小的正数；两者都不大于 0 时不缓存。当前客户端在内存里还会轮播这一批结果，重新获取由客户端下次重建池时触发。
- `execution.itemsPerTrigger` 暂不用于截断 `FetchNextAsync` 的返回列表：当前客户端需要一批结果自己轮播，若只返回一条会导致“换一个”一直重复同一条。
