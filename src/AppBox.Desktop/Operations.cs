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
        double programs = apps.Sum(a => a.programBytes), data = apps.Sum(a => a.dataBytes), cache = apps.Sum(a => a.cacheBytes);
        var parts = F<Grid>("Usage");
        parts.ColumnDefinitions[0].Width = new GridLength(programs, GridUnitType.Star);
        parts.ColumnDefinitions[1].Width = new GridLength(data, GridUnitType.Star);
        parts.ColumnDefinitions[2].Width = new GridLength(cache, GridUnitType.Star);
        F<TextBlock>("Total").Text = Human(programs + data + cache);
        F<StackPanel>("Legend").Children.Clear();
        int j = 0;
        foreach (var label in new[] { "程序  " + Human(programs), "数据  " + Human(data), "缓存  " + Human(cache) })
            Put("Legend", H(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = C(new[] { "#8A80D4", "#81B6B9", "#D9A677" }[j++]), Margin = new Thickness(0, 0, 6, 0) }, T(label + "      ", 12, "#55566A")));
        if (page == 4)
        {
            var clean = B("清理已停止应用的缓存", CleanStopped);
            clean.Foreground = C(blue);
            clean.FontSize = 12;
            clean.Padding = new Thickness(6, 0, 6, 0);
            Put("Legend", clean);
        }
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
        ConnectWindows();
        w.SourceInitialized += (_, _) => HookQuickActions();
        w.Activated += (s, e) => CheckStatus(false);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        timer.Tick += (s, e) => { if (w.IsActive) CheckStatus(false); };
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
            if (int.TryParse(catalog.Get("uses." + p.Id), out int uses)) apps.Last().uses = uses;
            apps.Last().issue = p.State == "ready" ? "检查中" : "待清理";
        }
        LoadLibrary();
    }
    async Task<bool> ReadStatus(Item a, bool measure = true)
    {
        var previous = (a.live, a.size, a.issue, a.dataBytes, a.cacheBytes);
        var p = a.pkg;
        try
        {
            if (measure || a.issue != null || DateTime.UtcNow - a.measured > TimeSpan.FromMinutes(1))
            {
                var bytes = await Task.Run(() => Storage.Usage(p));
                a.measured = DateTime.UtcNow;
                a.programBytes = bytes.Program;
                a.dataBytes = bytes.Data;
                a.cacheBytes = bytes.Cache;
                a.size = a.programBytes + a.dataBytes + a.cacheBytes;
            }
            if (p.State != "ready") a.issue = "待清理";
            else if (!File.Exists(p.Exe)) a.issue = "入口缺失";
            else { a.live = p.Native ? await Task.Run(() => Imports.Running(p)) : await new Sandboxie().ActiveAsync(p); a.issue = null; }
        }
        catch (Exception) { a.issue = "状态未知"; }
        return previous != (a.live, a.size, a.issue, a.dataBytes, a.cacheBytes);
    }
    async void CheckStatus(bool measure = true)
    {
        if (busy || checking || testing) return;
        checking = true;
        try
        {
            bool changed = false;
            foreach (var a in apps.ToArray())
            {
                if (busy) break;
                changed |= await ReadStatus(a, measure);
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
        catch (OperationCanceledException) { Close(); }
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
    void PickSource()
    {
        if (busy) return;
        Dialog("添加应用", "选择应用来源。沙盒应用与原生应用可在同一列表管理。");
        void Option(string glyph, string name, string hint, Action click)
        {
            var label = new StackPanel();
            label.Children.Add(T(name, 15, ink, true));
            var note = T(hint, 12, gray);
            note.Margin = new Thickness(0, 4, 0, 0);
            label.Children.Add(note);
            var row = new DockPanel();
            var icon = I(glyph, 19);
            icon.Foreground = C(blue);
            icon.Margin = new Thickness(0, 0, 14, 0);
            var next = I("\uE76C", 12);
            next.Foreground = C(gray);
            DockPanel.SetDock(next, Dock.Right);
            row.Children.Add(next);
            row.Children.Add(icon);
            row.Children.Add(label);
            var button = B(row, click);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            button.Padding = new Thickness(14, 10, 14, 10);
            button.Margin = new Thickness(0, 2, 0, 2);
            Put("Modal", button);
        }
        Option("\uE8B7", "便携应用", "解压 ZIP 或复制已有目录，保留源文件", () =>
        {
            Dialog("导入便携应用", "保留源文件，导入后手动启动。");
            Put("Modal", H(B("选择 ZIP", () => PickFile("ZIP 压缩包|*.zip")), B("选择目录", () =>
            {
                var folder = new OpenFolderDialog { Title = "选择便携应用目录" };
                if (folder.ShowDialog(w) == true) Import(folder.FolderName);
            })));
        });
        Option("\uE896", "沙盒安装", "运行 EXE 安装向导，或导入 MSI 文件", () => PickFile("安装程序|*.exe;*.msi"));
        Option("\uECAA", "已安装应用", "登记主程序 EXE，在 Windows 中直接运行", () => PickFile("主程序|*.exe", true));
    }

    void PickFile(string filter, bool native = false)
    {
        var picker = new OpenFileDialog { Filter = filter, Title = native ? "选择已安装的主程序" : "选择应用文件" };
        if (picker.ShowDialog(w) != true) return;
        if (!native) { Import(picker.FileName); return; }
        Dialog("登记原生应用", picker.FileName + "\n\n启动时不经过沙盒。移除记录不会删除文件或停止进程。");
        ((TextBlock)F<StackPanel>("Modal").Children[1]).TextWrapping = TextWrapping.Wrap;
        Put("Modal", H(B("取消", Close), B("确认登记", () => Work("正在登记", () =>
        {
            catalog.RegisterNative(picker.FileName);
            page = 0; selected = null; F<TextBox>("Search").Clear(); Reload();
            return Task.CompletedTask;
        }))));
    }

    Task<string> ChooseEntry(IReadOnlyList<string> entries)
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dialog("选择主程序", "发现多个入口，已按匹配度排序。取消会撤销此次导入。");
        F<Border>("Panel").IsEnabled = true;
        F<StackPanel>("Modal").Children[0].IsEnabled = false;
        var choices = new StackPanel();
        foreach (string entry in entries)
        {
            var button = B(T(entry), () => result.TrySetResult(entry));
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.ToolTip = Tip(entry);
            choices.Children.Add(button);
        }
        Put("Modal", new ScrollViewer { Content = choices, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Put("Modal", B("取消导入", () => result.TrySetResult(null)));
        return result.Task;
    }

    void Import(string file, bool wizard = false)
    {
        string kind;
        try { kind = Imports.Kind(file); }
        catch (Exception ex) { Dialog("无法导入", ex.Message); return; }
        if (kind == "msi" && !wizard)
        {
            Dialog("导入 MSI", "优先提取内嵌 CAB 文件，创建独立沙盒。不会运行安装脚本。\n需要注册组件的应用可尝试沙盒向导，部分系统无法启动安装服务。");
            ((TextBlock)F<StackPanel>("Modal").Children[1]).TextWrapping = TextWrapping.Wrap;
            Put("Modal", H(B("提取文件", () => ImportConfirmed(file, "payload")), B("尝试沙盒向导", () => Import(file, true))));
            return;
        }
        ImportConfirmed(file, kind);
    }
    void ImportConfirmed(string file, string kind)
    {
        bool installer = kind is "exe" or "msi";
        string root = RootPath;
        Dialog(installer ? "沙盒安装 · " + kind.ToUpperInvariant() : "导入便携应用",
            Path.GetFileName(file) + "\n\n" + (installer ?
            "确认后将在独立沙盒中运行安装向导。请仅运行可信安装包，完成时取消勾选自动启动。需要驱动或管理员权限的安装可能失败。" :
            "导入只复制或解压文件并创建沙盒，源文件保留。"));
        ((TextBlock)F<StackPanel>("Modal").Children[1]).TextWrapping = TextWrapping.Wrap;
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
        var confirm = B(installer ? "运行安装向导" : "确认导入", () => Work(installer ? "正在沙盒内安装" : "正在导入", async () =>
        {
            try
            {
                using var cancel = new CancellationTokenSource();
                var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                if (installer)
                {
                    F<Border>("Panel").IsEnabled = true;
                    var modal = F<StackPanel>("Modal");
                    modal.Children[0].IsEnabled = false;
                    ((TextBlock)modal.Children[1]).Text = "请完成安装向导。若完成后仍有后台进程，可停止沙盒并识别入口。";
                    Put("Modal", H(B("取消安装并清理", () => { F<Border>("Panel").IsEnabled = false; cancel.Cancel(); }),
                        B("已安装，停止并识别", () => finish.TrySetResult())));
                }
                await catalog.ImportAsync(file, root, cancel.Token, ChooseEntry, finish.Task,
                    extractMsi: kind == "payload", expectedKind: kind);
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
        if (a.pkg.Native)
        {
            if (a.live) { Details(a); return; }
            Work("正在启动 " + a.name, async () => { Imports.LaunchNative(a.pkg); catalog.Set("uses." + a.pkg.Id, (++a.uses).ToString()); await ReadStatus(a); });
            return;
        }
        if (a.live && startOnly) { Details(a); return; }
        bool stop = a.live;
        if (stop && MessageBox.Show(w, "将结束此沙盒内的全部进程。请先保存工作。", "停止 " + a.name,
           MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        Work((stop ? "正在停止 " : "正在启动 ") + a.name, async () =>
        {
            var engine = new Sandboxie();
            if (stop) await engine.StopAsync(a.pkg); else { await engine.LaunchAsync(a.pkg); catalog.Set("uses." + a.pkg.Id, (++a.uses).ToString()); }
            await ReadStatus(a);
        });
    }
    void Remove(Item a)
    {
        var p = a.pkg;
        if (MessageBox.Show(w, p.Native ? "仅移除登记记录，原程序和数据将保留。" : "将停止该沙盒，并永久删除其程序、设置及沙盒内保存的文件。\n\n" + p.DirectoryPath +
            "\n\n请先备份重要文件。", (p.Native ? "移除 " : "卸载 ") + a.name,
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Work(p.Native ? "正在移除" : "正在卸载", async () =>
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
        var t = T("拖入压缩包、便携目录或安装包", 19, ink, true);
        t.Margin = new Thickness(0, 16, 0, 9); center.Children.Add(t);
        var note = T("也可点「添加应用」登记已安装的主程序。", 13, gray);
        center.Children.Add(note);
        foreach (FrameworkElement e in center.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
        Put("Rows", center);
    }
}
