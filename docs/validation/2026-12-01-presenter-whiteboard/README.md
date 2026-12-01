# 演示白板（Presenter）

2026-12-01，Windows 11 专业工作站版 10.0.28000，
Debug 构建（.NET 10.0.402 / Avalonia 12.1.6，Avalonia Headless）。

## 改之前

没有演示白板。演示时只能用截图工具对一张静态截图做标注，
不能直接在桌面、PPT、视频上画，也没有透明置顶 / 点击穿透 / 多屏这些形态。

新功能，没有性能或准确率基线。

## 改之后

`Ctrl+Alt+P` 打开，再按一次关闭；每台显示器各开一个透明置顶窗口，独立绘制。
工具栏是独立窗口——墨迹窗口进入穿透模式后收不到鼠标，工具栏必须留在外面。

| 能力 | 操作 |
|---|---|
| 画笔 / 矩形 / 箭头 / 橡皮 | `1` `2` `3` `4`，或点工具栏 |
| 撤销 / 重做 | `Ctrl+Z` / `Ctrl+Y`，或工具栏 |
| 白板 / 黑板 / 透明 | `W` / `K`，或工具栏循环 |
| 激光笔 | `L` |
| 点击穿透（鼠标交给下层程序） | `X`，或工具栏 |
| 穿透后切回绘制 | `Ctrl+Alt+D`，或点工具栏「绘制」 |
| 清空 / 关闭 | `Delete` / `Esc` |

`PresenterWindowTests` 7 个用例全部通过（7 passed / 0 failed / 0 skipped）：

| 用例 | 断言 |
|---|---|
| 清空后没有墨迹 | `ClearInk` 后笔迹数为 0 |
| 穿透状态可切换且提示跟着变 | `ClickThrough` 与 `ThroughHint` 可见性同步 |
| 工具栏按钮文字反映穿透状态 | 「穿透」↔「绘制」 |
| 按 W 切白板 / 按 K 切黑板 / 再按回透明 | `BoardLayer` 颜色与可见性 |
| 按 L 切换激光笔 | `LaserEnabled` 翻转 |
| 画两条线 / 撤销 / 重做 | 笔迹数 2 → 1 → 0 → 1 |
| 矩形工具 / 橡皮删除 / 撤销恢复 | 橡皮命中矩形边后笔迹数 0，撤销回到 1 |

笔迹模型是独立的 `PresenterStroke` 记录（画笔 / 矩形 / 箭头），
没有复用截图标注的 `IAnnotation`；画布是自绘 `InkSurface`，不为每一笔创建控件。

## 怎么测的

```powershell
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj -c Debug `
  --filter "FullyQualifiedName~PresenterWindowTests"
```

- 无头 Avalonia：用 `MouseDown/MouseMove/MouseUp`、`KeyPress` 模拟输入；
- 覆盖的是窗口状态机、工具切换、撤销/重做、底色与穿透状态；
- 用例源码：`tests/Sparrow.Tests/Capture/PresenterWindowTests.cs`。

## 没验证什么

- **真实点击穿透**：`WS_EX_TRANSPARENT` 是否真的把鼠标交给下层窗口，
  无头环境拿不到真实 Win32 句柄，只验证了状态与提示。
- **多显示器**：`ShowOn` 的物理像素 / 缩放换算没有自动化测试，也没有双屏真机验证。
- **工具栏定位**：顶部居中的 `PositionToolbar` 没有测试。
- **叠在全屏应用上**：与 PPT 放映、视频播放器的置顶 / 穿透组合没有实测。
- **大量笔迹**：没有测几百笔时的帧率、内存与重绘耗时。
- **关闭后的资源释放**：窗口 / 句柄 / 工具栏是否全部回收没有测量。
- **激光笔跟随**：跟随鼠标位置渲染红点这一步没有自动化验证。
