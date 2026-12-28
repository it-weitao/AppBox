using System.Diagnostics;
using System.Text.Json;

namespace AppBox.Core;

public sealed partial class Sandboxie
{
    async Task VerifyMode(Package p)
    {
        if (await Ini("query", p.Id, "OpenWinClass") != (p.Compatible ? "*" : ""))
            throw new IOException("窗口权限与记录不一致，请检查沙盒配置。");
    }

    internal async Task SetModeAsync(Package p, bool compatible)
    {
        await Verify(p);
        if (p.State != "ready" || await ActiveAsync(p)) throw new IOException("请先停止应用。");
        await VerifyMode(p);
        try
        {
            await Ini("set", p.Id, "OpenWinClass", compatible ? "*" : "");
            await VerifyMode(p with { Compatible = compatible });
        }
        catch
        {
            await Ini("set", p.Id, "OpenWinClass", p.Compatible ? "*" : "");
            await VerifyMode(p);
            throw;
        }
    }

    internal async Task InstallAsync(Package p, string file, CancellationToken token, Task? finish)
    {
        await Verify(p);
        if (!p.Installed || p.State != "importing" || Imports.Kind(file) != p.Kind ||
            await Ini("query", p.Id, "Enabled") != "y") throw new IOException("安装环境未就绪。");
        var info = new ProcessStartInfo(StartPath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file)! };
        info.ArgumentList.Add("/box:" + p.Id);
        info.ArgumentList.Add("/silent");
        info.ArgumentList.Add("/wait");
        if (p.Kind == "msi")
        {
            info.ArgumentList.Add(Path.Combine(Environment.SystemDirectory, "msiexec.exe"));
            info.ArgumentList.Add("/i");
        }
        info.ArgumentList.Add(file);
        if (p.Kind == "msi") info.ArgumentList.Add("/norestart");
        token.ThrowIfCancellationRequested();
        using var child = Process.Start(info) ?? throw new IOException("安装器启动失败。");
        try
        {
            var exit = child.WaitForExitAsync(token);
            if (finish != null && await Task.WhenAny(exit, finish) == finish && !child.HasExited)
            {
                await StopAsync(p);
                await exit.WaitAsync(TimeSpan.FromSeconds(10), token);
                return;
            }
            await exit;
        }
        catch (OperationCanceledException)
        {
            if (!child.HasExited) child.Kill();
            throw new OperationCanceledException("已取消安装。");
        }
        if (p.Kind == "msi" && child.ExitCode == 1601)
            throw new IOException("沙盒中的 Windows Installer 服务不可用 (1601)。请尝试 MSI 提取文件。");
        if (child.ExitCode != 0) throw new IOException($"安装器退出码 {child.ExitCode}，安装已中止。");
        // Bootstrap installers can return while the actual wizard is still running.
        while (await ActiveAsync(p))
        {
            if (finish?.IsCompleted == true) { await StopAsync(p); break; }
            await Task.Delay(800, token);
        }
    }
}

public sealed partial class Catalog
{
    public async Task ChangeModeAsync(Package p, bool compatible)
    {
        if (p.Native || p != All().Single(x => x.Id == p.Id)) throw new IOException("请刷新应用记录。");
        if (p.Compatible == compatible) return;
        var engine = new Sandboxie();
        var updated = p with { Compatible = compatible };
        var manifest = Path.Combine(p.DirectoryPath, "manifest.json");
        await engine.SetModeAsync(p, compatible);
        try
        {
            File.WriteAllText(manifest, JsonSerializer.Serialize(updated));
            Write(updated);
        }
        catch
        {
            await engine.SetModeAsync(updated, p.Compatible);
            File.WriteAllText(manifest, JsonSerializer.Serialize(p));
            throw;
        }
    }
}
