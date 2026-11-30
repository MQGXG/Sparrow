# 构建、测试与脚本

## 构建

- **0 warning 是硬要求**（`TreatWarningsAsErrors` 已开）。警告不是「以后再说」，
  它会直接让 CI 变红。
- SDK 由 `global.json` 锁定（10.0.103）；换 SDK 前先确认 Avalonia / SkiaSharp 的
  版本约束（见 `release-checklist.md` 的「版本钉死」）。
- **索引服务会锁住 `bin\Release\index-service`**：开发机上它就是从构建输出跑起来的，
  后台服务进程占着那几个 dll。`CopyIndexServiceOutput` 现在会先探测占用：
  被占用就跳过复制并打印一条提示，**构建照常成功**（服务跑的还是上一份）。

  要真的把新服务推到 `index-service`：

  ```powershell
  Stop-Service SparrowIndexService
  dotnet build Sparrow.slnx -c Release
  Start-Service SparrowIndexService
  ```

## 测试

- 一个主题一个测试文件，放在 `tests/Sparrow.Tests/<领域>/`；测试名用中文，
  写「行为」而不是「实现」（`清单_拒绝越界路径` 而不是 `TestParse3`）。
- **只跑受影响的测试**：

  ```powershell
  dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj --filter "FullyQualifiedName~ComponentTests"
  ```

  全量约 1 分钟，发版前才跑。
- 修 bug 先写能复现的失败用例。测试里造的临时目录自己清理，别在 `%TEMP%` 里留垃圾。
- 断言别写「大概是这个数」：浮点用容差，集合比较忽略顺序时要显式写 `ignoreOrder: true`。

## Windows PowerShell 5.1

- **stderr 会被当成错误**。git、ISCC 把进度写到 stderr，`&` 调用时 PowerShell 会
  抛 `NativeCommandError`，退出码可能是 1——但命令其实成功了。
  判断成败看 `$LASTEXITCODE` / `HasExited` / 产物是否存在，别只看有没有红字。
  调用 ISCC 时用 `Start-Process -Wait -PassThru` 并检查 `ExitCode`。
- **`Select-Object -First N` 会提前终止上游管道**，被截断的原生命令会以非 0 退出。
  排查长命令时先用 `Select-Object -Last N`（读尾部）而不是 `-First`。
- **含中文的 `.ps1` 必须带 UTF-8 BOM**。没有 BOM 时 5.1 按系统代码页读，
  中文注释会变成乱码，`#>` 之类还可能被吃掉导致语法错误。
- 输出乱码时先按正确代码页重读文件再判断内容，不要据此认定文件坏了：

  ```powershell
  [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
  ```

## 探针与临时脚本

- 调试用的探针放 `tools/<名字>/`，别把临时代码留在 `src/`。
- 任务级构建、日志、临时配置放 `build/<任务名>/`；安装包与测试部署放 `dist/<任务名>/`。
- 收尾检查 `git status --short`，删掉自己建的临时目录。
