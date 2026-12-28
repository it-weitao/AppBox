using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AppBox.Core;

public record Footprint(long Program, long Data, long Cache);
public static partial class Storage
{
    // Only browser cache layouts, never broadly match folders named Cache or Temp.
    [GeneratedRegex(@"^user\\current\\AppData\\(?:Local|Roaming)\\(?:[^\\]+\\){1,6}(?:Cache\\Cache_Data|GPUCache|Code Cache\\(?:js|wasm))\\(?:index|data_[0-9]+|f_[0-9a-f]{6}|[0-9a-f]{16}_[0-9]+|index-dir\\the-real-index)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CacheFile();
    public static string Downloads(Package p) => Path.Combine(p.Box, @"user\current\Downloads");
    internal static bool Under(string file, string folder) =>
        Path.GetFullPath(file).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + "\\", StringComparison.OrdinalIgnoreCase);
    internal static IEnumerable<FileInfo> Files(string dir)
    {
        Package.CheckPath(dir);
        if (!Directory.Exists(dir)) yield break;
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", options)) yield return f;
    }
    static bool IsCache(Package p, FileInfo file) =>
        CacheFile().IsMatch(Path.GetRelativePath(p.Box, file.FullName));
    public static Footprint Usage(Package p)
    {
        p.Check();
        if (p.Native) return new(0, 0, 0);
        long program = Files(p.ProgramPath).Sum(f => f.Length), data = 0, cache = 0;
        string? installDir = p.Installed && Regex.IsMatch(p.Entry,
            @"^(drive\\[a-z]\\Program Files( \(x86\))?|user\\current\\AppData\\Local\\Programs)\\[^\\]+\\", RegexOptions.IgnoreCase)
            ? Path.GetDirectoryName(p.Exe) : null;
        foreach (var f in Files(p.Box))
        {
            if (IsCache(p, f)) cache += f.Length;
            else if (p.Installed && (f.FullName.Equals(p.Exe, StringComparison.OrdinalIgnoreCase) ||
                installDir != null && Under(f.FullName, installDir))) program += f.Length;
            else data += f.Length;
        }
        return new(program, data, cache);
    }
    internal static long Clean(Package p)
    {
        long total = 0;
        foreach (var f in Files(p.Box).Where(f => IsCache(p, f)))
        {
            Package.CheckPath(f.DirectoryName!);
            var size = f.Length;
            File.Delete(f.FullName);
            total += size;
        }
        return total;
    }
    internal static void Owned(Package p)
    {
        p.Check();
        if (p.Native || p.State != "ready" || File.ReadAllText(Path.Combine(p.DirectoryPath, ".owner")) != p.Id)
            throw new IOException("仅支持已就绪且归属明确的托管应用。");
        Package.CheckPath(p.ProgramPath);
        Package.CheckPath(p.Box);
    }
    internal static void NewLocation(string path)
    {
        if (!Regex.IsMatch(path, @"^[a-zA-Z]:\\") || path.IndexOfAny(['%', '*', '?', '\r', '\n']) >= 0)
            throw new IOException("请选择普通本地磁盘目录。");
        Package.CheckPath(path);
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, ".owner"))) throw new IOException("不能写入其他托管应用目录。");
    }
    internal static void CopyFile(string from, string to)
    {
        Package.CheckPath(Path.GetDirectoryName(from)!);
        Package.CheckPath(Path.GetDirectoryName(to)!);
        if (File.GetAttributes(from).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("不支持链接。");
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, false);
    }
    internal static string Digest(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
    internal static void CopyTree(string source, string dest)
    {
        if (!Directory.Exists(source)) return;
        if (Under(dest, source)) throw new IOException("目标目录不能位于源目录内。");
        var dir = new DirectoryInfo(source);
        if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("目录包含链接。");
        Directory.CreateDirectory(dest);
        foreach (var child in dir.EnumerateFileSystemInfos())
        {
            if (child.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("目录包含链接。");
            var path = Path.Combine(dest, child.Name);
            if (child is DirectoryInfo) CopyTree(child.FullName, path);
            else
            {
                CopyFile(child.FullName, path);
                if (Digest(child.FullName) != Digest(path)) throw new IOException("复制校验失败。");
            }
        }
    }

    internal static string Overlay(Package p)
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Under(p.ProgramPath, profile)
            ? Path.Combine(p.Box, "user", "current", Path.GetRelativePath(profile, p.ProgramPath))
            : Path.Combine(p.Box, "drive", p.ProgramPath[..1], p.ProgramPath[3..]);
    }
    internal static void Remap(Package source, Package target, string? stagingBox = null)
    {
        if (source.Installed) return;
        source.Check();
        target.Check();
        stagingBox ??= target.Box;
        string old = Path.Combine(stagingBox, Path.GetRelativePath(source.Box, Overlay(source)));
        string next = Path.Combine(stagingBox, Path.GetRelativePath(target.Box, Overlay(target)));
        if (!Under(old, stagingBox) || !Under(next, stagingBox)) throw new IOException("重定向目录越界。");
        Package.CheckPath(old);
        Package.CheckPath(next);
        if (!Directory.Exists(old) || old.Equals(next, StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(next)!);
        Directory.Move(old, next);
    }
    internal static void WriteManifest(Package p) =>
        File.WriteAllText(Path.Combine(p.DirectoryPath, "manifest.json"), JsonSerializer.Serialize(p));
}

public sealed partial class Sandboxie
{
    internal async Task Idle(Package p)
    {
        await Verify(p);
        if (await ActiveAsync(p)) throw new IOException("请先保存工作并停止应用。");
    }
    internal async Task Relocate(Package old, Package next)
    {
        await Idle(old);
        try
        {
            await Ini("set", old.Id, "FileRootPath", next.Box);
            await Verify(next);
        }
        catch
        {
            await Ini("set", old.Id, "FileRootPath", old.Box);
            await Verify(old);
            throw;
        }
    }
}

public sealed partial class Catalog
{
    async Task<Sandboxie> Idle(Package p)
    {
        Storage.Owned(p);
        if (NeedsRecovery) throw new IOException("请先在备份与恢复中修复中断的操作。");
        if (All().Single(x => x.Id == p.Id) != p) throw new IOException("应用记录已变化，请刷新。");
        var engine = new Sandboxie();
        await engine.Idle(p);
        return engine;
    }
    public async Task<long> CleanCacheAsync(Package p)
    {
        await Idle(p);
        return await Task.Run(() => Storage.Clean(p));
    }
    public async Task ResetAsync(Package p)
    {
        if (p.Installed) throw new IOException("安装文件位于沙盒中，请改用快照恢复。");
        await Idle(p);
        if (!Directory.Exists(p.Box)) return;
        await Task.Run(() =>
        {
            File.SetAttributes(p.Box, File.GetAttributes(p.Box) & ~FileAttributes.ReadOnly);
            Directory.Delete(p.Box, true);
        });
    }
    public async Task TransferAsync(Package p, string source, string destination, bool toBox)
    {
        await Idle(p);
        string from = Path.GetFullPath(source);
        string dir = toBox ? Storage.Downloads(p) : Path.GetFullPath(destination);
        if (!toBox)
        {
            if (!Storage.Under(from, p.Box)) throw new IOException("仅可导出沙盒内的文件。");
            Storage.NewLocation(dir);
        }
        await Task.Run(() => Storage.CopyFile(from, Path.Combine(dir, Path.GetFileName(from))));
    }
    public async Task<int> ExportDownloadsAsync(Package p, string target)
    {
        await Idle(p);
        target = Path.GetFullPath(target);
        Storage.NewLocation(target);
        int count = await Task.Run(() =>
        {
            int copied = 0;
            string source = Storage.Downloads(p);
            foreach (var file in Storage.Files(source))
            {
                if (file.Extension.ToLowerInvariant() is ".crdownload" or ".part" or ".tmp" or ".download") continue;
                var to = Path.Combine(target, Path.GetRelativePath(source, file.FullName));
                if (File.Exists(to)) continue;
                Storage.CopyFile(file.FullName, to);
                copied++;
            }
            return copied;
        });
        Set("downloads." + p.Id, target);
        return count;
    }

    public async Task<Package> MoveAsync(Package p, string root)
    {
        var engine = await Idle(p);
        var next = p with { Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) };
        Storage.NewLocation(next.Root);
        next.Check();
        if (Path.Exists(next.DirectoryPath)) throw new IOException("目标已存在，请选择其他目录。");
        if (Directory.EnumerateFileSystemEntries(p.DirectoryPath).Any(path =>
            Path.GetFileName(path) is not ("program" or "sandbox" or ".owner" or "manifest.json")))
            throw new IOException("目录包含未托管文件，请先移出。");
        var stage = next.DirectoryPath + ".moving-" + Guid.NewGuid().ToString("N");
        await Task.Run(() =>
        {
            try
            {
                Storage.CopyTree(p.DirectoryPath, stage);
                Directory.Move(stage, next.DirectoryPath);
            }
            finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
        });
        Storage.Remap(p, next);
        Storage.WriteManifest(next);
        Storage.Owned(next);
        if (!File.Exists(next.Exe)) throw new IOException("目标入口缺失，原应用保留。");
        BeginTransition(p, next, null);
        await engine.Relocate(p, next);
        try { Write(next); }
        catch { await engine.Relocate(next, p); EndTransition(); throw; }
        EndTransition();
        try
        {
            await Task.Run(() =>
            {
                Storage.Owned(p);
                if (Directory.Exists(p.Box)) File.SetAttributes(p.Box, File.GetAttributes(p.Box) & ~FileAttributes.ReadOnly);
                Directory.Delete(p.DirectoryPath, true);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("新位置已生效，旧副本未完全清理，请检查 " + p.DirectoryPath, ex);
        }
        return next;
    }
}
