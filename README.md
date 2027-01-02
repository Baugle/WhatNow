# WhatNow

Do you often find yourself staring blankly at your computer, not sure what to do? Use WhatNow to add a little more fun to your life!

一个轻量级 Windows 桌面宠物：在你点击它，或检测到键鼠长时间无操作/停留于同一页面时，按固定规则流推送新鲜点子（GitHub 热门项目、Steam 折扣游戏、网易云歌手新歌、B 站新番等）。不依赖 AI，纯本地规则驱动。

## 目录结构

```text
WhatNow/
├── WhatNow.Client/          # 【客户端】WPF 桌面端独立解决方案
│   ├── libs/                # 存放 WhatNow.Feeds.dll（及第三方依赖 DLL）
│   └── ...                  # VS 2026 创建 WPF 项目放在此目录
│
├── WhatNow.Feeds/           # 【API / 规则引擎】C# 类库独立解决方案（输出 DLL）
│   └── ...                  # VS 2026 创建 Class Library 项目放在此目录
│
├── assets/                  # 【美术】桌宠素材（支持 GIF 与 PNG 序列帧双模式）
│   └── pets/
│       └── default/
│           ├── pet.json     # 状态与动画模式清单
│           ├── idle/        # 待机
│           ├── click/       # 点击反馈
│           ├── thinking/    # 加载/检索中
│           ├── notify/      # 发现新点子
│           └── sleep/       # 休眠/发呆
│
├── rules/                   # 【运行时规则】任务流与各数据源筛选配置（免重编译）
│   ├── pipeline.json        # 触发时机、冷却时间、任务流顺序
│   └── sources/
│       ├── github.json
│       ├── steam.json
│       ├── netease.json
│       └── bilibili.json
│
├── docs/                    # 【协作文档】
│   ├── dll-contract.md      # C# DLL 接口契约与统一数据模型
│   ├── asset-spec.md        # 美术导出与命名规范
│   └── git-workflow.md      # 三人协作 Git 流程
│
├── .gitignore
└── README.md
```

## 三人分工

| 角色 | 负责目录 | 工具 |
| --- | --- | --- |
| 客户端开发 | `WhatNow.Client/` | Visual Studio 2026 Community（.NET 桌面开发） |
| API / 规则开发 | `WhatNow.Feeds/`、`rules/` | Visual Studio 2026 Community（.NET 桌面开发） |
| 美术设计 | `assets/` | GitHub Desktop + 绘图/动画工具 |

## 快速开始

1. 先阅读 `docs/` 下的三份规范文档。
2. 客户端与规则引擎各自在 `WhatNow.Client/`、`WhatNow.Feeds/` 下创建独立的 VS 2026 解决方案，目标框架保持一致。
3. 规则引擎编译后，将 `WhatNow.Feeds.dll`（及所需依赖 DLL）放入 `WhatNow.Client/libs/`，客户端添加引用即可调用。

## 当前进度

- 数据源：`github`（GitHub Trending 真实抓取）与 `steam`（Steam 商店折扣）已接入；网易云、B 站规则已预留，但还没有真实实现。
- 真实实现入口是 `WhatNow.Feeds.FeedService`，客户端已使用它；`MockFeedService` 仅用于离线演示。
- GitHub 与 Steam 都通过 `IdeaItem.Attributes` 返回结构化属性（如星数、语言、折扣、价格），`Summary` 只保留纯介绍文字；字段约定见 `docs/idea-attributes-spec.md`。
- 构建 `WhatNow.Feeds` 时会自动把 `WhatNow.Feeds.dll` 及 NuGet 运行时依赖（当前为 `HtmlAgilityPack.dll`）复制到 `WhatNow.Client/libs/`。GitHub 与 Steam 的返回字段、规则生效方式和缓存约定见 `docs/dll-contract.md` 第 5 节。
- 规则引擎测试位于 `WhatNow.Feeds/WhatNow.Feeds.Tests/`，在 `WhatNow.Feeds` 目录运行 `dotnet test WhatNow.Feeds.sln` 即可。
