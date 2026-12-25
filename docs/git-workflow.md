# 三人协作 Git 工作流

## 1. 基本原则

- **不要直接往 `main` 分支硬推大改动**：每人使用自己的功能分支，完成后通过 Pull Request (PR) 合并到 `main`。
- **各改各的目录**，尽量避免互相碰对方的文件：
  - 客户端开发者：`WhatNow.Client/`
  - API / 规则开发者：`WhatNow.Feeds/`、`rules/`
  - 美术：`assets/`
  - 共享文档：`docs/`（改动接口契约或素材规范时互相说一声）
- **不要提交编译缓存**：`bin/`、`obj/`、`.vs/`、`*.user` 等已写入 `.gitignore`，不要强制添加。

## 2. 分支命名建议

- 客户端：`feat/client-<功能>`（如 `feat/client-tray-icon`）
- 规则引擎：`feat/feeds-<功能>`（如 `feat/feeds-steam-deals`）
- 美术素材：`art/pet-<内容>`（如 `art/pet-idle-v1`）
- 修复问题：`fix/<简短描述>`

## 3. 提交信息格式

简短写清楚改了什么即可，推荐前缀：
- `feat:` 新增功能
- `fix:` 修复问题
- `art:` 更新桌宠图片/动画
- `docs:` 修改文档或契约
- `rules:` 调整 `rules/` 下的任务流或筛选规则

## 4. 常用步骤

- **美术同学**：使用 **GitHub Desktop**，把导出好的文件放入对应 `assets/pets/default/<状态>/` 文件夹，填写一句说明 → Commit → Push。
- **代码同学**：每次开工前先 `Pull` 最新 `main` 分支；需要更新 DLL 时，把编好的 `WhatNow.Feeds.dll`（及依赖）更新到 `WhatNow.Client/libs/` 后再提交。
