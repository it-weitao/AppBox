using AppBox.Core;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Demo
{
    Catalog catalog;
    bool busy, checking;
    string RootPath => catalog.Get("root") ?? (Directory.Exists(@"D:\") ? @"D:\AppBox" :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AppBox", "Storage"));
    string DbPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AppBox", "AppBox.db");

    static string Human(double bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        int unit = 0;
        while (bytes >= 1024 && unit < units.Length - 1) { bytes /= 1024; unit++; }
        return bytes.ToString("0.#") + " " + units[unit];
    }
    void Summary()
    {
        double programs = apps.Sum(a => a.programBytes), data = apps.Sum(a => a.dataBytes);
        var parts = F<Grid>("Usage");
        parts.ColumnDefinitions[0].Width = new GridLength(programs, GridUnitType.Star);
        parts.ColumnDefinitions[1].Width = new GridLength(data, GridUnitType.Star);
        F<TextBlock>("Total").Text = Human(programs + data);
        F<StackPanel>("Legend").Children.Clear();
        int j = 0;
        foreach (var label in new[] { "程序  " + Human(programs), "沙盒数据  " + Human(data) })
            Put("Legend", H(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = C(new[] { "#8A80D4", "#81B6B9" }[j++]), Margin = new Thickness(0, 0, 6, 0) }, T(label + "      ", 12, "#55566A")));
    }
    void Connect()
    {
        catalog = new Catalog(DbPath);
        Reload();
        w.AllowDrop = true;
        w.DragOver += (s, e) =>
        {
            e.Effects = !busy && Files(e).Length == 1 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        w.Drop += (s, e) =>
        {
            var files = Files(e);
            if (!busy && files.Length == 1) Import(files[0]);
            e.Handled = true;
        };
        w.Closing += (s, e) => { if (busy) e.Cancel = true; };
        w.Activated += (s, e) => CheckStatus();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        timer.Tick += (s, e) => { if (w.IsActive) CheckStatus(); };
        timer.Start();
        w.Closed += (s, e) => { timer.Stop(); catalog.Dispose(); };
        w.KeyDown += (s, e) => { if (e.Key == Key.F5) CheckStatus(); };
    }
    static string[] Files(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>();

    void Reload()
    {
        apps.Clear();
        foreach (var p in catalog.All())
        {
            p.Check();
            A(p.Name, p.Exe, 0, false, false);
            apps.Last().pkg = p;
            apps.Last().issue = p.State == "ready" ? "检查中" : "待清理";
        }
        LoadLibrary();
    }
    async Task<bool> ReadStatus(Item a)
    {
        var previous = (a.live, a.size, a.issue, a.dataBytes);
        var p = a.pkg;
        try
        {
            var bytes = await Task.Run(() => p.Measure());
            a.programBytes = bytes.Program;
            a.dataBytes = bytes.Data;
            a.size = a.programBytes + a.dataBytes;
            if (p.State != "ready") a.issue = "待清理";
            else if (!File.Exists(p.Exe)) a.issue = "入口缺失";
            else { a.live = await new Sandboxie().ActiveAsync(p); a.issue = null; }
        }
        catch (Exception) { a.issue = "状态未知"; }
        return previous != (a.live, a.size, a.issue, a.dataBytes);
    }
    async void CheckStatus()
    {
        if (busy || checking || testing) return;
        checking = true;
        try
        {
            bool changed = false;
            foreach (var a in apps.ToArray())
            {
                if (busy) break;
                changed |= await ReadStatus(a);
            }
            if (changed && !busy && w.IsLoaded)
            {
                double offset = F<ScrollViewer>("Scroll").VerticalOffset;
                Refresh();
                F<ScrollViewer>("Scroll").ScrollToVerticalOffset(offset);
            }
        }
        finally { checking = false; }
    }
    async void Work(string title, Func<Task> action)
    {
        if (busy || testing) return;
        busy = true;
        Dialog(title, "正在处理，请稍候…");
        F<Border>("Panel").IsEnabled = false;
        try
        {
            while (checking) await Task.Delay(60);
            await action();
            Close();
        }
        catch (Exception ex)
        {
            Dialog("操作未完成", ex.Message);
            ((TextBlock)F<StackPanel>("Modal").Children[1]).TextWrapping = TextWrapping.Wrap;
        }
        finally
        {
            busy = false;
            F<Border>("Panel").IsEnabled = true;
            Refresh();
            CheckStatus();
        }
    }
    void PickZip()
    {
        if (busy || testing) return;
        var box = new OpenFileDialog { Filter = "便携应用 (*.zip)|*.zip", Title = "选择便携应用 ZIP" };
        if (box.ShowDialog(w) == true) Import(box.FileName);
    }
    void Import(string file)
    {
        if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            Dialog("暂不支持此格式", "请使用包含便携版 Windows 应用的 ZIP 文件。"); return;
        }
        string root = RootPath;
        Dialog("导入便携应用", Path.GetFileName(file) + "\n\n导入只解压文件并创建沙盒。请仅启动来源可信的应用。");
        var path = T(root, 14, ink); path.MaxWidth = 350; path.ToolTip = Tip(root);
        var choose = B("更改位置", () =>
        {
            var picker = new OpenFolderDialog { Title = "选择应用存储根目录" };
            if (picker.ShowDialog(w) == true) { root = picker.FolderName; path.Text = root; path.ToolTip = Tip(root); }
        });
        choose.Foreground = C(blue);
        Put("Modal", H(path, choose));
        var note = T("该位置也将用于下次导入，已有应用不移动。", 12, gray);
        note.Margin = new Thickness(0, 6, 0, 18); Put("Modal", note);
        var confirm = B("确认导入", () => Work("正在导入", async () =>
        {
            try
            {
                await catalog.ImportAsync(file, root);
                catalog.Set("root", root);
                page = 0; selected = null; F<TextBox>("Search").Clear();
            }
            finally { Reload(); }
        }));
        confirm.Foreground = C(blue);
        Put("Modal", H(B("取消", Close), confirm));
    }
    void Toggle(Item a, bool startOnly = false)
    {
        if (testing || busy) return;
        if (a.pkg.State != "ready") { Details(a); return; }
        if (a.live && startOnly) { Details(a); return; }
        bool stop = a.live;
        if (stop && MessageBox.Show(w, "将结束此沙盒内的全部进程。请先保存工作。", "停止 " + a.name,
           MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        Work((stop ? "正在停止 " : "正在启动 ") + a.name, async () =>
        {
            var engine = new Sandboxie();
            if (stop) await engine.StopAsync(a.pkg); else await engine.LaunchAsync(a.pkg);
            await ReadStatus(a);
        });
    }
    void Remove(Item a)
    {
        var p = a.pkg;
        if (MessageBox.Show(w, "将停止该沙盒，并永久删除其程序、设置及沙盒内保存的文件。\n\n" + p.DirectoryPath +
            "\n\n原 ZIP 和其他应用不受影响。请先备份重要文件。", "卸载 " + a.name,
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Work("正在卸载", async () =>
        {
            try { await catalog.RemoveAsync(p); }
            finally { Reload(); Store(); }
        });
    }
    void EmptyLibrary()
    {
        var center = new StackPanel { Margin = new Thickness(0, 64, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var icon = I("\uE8B7", 36); icon.Foreground = C(blue); icon.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(icon);
        var t = T("拖入 ZIP，添加第一个应用", 19, ink, true);
        t.Margin = new Thickness(0, 16, 0, 9); center.Children.Add(t);
        var note = T("程序与运行数据分别保存，导入后再手动启动。", 13, gray);
        center.Children.Add(note);
        foreach (FrameworkElement e in center.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
        Put("Rows", center);
    }
}
