using Microsoft.Extensions.Options;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class LocalDriverFileStorage : IDriverFileStorage
{
    private readonly string root;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public LocalDriverFileStorage(IOptions<DriverFileStorageOptions> options, IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(options.Value.RootPath)) throw new InvalidOperationException("FileStorage:RootPath không được để trống.");
        root = Path.GetFullPath(options.Value.RootPath, environment.ContentRootPath);
        var webRoot = Path.GetFullPath("wwwroot", environment.ContentRootPath);
        if (root.Equals(webRoot, PathComparison) || root.StartsWith(webRoot + Path.DirectorySeparatorChar, PathComparison))
            throw new InvalidOperationException("Kho file tài xế phải nằm ngoài wwwroot.");
    }

    public async Task SaveAsync(Guid driverId, string key, Stream source, CancellationToken ct)
    {
        var path = Resolve(driverId, key);
        CheckLinks(path);
        await using var buffer = await DriverFileKeys.ReadBoundedAsync(source, ct);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
                await buffer.CopyToAsync(output, ct);
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public Task<DriverStoredFile> OpenReadAsync(Guid driverId, string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var path = Resolve(driverId, key);
        CheckLinks(path);
        if (!File.Exists(path)) throw new BusinessException("FILE_NOT_FOUND", "Không tìm thấy file của tài xế.", 404);
        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult(new DriverStoredFile(stream, DriverFileKeys.ContentType(driverId, key)));
    }

    private string Resolve(Guid driverId, string key)
    {
        DriverFileKeys.ContentType(driverId, key);
        var path = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, PathComparison)) throw new BusinessException("FILE_NOT_OWNED", "Đường dẫn file không hợp lệ.", 403);
        return path;
    }

    private void CheckLinks(string path)
    {
        if (new FileInfo(path).LinkTarget is not null) throw new BusinessException("FILE_LINK_NOT_ALLOWED", "Không hỗ trợ liên kết file.", 403);
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(path)!); directory is not null &&
             (directory.FullName.Equals(root, PathComparison) || directory.FullName.StartsWith(root + Path.DirectorySeparatorChar, PathComparison)); directory = directory.Parent)
            if (directory.LinkTarget is not null) throw new BusinessException("FILE_LINK_NOT_ALLOWED", "Không hỗ trợ liên kết thư mục.", 403);
    }
}
