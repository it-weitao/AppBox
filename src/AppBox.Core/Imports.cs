using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace AppBox.Core;

public static class Imports
{
    public static bool LocalExe(string file) => Regex.IsMatch(file, @"^[a-zA-Z]:\\") &&
        file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !file[2..].Contains(':') &&
        Path.GetFullPath(file) == file;

    static bool IsProgram(string file, out bool gui)
    {
        gui = false;
        try
        {
            using var input = File.OpenRead(file);
            using var pe = new PEReader(input);
            var h = pe.PEHeaders;
            if (h.IsDll || h.PEHeader == null) return false;
            gui = h.PEHeader.Subsystem == Subsystem.WindowsGui;
            return gui || h.PEHeader.Subsystem == Subsystem.WindowsCui;
        }
        catch (BadImageFormatException) { return false; }
    }

    public static string Kind(string path)
    {
        if (Directory.Exists(path)) return "folder";
        if (!File.Exists(path)) throw new FileNotFoundException("找不到源文件。");
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".zip": return "portable";
            case ".exe" when LocalExe(path) && IsProgram(path, out _): return "exe";
            case ".msi" when Regex.IsMatch(path, @"^[a-zA-Z]:\\"):
                using (var file = File.OpenRead(path))
                {
                    Span<byte> header = stackalloc byte[8];
                    if (file.Read(header) == 8 && header.SequenceEqual(new byte[] { 208,207,17,224,161,177,26,225 })) return "msi";
                }
                break;
        }
        throw new InvalidDataException("请选择有效的本地 ZIP、EXE、MSI 或便携目录。");
    }

    internal static Package Describe(Package p)
    {
        var v = FileVersionInfo.GetVersionInfo(p.Exe);
        return p with { Name = string.IsNullOrWhiteSpace(v.ProductName) ? Path.GetFileNameWithoutExtension(p.Entry) : v.ProductName.Trim(), Version = v.FileVersion ?? "" };
    }

    internal static void CopyFolder(string source, string target)
    {
        Package.CheckPath(source);
        var relative = Path.GetRelativePath(source, target);
        if (!Path.IsPathRooted(relative) && relative.Split('\\')[0] != "..")
            throw new IOException("存储位置不能位于源目录内。");
        int count = 0;
        long bytes = 0;
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = true };
        foreach (var item in new DirectoryInfo(source).EnumerateFileSystemInfos("*", options))
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("不支持包含链接的目录。");
            if (++count > 50000) throw new IOException("目录超过 5 万项。");
            var dest = Path.Combine(target, Path.GetRelativePath(source, item.FullName));
            if (item is FileInfo file)
            {
                if ((bytes += file.Length) > 8L * 1024 * 1024 * 1024) throw new IOException("目录超过 8 GiB。");
                using var input = file.OpenRead();
                using var output = new FileStream(dest, FileMode.CreateNew);
                input.CopyTo(output);
            }
            else Directory.CreateDirectory(dest);
        }
    }

    // The physical sandbox copy supplies metadata only. Start.exe needs the original Windows path.
    internal static string VirtualPath(string entry)
    {
        var parts = entry.Split('\\', 3);
        if (parts.Length != 3 || parts[2].Contains(':') || parts[2].Split('\\').Any(x => x is "" or ".." or "."))
            throw new InvalidDataException("无法映射安装路径。");
        string root = (parts[0].ToLowerInvariant(), parts[1].ToLowerInvariant()) switch
        {
            ("drive", var drive) when Regex.IsMatch(drive, "^[a-z]$") => drive.ToUpperInvariant() + @":\",
            ("user", "current") => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ("user", "all") => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            ("user", "public") => Environment.GetEnvironmentVariable("PUBLIC") ?? throw new IOException("找不到公共目录。"),
            _ => throw new InvalidDataException("不支持此沙盒路径。")
        };
        var file = Path.Combine(root, parts[2]);
        if (!LocalExe(file)) throw new InvalidDataException("入口路径不合法。");
        return file;
    }

    internal static List<(string Path, int Score)> Entries(Package p, string source)
    {
        var root = p.Installed ? p.Box : p.ProgramPath;
        Package.CheckPath(root);
        var candidates = new List<(string Path, int Score)>();
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = true };
        if (!Directory.Exists(root)) throw new InvalidDataException("未找到安装后的沙盒目录。");
        foreach (var file in Directory.EnumerateFiles(root, "*.exe", options))
        {
            var relative = Path.GetRelativePath(root, file);
            var stem = Path.GetFileNameWithoutExtension(file);
            if (Regex.IsMatch(stem, @"^(unins|setup|install|update|crash|helper)|helper$|updater$", RegexOptions.IgnoreCase)) continue;
            if (p.Installed)
            {
                if (Regex.IsMatch(relative, @"(^|\\)(temp|windows|package cache|installer|squirreltemp)(\\|$)", RegexOptions.IgnoreCase)) continue;
                try { _ = VirtualPath(relative); } catch (InvalidDataException) { continue; }
            }
            if (!IsProgram(file, out var gui)) continue;
            int score = (gui ? 100 : 0) - relative.Split('\\').Length * 3;
            if (Path.GetFileNameWithoutExtension(source).StartsWith(stem, StringComparison.OrdinalIgnoreCase)) score += 20;
            if (stem.Equals("7zFM", StringComparison.OrdinalIgnoreCase)) score += 10;
            candidates.Add((relative, score));
        }
        if (candidates.Count == 0) throw new InvalidDataException("没有识别到可用的 Windows 主程序，已中止导入。");
        return candidates.OrderByDescending(x => x.Score).ThenBy(x => x.Path).ToList();
    }

    public static bool Running(Package p)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(p.Exe));
        try
        {
            foreach (var process in processes)
            {
                try { if (string.Equals(process.MainModule?.FileName, p.Exe, StringComparison.OrdinalIgnoreCase)) return true; }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            return false;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    public static void LaunchNative(Package p)
    {
        p.Check();
        if (!p.Native || p.State != "ready") throw new IOException("原生入口未就绪。");
        ValidateNative(p.Exe);
        using var child = Process.Start(new ProcessStartInfo(p.Exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(p.Exe)! });
    }

    internal static void ValidateNative(string file)
    {
        if (!LocalExe(file) || !IsProgram(file, out _)) throw new IOException("请选择本机已安装应用的主程序 EXE。");
        Package.CheckPath(Path.GetDirectoryName(file)!);
        if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("不支持链接入口。");
        for (var dir = Directory.GetParent(file); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, ".owner")) && Regex.IsMatch(dir.Name, "^AppBox[0-9a-f]{24}$"))
                throw new IOException("不能将托管副本登记为原生程序。");
    }
}

public sealed partial class Catalog
{
    public Package RegisterNative(string file)
    {
        file = Path.GetFullPath(file);
        Imports.ValidateNative(file);
        if (All().Any(p => p.Native && string.Equals(p.Exe, file, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("此应用已经登记。");
        var p = Imports.Describe(new Package("AppBox" + Guid.NewGuid().ToString("N")[..24], "", file, "", "", "ready", "native"));
        Write(p);
        return p;
    }
}
