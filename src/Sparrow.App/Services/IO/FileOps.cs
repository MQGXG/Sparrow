namespace Sparrow.App.Services.IO;

/// <summary>
/// 文件操作的安全封装。
/// 统一「尽力删除」语义：失败不抛出，交给调用方决定是否记录。
/// </summary>
internal static class FileOps
{
    /// <summary>
    /// 尽力删除文件。文件不存在视为成功；IO / 权限失败时回调并返回 false。
    /// </summary>
    public static bool TryDelete(string path, Action<Exception>? onError = null)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            onError?.Invoke(ex);
            return false;
        }
    }
}
