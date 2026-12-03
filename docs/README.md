# Sparrow 文档索引

按任务找文档，不要通读。每份文档只维护**现行**状态：改实现就原地改描述，
不要往末尾追加按日期的排障日记或一次性压测表（历史在 git 里）。

## 按任务

| 我要… | 读 |
|---|---|
| 搞清楚整体怎么搭的 | [architecture.md](architecture.md) |
| 加 / 改一个工具（插件） | [tool-development.md](tool-development.md) → [plugin-model.md](plugin-model.md) |
| 理解插件为什么隔离、ALC 怎么回收 | [plugin-model.md](plugin-model.md)、[plugin-isolation.md](plugin-isolation.md) |
| 改安装包、更新器、发版 | [packaging.md](packaging.md) |
| 发版前逐条打勾 | [release-checklist.md](release-checklist.md) |
| 写发行说明 | [release-notes/](release-notes/)，最新一份是 [1.0.2](release-notes/1.0.2.md) |
| 改界面前 | [ui-spec.md](ui-spec.md) |
| 改性能敏感路径、判断优化收益 | [performance.md](performance.md) |
| 避开已知的坑 | [pitfalls.md](pitfalls.md)（6 个专题） |
| 看某次改动验没验、怎么验的 | [validation/README.md](validation/README.md) |
| 看现在做到哪、下一步做什么 | [roadmap.md](roadmap.md)、[acceptance.md](acceptance.md)、[scope.md](scope.md) |
| 看某个工具的具体行为 | [tool-catalog.md](tool-catalog.md)、[plugin-inventory.md](plugin-inventory.md) |
| 截图与标注 | [capture.md](capture.md)、[capture-annotation.md](capture-annotation.md) |
| OCR 与文字层 | [ocr-text-layer.md](ocr-text-layer.md)、[ocr-engine-comparison.md](ocr-engine-comparison.md) |
| 本地模型 / AI | [ai-model.md](ai-model.md)、[local-models.md](local-models.md) |
| 上下文与记忆 | [context-model.md](context-model.md) |
| 和别的工具对齐行为 | [reference-parity.md](reference-parity.md) |

## 三棵树

- **现状**（现在是什么样）：`architecture.md`、`tool-catalog.md`、`ui-spec.md`、`plugin-model.md`
- **约束**（不能怎么做）：`pitfalls.md` + `pitfalls/`、`release-checklist.md`
- **证据**（做完后的验收记录，只读）：`validation/`，每个任务一个目录，四段格式见 [validation/README.md](validation/README.md)
  - 其中 [2026-11-26-performance-audit](validation/2026-11-26-performance-audit/README.md) 是一次性审计，不再更新

## 约定

- 新增专题放 `docs/pitfalls/<领域>.md` 或 `docs/architecture/<领域>.md`，
  路由表里加一行；不要继续往平铺目录里堆新文件。
- 验证记录放 `docs/validation/<日期>-<任务名>/README.md`，不要放进本目录。
- 用户能看见的行为变了，README 和对应的用户文档一起改。
