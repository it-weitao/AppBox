using AppBox.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;

partial class Demo
{
    void BackupCenter()
    {
        Dialog("备份与恢复", "请先停止托管应用。备份包含程序和沙盒内的个人文件，请妥善保存。\n原生应用仅备份登记信息。");
        ((TextBlock)F<StackPanel>("Modal").Children[1]).TextWrapping = TextWrapping.Wrap;
        if (catalog.NeedsRecovery)
        {
            Put("Modal", B("检查并修复中断的迁移或恢复", () => Work("核对存储位置", async () =>
            {
                await catalog.RepairAsync();
                Reload();
                MessageBox.Show(w, "已完成核对。额外副本已保留，请检查存储目录。", "恢复");
            })));
            return;
        }
        Put("Modal", H(B("备份全部应用", () => SaveBackup(null)), B("从备份恢复", () => RestoreBackup(null))));
        Section("重装系统后");
        Put("Modal", B("扫描原存储根目录，重建应用库", () =>
        {
            if (Folder("选择包含 Apps 的原目录") is not string root ||
                !Confirm("重建应用库", "只扫描自己信任的存储目录。将登记已有应用并补建缺失的标准沙盒，不会启动应用。")) return;
            Work("读取清单并重建沙盒", async () =>
            {
                try
                {
                    int count = await catalog.RebuildAsync(root);
                    if (count > 0) catalog.Set("root", root);
                    MessageBox.Show(w, $"已重建 {count} 个应用。", "应用库");
                }
                finally { Reload(); }
            });
        }));
    }
    void SaveBackup(Package p)
    {
        if (Folder("选择备份存放位置") is not string dir) return;
        Work("备份并校验文件", async () =>
        {
            var saved = await catalog.BackupAsync(dir, p);
            MessageBox.Show(w, "备份完成，请保存整个文件夹。\n\n" + saved, "备份完成");
        });
    }
    void RestoreBackup(string folder)
    {
        folder ??= Folder("选择含 AppBox.backup.json 的备份文件夹");
        if (folder == null) return;
        try
        {
            var info = Catalog.InspectBackup(folder);
            bool conflicts = info.Apps.Any(p => !p.Native && apps.Any(a => a.pkg.Id == p.Id));
            string target = RootPath;
            if (info.Apps.Any(p => !p.Native && !apps.Any(a => a.pkg.Id == p.Id)))
                target = Folder("选择恢复到的应用存储根目录");
            if (target == null || !Confirm("恢复备份", $"将恢复 {info.Apps.Length} 个应用。仅使用自己创建的备份。\n\n" +
                string.Join("\n", info.Apps.Take(6).Select(a => a.Name)) +
                (conflicts ? "\n\n已有应用将回到备份时的状态，旧副本保留在原目录旁的 .previous- 目录。" : ""))) return;
            Work("校验并恢复", async () =>
            {
                try
                {
                    int count = await catalog.RestoreAsync(folder, target, conflicts);
                    MessageBox.Show(w, $"已处理 {count} 个应用。原生应用需要原程序仍在本机。", "恢复完成");
                }
                finally { Reload(); }
            });
        }
        catch (Exception ex) { Dialog("无法读取备份", ex.Message); }
    }
    void Snapshots(Package p)
    {
        string root = Path.Combine(p.Root, "Snapshots", p.Id);
        Dialog("快照 · " + p.Name, "快照保留程序和沙盒数据。卸载应用不会自动删除快照。");
        Put("Modal", H(B("创建快照", () => Work("保存快照", async () =>
        {
            await catalog.BackupAsync(root, p);
            MessageBox.Show(w, "已创建快照。", "AppBox");
        })), B("导出应用", () => SaveBackup(p)), B("打开快照目录", () => OpenFolder(root))));
        try
        {
            if (!Directory.Exists(root)) return;
            var rows = new StackPanel();
            foreach (var dir in Directory.EnumerateDirectories(root, "AppBox-*").OrderDescending())
            {
                if (!File.Exists(Path.Combine(dir, "AppBox.backup.json"))) continue;
                var row = B($"{Directory.GetCreationTime(dir):yyyy-MM-dd  HH:mm:ss}      恢复此快照", () => RestoreBackup(dir));
                row.HorizontalContentAlignment = HorizontalAlignment.Left;
                rows.Children.Add(row);
            }
            Put("Modal", new ScrollViewer { MaxHeight = 240, Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }
        catch (Exception ex) { Dialog("无法读取快照", ex.Message); }
    }
}
