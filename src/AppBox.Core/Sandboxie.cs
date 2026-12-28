using System.Diagnostics;
using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace AppBox.Core;

public record EngineInfo(string Location, string Version, bool ServiceRunning, bool DriverRunning, bool CanQuery)
{
    public bool Ready => ServiceRunning && DriverRunning && CanQuery;
}

public sealed partial class Sandboxie
{
    private readonly string home;
    public Sandboxie()
    {
        var path = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SbieSvc", "ImagePath", null) as string;
        if (path is null) throw new InvalidOperationException("未找到 Sandboxie 服务。");
        var exe = path.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(exe) || !Path.GetFileName(exe).Equals("SbieSvc.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("无法识别服务安装路径。");
        home = Path.GetDirectoryName(exe)!;
    }

    private static async Task<string> Run(string exe, params string[] args)
    {
        var info = new ProcessStartInfo(exe) {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(exe)!
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var child = Process.Start(info) ?? throw new IOException("无法启动引擎命令。");
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try { await child.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) {
            if (!child.HasExited) child.Kill();
            throw new TimeoutException(Path.GetFileName(exe) + " 响应超时。");
        }
        if (child.ExitCode != 0)
            throw new IOException($"{Path.GetFileName(exe)} 返回 {child.ExitCode} {(await errors).Trim()}");
        return (await output).Trim();
    }
    private Task<string> Ini(params string[] args) => Run(Path.Combine(home, "SbieIni.exe"), args);
    private static async Task<bool> Running(string name)
    {
        string output = await Run(Path.Combine(Environment.SystemDirectory, "sc.exe"), "query", name);
        return Regex.IsMatch(output, @"(?m)^\s*[^:\r\n]+:\s*4\s+RUNNING\b");
    }
    public async Task<EngineInfo> InspectAsync()
    {
        var version = FileVersionInfo.GetVersionInfo(Path.Combine(home, "Start.exe")).FileVersion ?? "未知";
        bool svc = await Running("SbieSvc"), driver = await Running("SbieDrv");
        if (svc && driver) await Ini("query", "GlobalSettings");
        return new(home, version, svc, driver, svc && driver);
    }

    // Only allocate fresh AppBox test boxes. Never accept an existing box name from UI input.
    public async Task RunProbeAsync(string helper)
    {
        if (!(await InspectAsync()).Ready) throw new InvalidOperationException("引擎未运行。");
        var id = "AppBoxTest" + Guid.NewGuid().ToString("N")[..16];
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AppBoxDev", id);
        string marker = id + ".txt";
        string outside = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), marker);
        string inside = Path.Combine(root,"user","current","AppData","Local",marker);
        string start = Path.Combine(home, "Start.exe");
        if (Directory.Exists(root) || File.Exists(outside) || (await Ini("query",id)).Length != 0)
            throw new IOException("测试名称发生冲突。");
        async Task Set(string key, string value)
        {
            await Ini("set", id, key, value);
            if (!string.Equals(await Ini("query",id,key),value,StringComparison.OrdinalIgnoreCase))
                throw new IOException("配置回读不一致：" + key);
        }
        try {
            await Set("FileRootPath",root);
            await Set("ConfigLevel","10");
            await Set("DropAdminRights","y");
            await Set("AutoDelete","n");
            await Set("BorderColor","#00FFFF,off,6");
            await Set("Enabled","y");
            await Run(start,"/box:"+id,"/silent","/wait",helper,"--marker",marker);
            if (File.Exists(outside) || !File.Exists(inside) || File.ReadAllText(inside)!=marker)
                throw new IOException("未通过重定向检查。");
            Console.WriteLine("PASS: sandboxed helper and redirected marker");
        }
        finally {
            if (string.Equals(await Ini("query",id,"FileRootPath"),root,StringComparison.OrdinalIgnoreCase)) {
                if (await Ini("query",id,"Enabled")=="y") await Run(start,"/box:"+id,"/terminate");
                await Ini("set",id,"*","");
                if ((await Ini("query",id)).Length!=0) throw new IOException("配置清理未完成。");
                for (int i=0;Directory.Exists(root);i++) {
                    if ((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("拒绝清理重解析点。");
                    File.SetAttributes(root, File.GetAttributes(root) & ~FileAttributes.ReadOnly);
                    try { Directory.Delete(root,true); }
                    catch(IOException) when (i<15) { await Task.Delay(300); }
                }
            }
        }
    }
}
