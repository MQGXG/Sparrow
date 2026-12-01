# 公式识别：从截图到 LaTeX

2026-12-01，Windows 11，Sparrow Debug 构建（.NET 10 / Avalonia 12.1.6）。

## 改之前

Sparrow 只能识别截图里的文字，没有公式识别。WinShun 的做法是
Pix2Text MFR 1.5 + MicroTeX 渲染，Sparrow 需要一套等价的链路。

## 改之后

```
截图选区 → Shift+F / 更多识别 → sparrow.ocr.formula
  → OCR worker --mode formula → Pix2Text 推理
  → FormulaTidy 规范化 → FormulaPayload → 公式窗口（CSharpMath 渲染）
```

模型按需下载（`sparrow.ocr.formulaModel`，三个文件共约 120 MB），
不进仓库、不进安装包。

### 识别的准确率与耗时（7 张合成图，matplotlib 渲染）

| 图 | 置信度 | 耗时 | 输出 |
|---|---|---|---|
| 分式 | 0.9999 | 1250 ms（含模型加载） | `\frac { a + b } { c - d }` |
| 高斯分布 | 0.9986 | 504 ms | 完整正确 |
| 积分（白底） | 0.9660 | 498 ms | 完整正确 |
| 积分（黑底白字） | 0.9660 | 424 ms | 完整正确（反色有效） |
| 勾股定理 | 0.9999 | 272 ms | `x ^ { 2 } + y ^ { 2 } = z ^ { 2 }` |
| 立方根 | 0.9281 | 305 ms | `\root 3 \of { x + 1 }` → 规范化 `\sqrt[3]{x+1}` |
| 求和 | 0.9818 | 363 ms | `\underset…\overset…` → 规范化 `\sum_{i=1}^{n}` |

模型加载 654 ms，只发生一次（worker 复用）。

### 渲染（CSharpMath，40 条公式实测）

| 类别 | 结果 |
|---|---|
| 分式、根号、上下标、积分、求和、矩阵、分段、`\text`、`\operatorname` | ✅ |
| 希腊字母、`\infty`、`\pm`、`\le`、`\to`、`\partial` | ✅ |
| `\root…\of`、`\underset/\overset`、`\dfrac`、`\boxed`、`\mathop` | ❌ 需要规范化 |
| 命令后紧跟 `=`（`\beta=`） | ❌ 解析器问题，补空格即可 |

规范化的 6 条规则在 `plugins/sparrow.plugin.ocr/FormulaTidy.cs`，
21 条测试覆盖每条规则、嵌套、幂等和不误伤标准写法。

### 模型下载

真实网络跑通：49.7 秒下载 120 MB，三个文件大小与 SHA-256 全部匹配，
重复安装 1 ms 直接返回。

## 怎么测的

- 合成图：`matplotlib` 渲染 7 个公式（白底/黑底各一），脚本在临时目录，未入库
- 推理：Python 探针与 C# 探针结果一致；正式链路走 worker 的 stdin/stdout 协议
- 渲染：Avalonia headless + CSharpMath，逐条检查 `ErrorMessage`
- 下载：临时探针用 `HttpClient` 包 `IHttpClientAccess`，走真实 hf-mirror

## 没验证什么

- **真实截图**（带背景、边框、抗锯齿、深色主题）
- **手写公式**、多行公式、公式与文字混排
- **大样本准确率**：WinShun 报的是 480 张里 405 张完全正确（84%），
  我们只测了 7 张合成图
- **设置页的模型管理入口**：目前只能从工具台运行下载工具
- **断网 / 取消下载时的界面提示**
