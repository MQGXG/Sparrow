using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Shouldly;
using Sparrow.App.Services;
using Sparrow.App.ViewModels;
using Xunit;

using Sparrow.App.Services.Files;

namespace Sparrow.Tests;

/// <summary>
/// 文件搜索列表的滚动懒加载：首屏 100 条，每次滚动追加 100 条。
/// 用假的 IFileIndex 验证分页边界，不依赖真实索引服务。
/// </summary>
public sealed class QuickSearchPagingTests
{
    private sealed class FakeFileIndex(int total) : IFileIndex
    {
        public bool IsReady => true;
        public bool IsIndexing => false;
        public int Count => total;
        public string? StatusMessage => null;
        public event EventHandler? Changed { add { } remove { } }

        public void Start() { }
        public void Rebuild() { }
        public void Dispose() { }

        public Task<IReadOnlyList<FileSearchItem>> SearchAsync(
            string? query,
            int limit,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<FileSearchItem> items = Enumerable
                .Range(0, Math.Min(total, limit))
                .Select(index => new FileSearchItem(
                    $"file{index}.txt",
                    @"C:\test",
                    $@"C:\test\file{index}.txt",
                    IsDirectory: false))
                .ToList();

            return Task.FromResult(items);
        }
    }

    [AvaloniaFact]
    public async Task 分页加载_首屏一百条_滚动继续追加()
    {
        var index = new FakeFileIndex(total: 250);
        var viewModel = new QuickSearchViewModel(index);

        viewModel.Query = "file";
        await WaitForAsync(() => viewModel.Items.Count > 0);

        viewModel.Items.Count.ShouldBe(100);
        viewModel.HasMore.ShouldBeTrue();

        await viewModel.LoadMoreAsync();
        viewModel.Items.Count.ShouldBe(200);
        viewModel.HasMore.ShouldBeTrue();

        await viewModel.LoadMoreAsync();
        viewModel.Items.Count.ShouldBe(250);
        viewModel.HasMore.ShouldBeFalse();

        // 已经到底后再次触发不应重复追加
        await viewModel.LoadMoreAsync();
        viewModel.Items.Count.ShouldBe(250);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (condition())
                return;

            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }

        throw new TimeoutException("等待文件搜索初始化超时");
    }
}
