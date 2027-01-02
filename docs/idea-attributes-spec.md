# IdeaItem 结构化属性（Attributes）扩展规范（给 API 负责人）

## 1. 背景与目标

当前 GitHub Trending 返回的 `IdeaItem.Summary` 把「周期新增星数 / 总星数 / 编程语言 / 项目介绍」拼成了一整串文本。为了让客户端更准确地把这些**属性**渲染成**带颜色的独立标签**（语言按 GitHub 官方颜色着色，新增星数与总星按火爆程度分级着色），并让 `Summary` **只保留纯介绍内容**，我们需要给 `IdeaItem` 增加一个向后兼容的可选字段：`Attributes`。

> 客户端已做好兼容：新 DLL 上线前会自动回退解析旧 `Summary`；新 DLL 更新到 `WhatNow.Client/libs/` 后，客户端会自动优先读取 `Attributes`，**无需客户端再改代码**。

## 2. `IdeaItem` 契约变更

在 `WhatNow.Feeds/Models/IdeaItem.cs` 末尾新增一个带默认值 `null` 的可选参数（保持对现有构造调用 100% 兼容）：

```csharp
namespace WhatNow.Feeds.Models;

public sealed record IdeaItem(
    string Id,
    string Source,
    string Title,
    string Summary,                                        // 仅放纯介绍/描述文本
    string Url,
    string? ImageUrl = null,
    string? Tag = null,
    DateTimeOffset? PublishedAt = null,
    IReadOnlyDictionary<string, string>? Attributes = null // 新增：结构化属性键值对
);
```

### 设计约束
- **Key 约定**：统一使用 `camelCase`，便于未来序列化为 JSON 或扩展新数据源。
- **Value 约定**：
  - 数值型字段（如星数、折扣百分比）**请传纯数字字符串，不要加千分位逗号、不要加单位或文字**（例如 `"1295"` 而不是 `"+1,295 星"`），客户端会自行格式化并据此计算热度颜色。
  - 某个字段抓不到时，**直接不要写入该 Key**（不要传空字符串 `""` 或 `"N/A"`）。
- **`Summary` 约定**：只放纯粹的介绍文字。如果原页面确实没有简介，传 `""`（空字符串）即可，客户端会自动隐藏摘要区。

## 3. 各数据源推荐 Key 规范

### 3.1 GitHub Trending（`source = "github"`）— 本次需完成

| Key | 必填 | 示例值 | 说明 |
| --- | --- | --- | --- |
| `periodLabel` | 否 | `"今日"` / `"本周"` / `"本月"` | 对应 `since` 的周期中文标签（`daily`/`weekly`/`monthly`） |
| `periodStars` | 否 | `"1295"` | 当前周期新增星数（纯数字） |
| `totalStars` | 否 | `"18978"` | 项目总星数（纯数字） |
| `language` | 否 | `"Python"` / `"C#"` / `"C++"` | GitHub 页面显示的主语言名称（保留原大小写） |

**改造前后对比示例：**

改造前：
```json
{
  "id": "github:Thysrael/Horizon",
  "source": "github",
  "title": "Thysrael/Horizon",
  "summary": "今日 +1,295 星 · 总星 18,978 · Python · Your own AI-powered news radar",
  "url": "https://github.com/Thysrael/Horizon",
  "tag": "热榜"
}
```

改造后：
```json
{
  "id": "github:Thysrael/Horizon",
  "source": "github",
  "title": "Thysrael/Horizon",
  "summary": "Your own AI-powered news radar",
  "url": "https://github.com/Thysrael/Horizon",
  "tag": "热榜",
  "attributes": {
    "periodLabel": "今日",
    "periodStars": "1295",
    "totalStars": "18978",
    "language": "Python"
  }
}
```

### 3.2 其他数据源预留 Key（后续接入时参考）

- **Steam（`source = "steam"`）**：
  - `discountPercent`：折扣百分比纯数字（如 `"75"`，表示 `-75%`）
  - `finalPrice`：折后价带币种（如 `"¥39"`）
  - `originalPrice`：原价（如 `"¥156"`，可选）
- **网易云（`source = "netease"`）**：
  - `artist`：歌手名
  - `album`：专辑名（可选）
- **B 站（`source = "bilibili"`）**：
  - `episode`：更新话数（如 `"第 5 话"`）
  - `publishTime`：更新时间文本（可选）

## 4. 客户端颜色渲染规则（供参考）

- **编程语言（`language`）**：按 GitHub 官方 Linguist 配色渲染（例如 `C#` `#178600`、`C++` `#F34B7D`、`Python` `#3572A5`、`TypeScript` `#3178C6`、`JavaScript` `#F1E05A`、`Go` `#00ADD8`、`Rust` `#DEA584` 等）；未收录语言使用卡片默认标签色。
- **周期新增星数热度（`periodStars`）**：
  - `今日`：`<100` 蓝 / `100~499` 绿 / `500~1499` 橙 / `≥1500` 红
  - `本周`：`<500` 蓝 / `500~1999` 绿 / `2000~4999` 橙 / `≥5000` 红
  - `本月`：`<1500` 蓝 / `1500~4999` 绿 / `5000~14999` 橙 / `≥15000` 红
- **总星标量级（`totalStars`）**：`<1k` 灰蓝 / `1k+` 靛蓝 / `10k+` 琥珀金 / `≥50k` 玫红。
- **Steam 折扣（`discountPercent`）**：`<50%` 绿 / `50%~69%` 橙 / `≥70%` 红。

## 5. 开发与交付清单

1. 更新 `WhatNow.Feeds/Models/IdeaItem.cs`，追加 `IReadOnlyDictionary<string, string>? Attributes = null`。
2. 更新 `WhatNow.Feeds/Providers/GitHubTrendingProvider.cs`：
   - 将 `periodLabel`、`periodStars`、`totalStars`、`language` 写入 `Attributes` 字典（仅写入有值的字段）；
   - `Summary` 改为只放纯项目介绍（`description ?? string.Empty`）。
3. 同步更新 `WhatNow.Feeds.Tests/FeedServiceTests.cs` 断言（验证 `Attributes` 内容与纯 `Summary`）。
4. **不要修改 `WhatNow.Client/` 下的任何源代码文件**。
5. 重新编译 `WhatNow.Feeds.sln`（若当前 PR 冲突涉及 `WhatNow.Client/libs/WhatNow.Feeds.dll`，请在基于最新 `main` 合并后再统一构建交付）。
