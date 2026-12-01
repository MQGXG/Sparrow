# 智能打码

2026-12-01，Windows 11 专业工作站版 10.0.28000，
Debug 构建（.NET 10.0.402 / Avalonia 12.1.6）。

## 改之前

截图只能手动框选马赛克或模糊，用户得自己找出手机号、身份证号、密钥再一块块涂。
没有自动识别，也没有关于「哪些内容算敏感」的统一规则。

新功能，没有检出率或误检率基线。

## 改之后

截图识别出文字后，点「智能打码」，`SensitiveTextRules` 逐行匹配，
命中的行整行加 `MosaicAnnotation`；状态栏显示「已打码 N 处」，
没有命中时提示「没有发现需要打码的敏感信息」。

规则（`src/Sparrow.App/Services/SensitiveTextRules.cs`）：

| 类型 | 判定方式 |
|---|---|
| 手机号 | 11 位，`13x`–`19x`，允许 `+86` 与空格/短横线 |
| 身份证 | 18 位加权校验位；15 位老格式 |
| 银行卡 | 13–19 位数字，**Luhn 校验通过** |
| 邮箱 | 常规 `local@domain.tld` |
| IP | 四段 0–255 的 IPv4 |
| API 密钥 | `sk-` / `ghp_` / `glpat-` / `xox*` 等前缀 + 16 位以上 |
| 私钥 | `-----BEGIN … PRIVATE KEY-----` |
| 口令赋值 | `password / pwd / secret / token / 密码 / 口令` + `:` 或 `=` + 4 位以上 |

同类命中按位置排序后合并重叠区间，同一段不会画两次。
身份证校验位、银行卡 Luhn、IPv4 范围三道校验是「宁严勿松」的落点：
宁可漏掉一个可疑数字，也不把订单号、时间戳、版本号糊掉。

`SensitiveTextRulesTests` 13 个用例全部通过（13 passed / 0 failed / 0 skipped）：

- 6 个正例：手机号、身份证、银行卡、邮箱、IP、API 密钥各命中一次；
- 4 个负例：Luhn 不通过的 16 位订单号、价格、`2026-12-01 14:32:10`、`1.2.3.4.5`；
- 身份证末位写错时不命中；
- 「口令」与「密钥」重叠时合并成一段；
- 空串 / `null` / 纯空白返回空。

## 怎么测的

```powershell
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj -c Debug `
  --filter "FullyQualifiedName~SensitiveTextRulesTests"
```

- 纯函数测试，不依赖窗口或 OCR；
- 输入是手工构造的字符串，边界值写在 `[InlineData]` 里；
- 用例源码：`tests/Sparrow.Tests/Capture/SensitiveTextRulesTests.cs`。

## 没验证什么

- **真实 OCR 文本上的漏检率 / 误检率**：没有样本集，只测了构造字符串。
  OCR 可能把 `0` 识别成 `O`、把空格识别丢，规则会因此漏检。
- **UI 路径**：`OnSmartRedactClick`（点击 → 生成马赛克 → 重绘 → 状态文字）
  没有自动化测试，只测了规则函数本身。
- **跨行敏感信息**：换行的银行卡号、姓名与身份证分行的情况没有覆盖。
- **未支持的类型**：中文姓名、地址、车牌、护照号等不在规则内。
- **打码是否可逆**：没有验证马赛克/模糊能否被 OCR 或超分辨率还原。
- **性能**：每行 9 条正则的匹配耗时没有测；大段文字（数千行）的表现未知。
