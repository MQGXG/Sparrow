using Shouldly;
using Sparrow.App.Services;
using Sparrow.Plugin.Sdk;
using Sparrow.Plugin.Sdk.Inputs;
using Sparrow.Plugin.Sdk.Payloads;
using Xunit;

using Sparrow.App.Services.Tools;

namespace Sparrow.Tests;

/// <summary>
/// 工具统一执行入口：超时、取消、异常与正常结果都要保持原来的语义。
/// </summary>
public sealed class ToolRunnerTests
{
    private sealed class FakeTool(Func<CancellationToken, Task<ToolResult>> body, bool heavy = false) : ITool
    {
        public ToolDescriptor Descriptor { get; } = new()
        {
            Id = "sparrow.test.runner",
            Name = "测试工具",
            Category = "test",
            IsHeavy = heavy
        };

        public Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellationToken) =>
            body(cancellationToken);
    }

    private static ToolContext Context() => new() { Input = EmptyInput.Instance };

    [Fact]
    public async Task 成功_原样返回结果()
    {
        var tool = new FakeTool(_ => Task.FromResult(ToolResult.Ok(new TextPayload("ok"))));

        var result = await ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken);

        result.Success.ShouldBeTrue();
        result.Payload.ShouldBeOfType<TextPayload>().Text.ShouldBe("ok");
    }

    [Fact]
    public async Task 同步实现_也能正常返回()
    {
        var tool = new FakeTool(_ =>
        {
            // 模拟 JSON / 图片这类同步 CPU 工作
            Thread.Sleep(10);
            return Task.FromResult(ToolResult.Ok(new TextPayload("sync")));
        });

        var result = await ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken);

        result.Success.ShouldBeTrue();
        result.Payload.ShouldBeOfType<TextPayload>().Text.ShouldBe("sync");
    }

    [Fact]
    public async Task 超时_返回Timeout而不是一直等待()
    {
        var tool = new FakeTool(async cancellationToken =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return ToolResult.Ok(new TextPayload("never"));
        });

        var result = await ToolRunner.ExecuteAsync(
            tool,
            Context(),
            TestContext.Current.CancellationToken,
            TimeSpan.FromMilliseconds(100));

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.Timeout);
        result.Error.Message.ShouldContain("超时");
    }

    [Fact]
    public async Task 已取消_返回Cancelled()
    {
        var tool = new FakeTool(async cancellationToken =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return ToolResult.Ok(new TextPayload("never"));
        });

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await ToolRunner.ExecuteAsync(tool, Context(), cts.Token);

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.Cancelled);
    }

    [Fact]
    public async Task 插件异常_仍交给调用方处理()
    {
        var tool = new FakeTool(_ => throw new InvalidOperationException("boom"));

        await Should.ThrowAsync<InvalidOperationException>(
            () => ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task 超长文本_被截断并标记()
    {
        var text = new string('a', ToolResultLimits.MaxTextChars + 10);
        var tool = new FakeTool(_ => Task.FromResult(ToolResult.Ok(new TextPayload(text))));

        var result = await ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken);

        result.Success.ShouldBeTrue();
        result.Notice.ShouldBe(ToolResultLimits.TruncatedNotice);

        var payload = result.Payload.ShouldBeOfType<TextPayload>();
        payload.IsTruncated.ShouldBeTrue();
        payload.Text.Length.ShouldBeLessThan(text.Length);
        payload.Text.ShouldContain("已截断");
    }

    [Fact]
    public async Task 表格超限_行数被截断并标记()
    {
        var rows = Enumerable
            .Range(0, ToolResultLimits.MaxTableRows + 5)
            .Select(index => (IReadOnlyList<string>)new[] { index.ToString() })
            .ToList();

        var tool = new FakeTool(_ => Task.FromResult(
            ToolResult.Ok(new TablePayload(["值"], rows))));

        var result = await ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken);

        result.Notice.ShouldBe(ToolResultLimits.TruncatedNotice);
        result.Payload.ShouldBeOfType<TablePayload>().Rows.Count.ShouldBe(ToolResultLimits.MaxTableRows);
    }

    [Fact]
    public async Task 文件集超限_路径被截断并标记()
    {
        var paths = Enumerable
            .Range(0, ToolResultLimits.MaxFilePaths + 5)
            .Select(index => $@"C:\temp\{index}.bin")
            .ToList();

        var tool = new FakeTool(_ => Task.FromResult(
            ToolResult.Ok(new FileSetPayload(paths))));

        var result = await ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken);

        result.Notice.ShouldBe(ToolResultLimits.TruncatedNotice);
        result.Payload.ShouldBeOfType<FileSetPayload>().Paths.Count.ShouldBe(ToolResultLimits.MaxFilePaths);
    }

    [Fact]
    public async Task 超大图片_返回失败而不是让宿主再复制一份()
    {
        var bytes = new byte[ToolResultLimits.MaxImageBytes + 1];
        var tool = new FakeTool(_ => Task.FromResult(
            ToolResult.Ok(new ImagePayload(bytes, ImageFormat.Png))));

        var result = await ToolRunner.ExecuteAsync(tool, Context(), TestContext.Current.CancellationToken);

        result.Success.ShouldBeFalse();
        result.Payload.ShouldBeNull();
        result.Error!.Message.ShouldContain("过大");
    }

    [Fact]
    public async Task 重任务_同一时间只跑一个()
    {
        var current = 0;
        var max = 0;
        var gate = new object();

        async Task<ToolResult> Body()
        {
            var now = Interlocked.Increment(ref current);
            lock (gate)
                max = Math.Max(max, now);

            await Task.Delay(30, TestContext.Current.CancellationToken);

            Interlocked.Decrement(ref current);
            return ToolResult.Ok(new TextPayload("ok"));
        }

        var tool = new FakeTool(_ => Body(), heavy: true);

        await Task.WhenAll(Enumerable
            .Range(0, 3)
            .Select(_ => ToolRunner.ExecuteAsync(
                tool,
                Context(),
                TestContext.Current.CancellationToken)));

        max.ShouldBe(1);
    }
}
