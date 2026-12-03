# 公式复制格式：Word / Markdown / LaTeX 的真实表现

2026-12-03，Windows 11 专业工作站版 10.0.28000，Microsoft Office 16（Word），
Release 构建；剪贴板由 Win32 直接写入，粘贴用 Word COM 自动化验证。

## 改之前

公式结果有两个入口，行为不一致：

- 截图里的 `FormulaWindow`：有 LaTeX / Markdown / Word(MathML) 三选一；
- 工具台「公式识别」：只把 LaTeX 塞进 `ResultText`，复制出来永远是原始 LaTeX。

并且 MathML 转换失败时是**静默回退**：

```csharp
"word" => FormulaMathML.Convert(latex) ?? latex,
```

按钮写着「复制 Word」，粘到 Word 却是文本，用户没有任何提示。

## 改之后

格式规则抽到 `FormulaCopyFormatter`（`Services/FormulaCopyFormatter.cs`），
截图窗口与工具台结果区共用；Word 模式转换失败时返回 `FellBack = true`，
两边都会显示「这条公式含 Word 模式不支持的写法，已改为复制 LaTeX」。

Word 实测（判定标准：文档里 `OMaths.Count` 的增量）

| 剪贴板内容 | Word 粘贴结果 | 公式数 |
|---|---|---:|
| 纯文本 `E = mc^2` | 纯文本 | 0 → 0 |
| MathML 纯文本（上下标） | 可编辑公式 | 0 → 1 |
| MathML 纯文本（分式 + 根号，即 `FormulaMathML` 的输出形状） | 可编辑公式 | 0 → 1 |
| MathML + HTML Format | 可编辑公式 | 1 → 2 |
| HTML 上标（对照） | 普通文本 `E = mc2` | 2 → 2 |

结论：**「复制 Word」在当前实现下真的能生成 Word 公式**——虽然剪贴板里只有
`CF_UNICODETEXT`，Word 会自己识别 `<math>` 文本并转成 OMML。HTML 通道不是必需。

## 怎么测的

1. Word COM：`Word.Application`（不可见）→ `Documents.Add()` → 用 Win32
   `SetClipboardData` 分别写入纯文本 / MathML / CF_HTML → `Range.Paste()` →
   比较 `doc.OMaths.Count`，并读粘贴后的文本。
2. 单元测试：
   - `FormulaCopyFormatterTests`：5 条（LaTeX 原样、Markdown 包裹、Word 出 MathML、
     矩阵回退并标记、选项顺序）；
   - `FormulaWindowTests`：3 条（选项来自共享规则、回退时有可见提示、支持时无提示）；
   - `WorkspaceViewModelTests`：3 条（公式结果按选中格式复制、回退 + 提示、非公式结果不显示格式）。

## 没验证什么

- 只在 Word 2016（Office16）上测过；WPS、PowerPoint、Notion 的实际粘贴效果没有逐项验证。
- 公式窗口与工具台结果区的**真实渲染**只做了 headless 控件断言（选项数、按钮文案、
  提示可见性），没有肉眼确认排版；下拉框加宽到 132 px 后是否与「复制」按钮挤在一起
  需要真机看一眼。
- MathML 覆盖范围没有扩充：矩阵、`aligned`、多行等结构仍然回退 LaTeX（现在只是会提示）。
- 没有测超长公式在 `ResultNotice` 里的换行表现。
