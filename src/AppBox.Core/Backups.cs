using System.Text.Json;
using System.Xml.Linq;

namespace AppBox.Core;

public record BackupIndex(int Format, Package[] Apps, string? Library, Dictionary<string,string> Hashes);

public sealed partial class Sandboxie
{
    internal async Task<bool> Attach(Package p)
    {
        if ((await Ini("query", p.Id)).Length > 0)
        {
            await Idle(p);
            await VerifyMode(p);
            return false;
        }
        try { await CreateAsync(p); return true; }
        catch { if (await OwnsBox(p)) await DetachAsync(p); throw; }
    }
}

public sealed partial class Catalog
{
    const string Index = "AppBox.backup.json";
    static string Manifest(Package p) => Path.Combine(p.DirectoryPath, "manifest.json");

    static Dictionary<string,string> Hashes(string root)
    {
        string folder = Path.Combine(root, "Apps");
        return Storage.Files(folder).ToDictionary(x => Path.GetRelativePath(root, x.FullName),
            x => Storage.Digest(x.FullName), StringComparer.OrdinalIgnoreCase);
    }
    static Package ReadPackage(string file) =>
        JsonSerializer.Deserialize<Package>(File.ReadAllText(file)) ?? throw new InvalidDataException("无法读取应用清单。");

    public async Task<string> BackupAsync(string destination, Package? single = null)
    {
        destination = Path.GetFullPath(destination);
        Storage.NewLocation(destination);
        Package[] apps = single == null ? All().ToArray() : [single];
        if (apps.Length == 0) throw new IOException("应用库为空。");
        foreach (var p in apps.Where(a => !a.Native)) await Idle(p);
        string folder = Path.Combine(destination, $"AppBox-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        string library = Get("library") ?? "";
        if (single != null && library != "")
        {
            var xml = XElement.Parse(library);
            xml.Elements("app").Where(e => (string?)e.Attribute("id") != single.Id).Remove();
            library = xml.ToString(SaveOptions.DisableFormatting);
        }
        return await Task.Run(() =>
        {
            var stage = folder + ".partial";
            if (Path.Exists(stage)) throw new IOException("备份目录已存在。");
            Directory.CreateDirectory(stage);
            try
            {
                foreach (var p in apps.Where(a => !a.Native))
                {
                    var copy = p with { Root = stage };
                    if (Storage.Under(stage, p.DirectoryPath)) throw new IOException("请选择独立备份目录。");
                    Storage.CopyTree(p.ProgramPath, copy.ProgramPath);
                    Storage.CopyTree(p.Box, copy.Box);
                    File.WriteAllText(Path.Combine(copy.DirectoryPath, ".owner"), p.Id);
                    File.WriteAllText(Manifest(copy), JsonSerializer.Serialize(p));
                }
                var index = new BackupIndex(1, apps, library, Hashes(stage));
                File.WriteAllText(Path.Combine(stage, Index), JsonSerializer.Serialize(index));
                Directory.Move(stage, folder);
                return folder;
            }
            finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
        });
    }

    public static BackupIndex InspectBackup(string folder)
    {
        Package.CheckPath(folder);
        var index = JsonSerializer.Deserialize<BackupIndex>(File.ReadAllText(Path.Combine(folder, Index)));
        if (index is not { Format: 1, Apps.Length: > 0, Hashes: not null } ||
            index.Apps.Select(p => p.Id).Distinct().Count() != index.Apps.Length)
            throw new InvalidDataException("不支持的备份格式。");
        foreach (var p in index.Apps)
        {
            if (p.State != "ready" || string.IsNullOrWhiteSpace(p.Name)) throw new InvalidDataException("备份记录无效。");
            p.Check();
        }
        return index;
    }

    static void VerifyBackup(string folder, BackupIndex index)
    {
        var actual = Hashes(folder);
        if (actual.Count != index.Hashes.Count || index.Hashes.Any(k => !actual.TryGetValue(k.Key, out var value) || value != k.Value))
            throw new IOException("备份文件校验失败，已停止恢复。");
        foreach (var p in index.Apps.Where(a => !a.Native))
        {
            var copy = p with { Root = folder };
            Storage.Owned(copy);
            if (!File.Exists(copy.Exe) || ReadPackage(Manifest(copy)) != p) throw new IOException("备份与清单不一致。");
        }
    }

    void MergeLibrary(BackupIndex index)
    {
        if (string.IsNullOrEmpty(index.Library)) return;
        var saved = XElement.Parse(index.Library);
        var current = XElement.Parse(Get("library") ?? "<library/>");
        foreach (var group in saved.Elements("group"))
            if (!current.Elements("group").Any(g => (string?)g.Attribute("id") == (string?)group.Attribute("id")))
                current.Add(new XElement(group));
        foreach (var app in saved.Elements("app"))
        {
            var id = (string?)app.Attribute("id");
            if (!index.Apps.Any(p => p.Id == id)) continue;
            current.Elements("app").Where(x => (string?)x.Attribute("id") == id).Remove();
            current.Add(new XElement(app));
        }
        Set("library", current.ToString(SaveOptions.DisableFormatting));
    }

    public async Task<int> RestoreAsync(string folder, string root, bool replace = false)
    {
        if (NeedsRecovery) throw new IOException("请先修复中断的存储操作。");
        folder = Path.GetFullPath(folder);
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Storage.NewLocation(root);
        var index = InspectBackup(folder);
        await Task.Run(() => VerifyBackup(folder, index));
        if (!string.IsNullOrEmpty(index.Library)) _ = XElement.Parse(index.Library);
        var existing = All().ToDictionary(p => p.Id);
        foreach (var p in index.Apps)
        {
            if (existing.TryGetValue(p.Id, out var current))
            {
                if (current.Native && p.Native && current.Exe == p.Exe) continue;
                if (!replace || p.Native || current.Native || current.Kind != p.Kind)
                    throw new IOException("存在同名记录，请先核对冲突或选择覆盖恢复。");
                await Idle(current);
            }
            else if (!p.Native && Path.Exists((p with { Root = root }).DirectoryPath))
                throw new IOException("目标目录已存在。请扫描原目录或选择其他位置。");
        }
        int restored = 0;
        foreach (var p in index.Apps)
        {
            if (p.Native)
            {
                if (!existing.ContainsKey(p.Id) && !All().Any(x => x.Native && x.Exe.Equals(p.Exe, StringComparison.OrdinalIgnoreCase)))
                {
                    if (File.Exists(p.Exe)) Imports.ValidateNative(p.Exe);
                    Write(p);
                }
            }
            else
            {
                existing.TryGetValue(p.Id, out var old);
                var next = p with { Root = old?.Root ?? root, Compatible = old?.Compatible ?? false };
                await RestoreOne(p, p with { Root = folder }, next, old);
            }
            restored++;
        }
        MergeLibrary(index);
        return restored;
    }

    async Task RestoreOne(Package original, Package source, Package next, Package? old)
    {
        next.Check();
        string target = next.DirectoryPath;
        if (Storage.Under(source.DirectoryPath, target) || Storage.Under(target, source.DirectoryPath) ||
            source.DirectoryPath.Equals(target, StringComparison.OrdinalIgnoreCase)) throw new IOException("备份与目标目录重叠。");
        var stage = target + ".restoring-" + Guid.NewGuid().ToString("N");
        var previous = target + ".previous-" + Guid.NewGuid().ToString("N");
        var engine = new Sandboxie();
        bool swapped = false, attached = false, started = false;
        try
        {
            await Task.Run(() => Storage.CopyTree(source.DirectoryPath, stage));
            // Prepare the new manifest before swapping so an interrupted operation is identifiable.
            Storage.Remap(original, next, Path.Combine(stage, "sandbox"));
            File.WriteAllText(Path.Combine(stage, "manifest.json"), JsonSerializer.Serialize(next));
            if (old != null) await Idle(old);
            BeginTransition(old, next, previous);
            started = true;
            if (old != null)
            {
                Directory.Move(target, previous);
            }
            Directory.Move(stage, target);
            swapped = true;
            Storage.Owned(next);
            attached = await engine.Attach(next);
            Write(next);
        }
        catch
        {
            if (attached) await engine.DetachAsync(next);
            if (swapped) Directory.Move(target, stage);
            if (Directory.Exists(previous)) Directory.Move(previous, target);
            if (started) EndTransition();
            throw;
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
        EndTransition();
        // Keep the displaced directory for manual recovery, outside the live app name.
    }

    public async Task<int> RebuildAsync(string root)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Storage.NewLocation(root);
        if (NeedsRecovery) throw new IOException("请先修复中断的存储操作。");
        if (File.Exists(Path.Combine(root, Index))) throw new IOException("备份目录请使用恢复功能。");
        var apps = Path.Combine(root, "Apps");
        Package.CheckPath(apps);
        var engine = new Sandboxie();
        int count = 0;
        foreach (var dir in Directory.EnumerateDirectories(apps, "AppBox*"))
        {
            Package.CheckPath(dir);
            var file = Path.Combine(dir, "manifest.json");
            if (!File.Exists(file)) continue;
            var saved = ReadPackage(file);
            if (saved.Native || Path.GetFileName(dir) != saved.Id || All().Any(a => a.Id == saved.Id)) continue;
            var p = saved with { Root = root, Compatible = false };
            Storage.Owned(p);
            if (!File.Exists(p.Exe)) throw new IOException("入口缺失：" + p.Name);
            if (saved.Compatible && await engine.Exists(p)) p = p with { Compatible = true };
            bool created = await engine.Attach(p);
            try
            {
                Storage.Remap(saved, p);
                Storage.WriteManifest(p);
                Write(p);
            }
            catch { if (created) await engine.DetachAsync(p); throw; }
            count++;
        }
        return count;
    }
}
