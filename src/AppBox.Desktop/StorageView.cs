using AppBox.Core;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

partial class Demo
{
    bool Confirm(string title, string message) => MessageBox.Show(w, message, title,
        MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK;
    string Folder(string title)
    {
        var picker = new OpenFolderDialog { Title = title };
        return picker.ShowDialog(w) == true ? picker.FolderName : null;
    }
    void Section(string label)
    {
        var heading = T(label, 12, gray, true);
        heading.Margin = new Thickness(0, 12, 0, 6);
        Put("Modal", heading);
    }
    void OpenFolder(string path)
    {
        try
        {
            if (!Directory.Exists(path)) throw new IOException("尚未生成此目录。");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { ArgumentList = { path } });
        }
        catch (Exception e) { Dialog("无法打开", e.Message); }
    }
    void FilesPanel(Item a)
    {
        var p = a.pkg;
        Dialog(a.name, $"程序   {Human(a.programBytes)}      数据   {Human(a.dataBytes)}      缓存   {Human(a.cacheBytes)}");
        Put("Modal", H(B("程序文件", () => Browse(a, p.Installed ? Path.GetDirectoryName(p.Exe) : p.ProgramPath)),
            B("沙盒数据", () => Browse(a, p.Box)), B("下载目录", () => Browse(a, Storage.Downloads(p)))));
        if (a.live) { Section("请先停止应用，再清理、传输或迁移文件。"); return; }
        Section("文件共享 · 复制文件，不覆盖同名文件");
        var saved = catalog.Get("downloads." + p.Id);
        if (string.IsNullOrEmpty(saved)) saved = null;
        Put("Modal", H(B("送入下载目录", () =>
        {
            var picker = new OpenFileDialog { Title = "复制到沙盒下载目录" };
            if (picker.ShowDialog(w) == true) Work("复制文件", () => catalog.TransferAsync(p, picker.FileName, "", true));
        }), B("导出文件", () =>
        {
            if (!Directory.Exists(p.Box)) { Dialog("暂无数据", "请先运行应用。"); return; }
            var picker = new OpenFileDialog { InitialDirectory = p.Box, Title = "选择沙盒内的文件" };
            if (picker.ShowDialog(w) == true && Folder("选择导出目录") is string dir)
                Work("导出文件", () => catalog.TransferAsync(p, picker.FileName, dir, false));
        }), B(saved == null ? "映射下载目录" : "更改映射", () =>
        {
            if (Folder("选择下载导出目录并立即同步") is string dir) SyncDownloads(p, dir);
        })));
        if (saved != null)
        {
            var path = T(saved, 12, gray); path.MaxWidth = 230; path.ToolTip = Tip(saved);
            Put("Modal", H(path, B("同步下载", () => SyncDownloads(p, saved)),
                B("取消映射", () => { catalog.Set("downloads." + p.Id, ""); FilesPanel(a); })));
        }
        Section("存储管理");
        var clean = B("清理缓存  " + Human(a.cacheBytes), () => Work("清理缓存", () => catalog.CleanCacheAsync(p)));
        clean.IsEnabled = a.cacheBytes > 0;
        clean.ToolTip = Tip("只清理已识别的浏览器缓存文件");
        var reset = B("重置数据", () =>
        {
            if (Confirm("重置 " + a.name, "永久删除此应用沙盒内的设置、登录状态和下载文件。请先导出重要数据。"))
                Work("重置数据", () => catalog.ResetAsync(p));
        });
        reset.Foreground = C("#E85D65");
        reset.IsEnabled = !p.Installed;
        var move = B("迁移应用", () =>
        {
            if (Folder("选择新的应用存储根目录") is not string dir ||
                !Confirm("迁移 " + a.name, "复制并校验后，切换沙盒目录并删除旧副本。\n\n" + dir)) return;
            Work("复制并校验文件", async () =>
            {
                try { await catalog.MoveAsync(p, dir); }
                finally { Reload(); }
            });
        });
        Put("Modal", H(clean, move, reset));
        if (p.Installed) Section("程序安装在沙盒内，无法单独重置数据。");
    }
    void SyncDownloads(Package p, string dir) => Work("同步下载", async () =>
    {
        int count = await catalog.ExportDownloadsAsync(p, dir);
        MessageBox.Show(w, $"已导出 {count} 个新文件，同名和未完成的文件已跳过。", "同步下载");
    });

    void Browse(Item a, string root, string directory = null, int skip = 0)
    {
        directory ??= root;
        try
        {
            var current = new DirectoryInfo(directory);
            if (!current.Exists) { Dialog("目录尚未生成", "应用写入文件后即可浏览。"); Put("Modal", B("返回", () => FilesPanel(a))); return; }
            for (var d = current; d != null; d = d.Parent)
                if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("不支持浏览链接目录。");
            Dialog("文件浏览", directory);
            var desc = (TextBlock)F<StackPanel>("Modal").Children[1];
            desc.ToolTip = Tip(directory);
            var pageItems = current.EnumerateFileSystemInfos().Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .Skip(skip).Take(51).ToArray();
            var controls = H(B("返回", () =>
            {
                if (directory == root) FilesPanel(a);
                else Browse(a, root, current.Parent.FullName);
            }), B("在资源管理器中打开", () => OpenFolder(directory)));
            if (skip > 0) controls.Children.Add(B("上一页", () => Browse(a, root, directory, skip - 50)));
            if (pageItems.Length > 50) controls.Children.Add(B("下一页", () => Browse(a, root, directory, skip + 50)));
            Put("Modal", controls);
            var list = new StackPanel();
            if (pageItems.Length == 0) list.Children.Add(T("此目录为空", 13, gray));
            foreach (var f in pageItems.Take(50).OrderByDescending(x => x is DirectoryInfo).ThenBy(x => x.Name))
            {
                var row = new DockPanel { Height = 34 };
                var icon = I(f is DirectoryInfo ? "\uE8B7" : "\uE8A5", 15);
                icon.Foreground = C(blue); icon.Margin = new Thickness(8, 0, 9, 0);
                row.Children.Add(icon);
                if (f is FileInfo file)
                {
                    if (!a.live && StoragePathInBox(f.FullName, a.pkg.Box))
                    {
                        var export = B("导出", () =>
                        {
                            if (Folder("选择导出目录") is string dir)
                                Work("导出文件", () => catalog.TransferAsync(a.pkg, file.FullName, dir, false));
                        });
                        DockPanel.SetDock(export, Dock.Right);
                        row.Children.Add(export);
                    }
                    var size = T(Human(file.Length), 12, gray); DockPanel.SetDock(size, Dock.Right); row.Children.Add(size);
                    var name = T(file.Name, 13); name.ToolTip = Tip(file.Name); row.Children.Add(name);
                }
                else
                {
                    var child = B(T(f.Name, 13), () => Browse(a, root, f.FullName));
                    child.HorizontalContentAlignment = HorizontalAlignment.Left;
                    child.Padding = new Thickness(0);
                    row.Children.Add(child);
                }
                list.Children.Add(row);
            }
            Put("Modal", new ScrollViewer { Content = list, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }
        catch (Exception ex) { Dialog("无法读取目录", ex.Message); }
    }
    static bool StoragePathInBox(string path, string box) => path.StartsWith(box + "\\", StringComparison.OrdinalIgnoreCase);

    void CleanStopped()
    {
        var targets = apps.Where(a => a.pkg is { Native: false, State: "ready" } && !a.live && a.issue == null && a.cacheBytes > 0).ToArray();
        if (targets.Length == 0) { Dialog("暂无可清缓存", "只清理已停止应用中匹配浏览器缓存规则的文件。"); return; }
        Work("正在清理缓存", async () =>
        {
            long total = 0;
            foreach (var a in targets) total += await catalog.CleanCacheAsync(a.pkg);
            MessageBox.Show(w, $"已清理 {targets.Length} 个应用，共 {Human(total)}。", "空间分析");
        });
    }
}
