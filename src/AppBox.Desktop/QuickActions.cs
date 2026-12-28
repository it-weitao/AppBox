using AppBox.Core;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

partial class Demo
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint flags, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr window);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr window);
    const int KeyId = 0x4150;
    IntPtr handle;
    bool listening, global;
    readonly List<string> history = [];
    void HookQuickActions()
    {
        handle = new WindowInteropHelper(w).Handle;
        HwndSource.FromHwnd(handle).AddHook(Receive);
        if (catalog.Get("hotkey") == "1") global = RegisterHotKey(handle, KeyId, 0x4003, 32);
        if (catalog.Get("clipboard") == "1") listening = AddClipboardFormatListener(handle);
        w.Closing += (_, e) =>
        {
            if (e.Cancel) return;
            if (global) UnregisterHotKey(handle, KeyId);
            if (listening) RemoveClipboardFormatListener(handle);
            history.Clear();
        };
    }
    IntPtr Receive(IntPtr hwnd, int msg, IntPtr arg, IntPtr data, ref bool handled)
    {
        if (global && msg == 0x312 && arg == KeyId && !busy)
        {
            handled = true;
            w.Dispatcher.BeginInvoke(() => { if (!busy) Launcher(); });
        }
        if (msg == 0x31D && listening)
        {
            try
            {
                var clip = Clipboard.GetDataObject();
                if (clip == null || clip.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") ||
                    clip.GetDataPresent("CanIncludeInClipboardHistory") || clip.GetDataPresent("Clipboard Viewer Ignore") ||
                    !clip.GetDataPresent(DataFormats.UnicodeText, false)) return IntPtr.Zero;
                if (clip.GetData(DataFormats.UnicodeText, false) is string text && text.Length is > 0 and <= 2048)
                {
                    history.Remove(text);
                    history.Insert(0, text);
                    if (history.Count > 20) history.RemoveAt(20);
                }
            }
            catch (Exception) { /* Clipboard may be locked by its owner. */ }
        }
        return IntPtr.Zero;
    }
    void QuickSettings()
    {
        Dialog("快捷启动", "窗口内按 Ctrl + K。输入算式可复制结果，输入 / 可查看系统操作。\n输入 ! 可检索剪贴板历史，输入 ? 可只搜索本地文件。");
        Section("全局热键");
        var keyButton = B(global ? "关闭 Ctrl + Alt + 空格" : "启用 Ctrl + Alt + 空格", () =>
        {
            if (global) UnregisterHotKey(handle, KeyId);
            else if (!RegisterHotKey(handle, KeyId, 0x4003, 32)) { Dialog("无法注册", "快捷键可能已被其他程序占用。"); return; }
            global = !global;
            catalog.Set("hotkey", global ? "1" : "0");
            QuickSettings();
        });
        keyButton.HorizontalAlignment = HorizontalAlignment.Left;
        Put("Modal", keyButton);
        Section("剪贴板 · 仅在内存保留最近 20 条短文本，退出即清空");
        Put("Modal", H(B(listening ? "停用并清空" : "启用历史", () =>
        {
            if (listening) { RemoveClipboardFormatListener(handle); history.Clear(); }
            else
            {
                if (!Confirm("启用剪贴板历史", "复制的内容可能包含密码等敏感信息。仅在本次及之后 AppBox 运行时记录新复制的文本，随时可以关闭。")) return;
                if (!AddClipboardFormatListener(handle)) { Dialog("无法启用", "剪贴板监听不可用。"); return; }
            }
            listening = !listening;
            catalog.Set("clipboard", listening ? "1" : "0");
            QuickSettings();
        }), B("清空历史", () => { history.Clear(); QuickSettings(); })));
    }
    void Reveal()
    {
        if (!w.IsVisible) w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    }
    static void Shell(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    static Item Result(string text, string group, Action action, string path = null) =>
        new() { name = text, cat = group, execute = action, path = path };
    List<Item> Results(string text, string[] paths)
    {
        if (text.Length == 0) return [];
        if (text.StartsWith('!'))
            return history.Where(t => t.Contains(text[1..].Trim(), StringComparison.OrdinalIgnoreCase)).Take(6)
                .Select(t => Result(t.ReplaceLineEndings(" "), "复制", () => Clipboard.SetText(t))).ToList();
        List<Item> items = [];
        if (QuickSearch.Calculate(text) is string number) items.Add(Result(number, "复制结果", () => Clipboard.SetText(number)));
        if (!text.StartsWith('/') && !text.StartsWith('?'))
            items.AddRange(apps.Where(a => Matches(a, text)).OrderByDescending(a => a.uses)
                .ThenByDescending(a => a.name.StartsWith(text, StringComparison.OrdinalIgnoreCase)).Take(5));
        var commands = new[] {
            Result("打开系统设置", "系统", () => Shell("ms-settings:")),
            Result("任务管理器", "系统", () => Shell(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"))),
            Result("打开下载目录", "系统", () => OpenFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))),
            Result("快捷启动设置", "AppBox", () => { Reveal(); QuickSettings(); }),
            Result("打开应用库", "AppBox", () => { Reveal(); Close(); page = 0; selected = null; Refresh(); })
        };
        items.AddRange(commands.Where(c => QuickSearch.Key(c.name).Contains(text.TrimStart('/').Trim(), StringComparison.OrdinalIgnoreCase)));
        foreach (string path in paths)
        {
            bool dir = Directory.Exists(path);
            items.Add(Result(Path.GetFileName(path), dir ? "文件夹" : "定位文件", () =>
            {
                if (dir) OpenFolder(path);
                else Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", path } });
            }, path));
        }
        return items.Take(6).ToList();
    }
}
