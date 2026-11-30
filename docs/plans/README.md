# 计划与设计归档

本目录保存按日期命名的设计稿与实现计划，作为决策记录使用：
说明「当时为什么这么做」，不是当前行为的唯一说明。当前行为以 `docs/` 下的主题文档和代码为准。

## 命名约定

- 设计：`YYYY-MM-DD-<主题>-design.md`
- 实现计划：`YYYY-MM-DD-<主题>.md`
- 设计与实现成对时，共用日期与主题。

## 归档策略

- 计划落地后**原地保留**，作为决策证据；只在文末补充结论或偏差，不改写原始决策。
- 新增计划必须先在本索引登记。
- 一个版本收尾后，可将整批已完成计划移动到 `archive/`；移动前先更新所有引用。
- 长期主题文档（架构、工具目录、UI 规范等）放 `docs/` 根，不放进本目录。

## 索引

| 日期 | 文档 | 类型 |
|---|---|---|
| 2026-11-17 | [工具墙布局节奏 + 导航修复 · 设计](2026-11-17-workspace-wall-rhythm-design.md) | 设计 |
| 2026-11-17 | [工具墙布局节奏与导航修复 · 实现计划](2026-11-17-workspace-wall-rhythm.md) | 实现计划 |
| 2026-11-18 | [截图 OCR：先冻结再识别 + 识别框开关](2026-11-18-capture-freeze-ocr-boxes-design.md) | 设计 |
| 2026-11-18 | [截图悬停选区（窗口级 + 控件级）](2026-11-18-capture-hover-window-design.md) | 设计 |
| 2026-11-18 | [剪贴板交付能力：拖出文件 + 顺序粘贴](2026-11-18-clipboard-delivery-design.md) | 设计 |
| 2026-11-18 | [剪贴板记录范围与保留策略](2026-11-18-clipboard-exclusion-retention-design.md) | 设计 |
| 2026-11-18 | [剪贴板历史升级为工作区页](2026-11-18-clipboard-history-page-design.md) | 设计 |
| 2026-11-18 | [剪贴板管理增强：来源、时间分叠、撤销删除](2026-11-18-clipboard-organization-design.md) | 设计 |
| 2026-11-18 | [剪贴板历史迁移到 SQLite](2026-11-18-clipboard-sqlite-design.md) | 设计 |
| 2026-11-18 | [图片集输入 + OCR 单工具合并](2026-11-18-ocr-image-set-design.md) | 设计 |
| 2026-11-18 | [图片集输入 + OCR 单工具合并 · 实现计划](2026-11-18-ocr-image-set.md) | 实现计划 |
| 2026-11-19 | [浅色皮肤 / 多主题设计](2026-11-19-light-theme-design.md) | 设计 |
| 2026-11-22 | [截图标注工具与工具条自定义 · 实现方案](2026-11-22-capture-tools-plan.md) | 实现计划 |
| 2026-11-23 | [元素级智能选区：对齐 Snow Shot](2026-11-23-capture-element-selection-alignment-design.md) | 设计 |
| 2026-11-24 | [Sparrow 作为 Agent 能力端点（方向设计）](2026-11-24-agent-capability-endpoint-design.md) | 方向设计 |
| 2026-11-28 | [工具形态、托盘入口与插件界面 · 设计](2026-11-28-tool-surface-tray-and-plugin-ui-design.md) | 设计 |
