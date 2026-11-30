---
name: Sparrow Dev
description: 修改 Sparrow 本体（C#/.NET/Avalonia Windows 桌面工具集）时使用：构建、跑受影响的测试、验证安装包、发版。Work on the Sparrow app itself — build, test, package, release.
---

# 改 Sparrow 本体

仓库根目录是 `Sparrow.slnx`。开工前先读根目录的 `AGENTS.md`——里面的红线
优先于这份说明。本文只说「怎么动手」。

## 先确认在改什么

| 改动 | 先读 |
|---|---|
| 宿主 / 子系统结构 | `docs/architecture.md` |
| 插件加载、ALC | `docs/plugin-model.md`、`docs/plugin-isolation.md` |
| 安装包 / 更新器 / 发版 | `docs/packaging.md` |
| 界面 | `docs/ui-spec.md` |
| 踩过的坑 | `docs/pitfalls.md` 及 `docs/pitfalls/` |

## 构建与测试

```powershell
dotnet build Sparrow.slnx                                   # 0 warning 是硬要求
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj --filter "FullyQualifiedName~关键词"
```

- **只跑受影响的测试**。全量约 1 分钟，发版前才跑。
- 修 bug 先写能复现的失败用例；测试名用中文、描述行为。
- 索引服务会锁住 `bin\Release\index-service`：构建不会因此失败（会跳过复制并提示），
  但要把新服务推过去得先 `Stop-Service SparrowIndexService`，构建后再 `Start-Service`。

## 不要碰用户环境

- 不要启动第二个 `Sparrow.App.exe`（`AppMutex=Sparrow.SingleInstance`）。
- 不要双击 `artifacts/installer/` 里的正式安装包——它会尝试关闭用户正在用的 Sparrow。
- 不要读写 `%LOCALAPPDATA%\Sparrow`、`%ProgramData%\Sparrow`。
- 验证安装器只用 `tools/verify-installer.ps1`：它用 `/DTestInstall` 把同一份
  `Sparrow.iss` 编到 `build/verify-installer/` 下，装、升、卸都在临时目录里。

## 脚本约定

- 含中文的 `.ps1` / `.iss` 必须带 UTF-8 BOM。
- PowerShell 5.1 会把 git / ISCC 的 stderr 当错误；判断成败看 `$LASTEXITCODE`
  或产物是否存在。调用 ISCC 用 `Start-Process -Wait -PassThru`。
- 别用 `Select-Object -First` 截断还在跑的原生命令——它会提前掐断管道并导致非 0 退出。

## 安装包

```powershell
.\build\pack.ps1 -Version 0.2.0 -SkipOcr      # 安装包 + update.json + SHA256SUMS.txt
.\build\inno.ps1 -Version 0.2.0 -Motion C     # 只编安装包（备选外观，产物带 -c）
```

向导素材是产物、不进仓库；缺了 `inno.ps1` 会自动生成，补不上就退回静态外观。

## 说「做完了」之前

1. 构建通过、跑过受影响的测试。
2. 界面改动看过真实渲染（不是只看编译）。
3. 安装相关改动跑过 `tools/verify-installer.ps1`。
4. 汇报时写清验证了什么、没验证什么。
