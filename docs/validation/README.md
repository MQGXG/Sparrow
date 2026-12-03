# 验证证据

改动做完、准备说「好了」之前，把**怎么验证的**留在这一目录。

和 `docs/plans/` 的分工：plans 是动手前的设计，这里是动手后的结果。
两者都不写过程日记，过程在 git 和提交信息里。

## 什么时候写

- 改了用户能看见、且能用数字描述的行为（准确率、耗时、内存、体积、通过数）
- 改了并发、生命周期、资源释放、异常路径这类单元测试覆盖不到的地方
- 修了有明确复现步骤的 bug

纯文案、纯样式微调、纯注释改动不用写。

## 目录与命名

```
docs/validation/<YYYY-MM-DD>-<任务名>/
├── README.md          # 必填，四段格式
├── corpus.py          # 可选：打分 / 取样脚本
├── before.png         # 可选：证据图，文件名直白
└── after.png
```

日期填**完成验证**的那天。同一功能后续再验一次就新开一个目录，
不要回填旧目录；旧目录在顶部标一行「已被 `<新目录>` 取代」。

## 四段格式

`README.md` 固定按这四段写，顺序不变：

1. **改之前**：问题是什么，有没有基线数字。没有基线就直说「没有基线」，
   不要用「优化前性能较差」这种无法复查的描述。
2. **改之后**：数字与结论。多组对比用表格，一列一组。
3. **怎么测的**：命令、脚本、环境（系统版本、分辨率、模型版本、样本量）。
   标准是别人照着能复现。
4. **没验证什么**：明确列出。**这一段最重要**——不写就等于声称全验过了。

可复制的空模板：

```markdown
# <任务名>

2026-11-26，Windows 11 Pro 26200，<构建/版本号>。

## 改之前

## 改之后

## 怎么测的

## 没验证什么
```

## 约束

- 数字必须是真跑出来的。估算的明确标「估算」，并写清估算依据。
- 结论只写当前有效的；过期结论新开目录，不原地堆日期。
- 不写「待办」「以后优化」清单——那是 `docs/roadmap.md` 的事。

## 范例

- [2026-11-26-performance-audit](2026-11-26-performance-audit/README.md)：
  静态审查 + 修复记录，含每条问题的量化代价、复测脚本、仍待真机复测的项。
- [2026-11-30-idle-memory-trim](2026-11-30-idle-memory-trim/README.md)：
  托盘空闲工作集 134 MB → 16 MB 的实测表、日志证据与未验证项。
  （已被 2026-12-03 一轮取代其裁剪条件。）
- [2026-12-03-idle-trim-memory-pressure](2026-12-03-idle-trim-memory-pressure/README.md)：
  移除「系统内存 ≥70% 不裁」的条件，473 MB 静置 → 19–21 MB，含 87% 负载下的日志证据。
- [2026-12-03-plugin-network-capability](2026-12-03-plugin-network-capability/README.md)：
  补上宿主的 `IHttpClientAccess`，公式识别模型从「永远不可用」变成可下载，含地址与 SHA-256 核对。
- [2026-12-03-presenter-toolbar-lifecycle](2026-12-03-presenter-toolbar-lifecycle/README.md)：
  演示工具栏关闭残留、重开后点不动、窗口泄漏三个叠在一起的生命周期问题。
- [2026-12-03-formula-copy-formats](2026-12-03-formula-copy-formats/README.md)：
  公式复制格式抽成共享规则，Word 粘贴的 5 组 COM 实测与回退提示。
- [2026-12-03-background-cost](2026-12-03-background-cost/README.md)：
  空闲裁剪间隔、OCR 保活、录制节拍的改动与 3 秒录制自检结果，明确标注没有前后对比基线。
- [2026-12-01-formula-recognition](2026-12-01-formula-recognition/README.md)：
  新功能的识别率、耗时、渲染支持矩阵，以及明确列出的未验证项。
- [2026-12-01-presenter-whiteboard](2026-12-01-presenter-whiteboard/README.md)：
  白板窗口状态机的 7 个用例，以及点击穿透 / 多屏等未验证项。
- [2026-12-01-smart-redact](2026-12-01-smart-redact/README.md)：
  敏感信息规则的 13 个正负例，以及真实 OCR 漏检率等未验证项。
