using System.Diagnostics;

namespace AppBox.Core;

public sealed partial class Sandboxie
{
    // SbieIni 5.74.2 truncates redirected stdout at the first non-ASCII character.
    // Only accept a complete, unique root from the standard UTF-16 INI in that case.
    async Task<bool> OwnsBox(Package p)
    {
        var actual = await Ini("query", p.Id, "FileRootPath");
        if (string.Equals(actual, p.Box, StringComparison.OrdinalIgnoreCase)) return true;
        if (!p.Box.Any(ch => ch > 127) || actual.Length == 0 || !p.Box.StartsWith(actual, StringComparison.OrdinalIgnoreCase)) return false;
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sandboxie.ini");
        bool match = false;
        List<string> roots = [];
        foreach (var line in File.ReadLines(file))
        {
            if (line.StartsWith('[')) match = line.Trim().Equals("[" + p.Id + "]", StringComparison.OrdinalIgnoreCase);
            if (match && line.StartsWith("FileRootPath=", StringComparison.OrdinalIgnoreCase)) roots.Add(line[13..]);
        }
        return roots.Count == 1 && roots[0].Equals(p.Box, StringComparison.OrdinalIgnoreCase);
    }
    internal async Task CreateAsync(Package p)
    {
        p.Check();
        if (p.Native) throw new IOException("原生应用没有沙盒。");
        if ((await Ini("query", p.Id)).Length > 0) throw new IOException("同名沙盒已存在。");
        foreach (var (key, value) in new (string, string)[]{
            ("FileRootPath",p.Box),("ConfigLevel","10"),("DropAdminRights","y"),
            ("AutoDelete","n"),("BorderColor","#00FFFF,off,6"),("Enabled","y")})
        {
            await Ini("set", p.Id, key, value);
            if (key == "FileRootPath" ? !await OwnsBox(p) : !string.Equals(await Ini("query", p.Id, key), value, StringComparison.OrdinalIgnoreCase))
                throw new IOException("沙盒配置回读不匹配：" + key);
        }
    }
    async Task Verify(Package p)
    {
        p.Check();
        if (p.Native) throw new IOException("原生应用没有沙盒。");
        if (!await OwnsBox(p))
            throw new IOException("沙盒不存在或不属于这个应用。");
    }
    string StartPath => Path.Combine(home, "Start.exe");
    public async Task<bool> ActiveAsync(Package p)
    {
        p.Check();
        if (p.Native) throw new IOException("原生应用没有沙盒。");
        var output = await Run(StartPath, "/box:" + p.Id, "/silent", "/listpids");
        if (!int.TryParse(output.Split(['\r', '\n'])[0], out var count)) throw new IOException("无法读取进程列表。");
        return count > 0;
    }
    public async Task LaunchAsync(Package p)
    {
        await Verify(p);
        if (p.State != "ready" || !File.Exists(p.Exe) || await Ini("query", p.Id, "Enabled") != "y")
            throw new IOException("应用未就绪或入口缺失。");
        Package.CheckPath(Path.GetDirectoryName(p.Exe)!);
        if (File.GetAttributes(p.Exe).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("入口是链接。");
        await VerifyMode(p);
        if (await ActiveAsync(p)) return;
        var info = new ProcessStartInfo(StartPath) { UseShellExecute = false, WorkingDirectory = p.Installed ? home : Path.GetDirectoryName(p.Exe)! };
        info.ArgumentList.Add("/box:" + p.Id);
        info.ArgumentList.Add("/silent");
        info.ArgumentList.Add(p.LaunchPath);
        using var launcher = Process.Start(info) ?? throw new IOException("启动失败。");
        for (int i = 0; i < 14; i++)
        {
            await Task.Delay(250);
            if (File.GetAttributes(p.Exe).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("入口是链接。");
        await VerifyMode(p);
        if (await ActiveAsync(p)) return;
            if (launcher.HasExited && launcher.ExitCode != 0) break;
        }
        throw new IOException("未检测到持续运行的应用进程。");
    }
    public async Task StopAsync(Package p)
    {
        await Verify(p);
        await Run(StartPath, "/box:" + p.Id, "/terminate");
        for (int i = 0; i < 15; i++)
        {
            if (!await ActiveAsync(p)) return;
            await Task.Delay(200);
        }
        throw new IOException("仍有进程运行，未删除数据。");
    }
    internal async Task DetachAsync(Package p)
    {
        p.Check();
        if (p.Native) throw new IOException("原生应用没有沙盒。");
        if ((await Ini("query", p.Id)).Length == 0) return;
        await Verify(p);
        if (await Ini("query", p.Id, "Enabled") == "y") await StopAsync(p);
        await Ini("set", p.Id, "*", "");
        if ((await Ini("query", p.Id)).Length != 0) throw new IOException("沙盒配置仍然存在。");
    }
}
