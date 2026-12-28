using System.Text.Json;

namespace AppBox.Core;

public sealed partial class Sandboxie
{
    internal Task<bool> PointsTo(Package p) => OwnsBox(p);
    internal async Task<bool> Exists(Package p) => (await Ini("query", p.Id)).Length != 0;
}

public sealed partial class Catalog
{
    // Persist intent before changing the live path. Recovery never deletes either copy.
    const string JournalKey = "storage-transition";
    record Transition(Package? Before, Package After, string? Previous);
    public bool NeedsRecovery => !string.IsNullOrEmpty(Get(JournalKey));
    void BeginTransition(Package? before, Package after, string? previous)
    {
        if (NeedsRecovery) throw new IOException("请先在「备份与恢复」中检查上次中断的操作。");
        Set(JournalKey, JsonSerializer.Serialize(new Transition(before, after, previous)));
    }
    void EndTransition() => Set(JournalKey, "");

    public async Task RepairAsync()
    {
        if (!NeedsRecovery) return;
        var journal = JsonSerializer.Deserialize<Transition>(Get(JournalKey)!) ?? throw new IOException("无法读取中断记录。");
        var (before, after, previous) = journal;
        after.Check();
        before?.Check();
        if (after.Native || before?.Native == true || before != null && before.Id != after.Id)
            throw new IOException("中断记录归属不匹配。");
        var current = All().SingleOrDefault(x => x.Id == after.Id);
        if (current != before && current != after) throw new IOException("应用记录已变化，请检查存储目录。");
        var engine = new Sandboxie();
        if (previous == null)
        {
            // Interrupted migration. Prefer the directory already configured in Sandboxie.
            if (before == null) throw new IOException("缺少迁移前的应用记录。");
            var chosen = await engine.PointsTo(after) ? after : before;
            Storage.Owned(chosen);
            await engine.Idle(chosen);
            if (!File.Exists(chosen.Exe)) throw new IOException("未找到应用入口。");
            Write(chosen);
        }
        else
        {
            var prefix = after.DirectoryPath + ".previous-";
            if (!previous.StartsWith(prefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(previous[prefix.Length..], "N", out _)) throw new IOException("无效的恢复目录。");
            Package.CheckPath(previous);
            if (!Directory.Exists(after.DirectoryPath) && before != null && Directory.Exists(previous))
            {
                if (File.ReadAllText(Path.Combine(previous, ".owner")) != before.Id) throw new IOException("原目录不匹配。");
                Directory.Move(previous, before.DirectoryPath);
            }
            if (Directory.Exists(after.DirectoryPath))
            {
                var actual = ReadPackage(Manifest(after));
                if (actual != before && actual != after) throw new IOException("清单不匹配，已保留新旧目录。");
                Storage.Owned(actual);
                await engine.Attach(actual);
                Write(actual);
            }
            else if (before != null) throw new IOException("未找到原应用，已保留中断记录。");
        }
        EndTransition();
    }
}
