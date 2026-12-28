using Microsoft.Data.Sqlite;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AppBox.Core;

public record Package(string Id, string Root, string Entry, string Name, string Version, string State, string Kind = "portable", bool Compatible = false)
{
    public bool Native => Kind == "native";
    public bool Installed => Kind is "exe" or "msi";
    public string DirectoryPath => Path.Combine(Root, "Apps", Id);
    public string ProgramPath => Path.Combine(DirectoryPath, "program");
    public string Box => Path.Combine(DirectoryPath, "sandbox");
    public string Exe => Native ? Entry : Path.Combine(Installed ? Box : ProgramPath, Entry);
    public string LaunchPath => Installed ? Imports.VirtualPath(Entry) : Exe;
    public void Check()
    {
        if (Native)
        {
            if (!Regex.IsMatch(Id, @"\AAppBox[0-9a-f]{24}\z") || Root != "" || Compatible ||
                !Imports.LocalExe(Entry)) throw new InvalidDataException("原生入口不合法。");
            return;
        }
        if (Kind is not ("portable" or "folder" or "exe" or "msi" or "payload") || !Regex.IsMatch(Id, @"\AAppBox[0-9a-f]{24}\z") || !Path.IsPathFullyQualified(Root)
            || !Path.GetFullPath(Exe).StartsWith((Installed ? Box : ProgramPath) + "\\", StringComparison.OrdinalIgnoreCase)
            || Path.IsPathRooted(Entry) || !Entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("应用记录不合法。");
        CheckPath(DirectoryPath);
    }
    internal static void CheckPath(string path)
    {
        for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("目录包含链接，已停止操作。");
    }
    public (long Program, long Data) Measure()
    {
        Check();
        if (Native) return (0, 0);
        static long Bytes(string dir)
        {
            CheckPath(dir);
            if (!Directory.Exists(dir)) return 0;
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            return new DirectoryInfo(dir).EnumerateFiles("*", options).Sum(f => f.Length);
        }
        return (Bytes(ProgramPath), Bytes(Box));
    }
}

public sealed partial class Catalog : IDisposable
{
    static Catalog() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    readonly SqliteConnection db;
    public Catalog(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS packages(
                id TEXT PRIMARY KEY, root TEXT NOT NULL, entry TEXT NOT NULL,
                name TEXT NOT NULL, version TEXT NOT NULL, state TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS preferences(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """;
        cmd.ExecuteNonQuery();
        using var migration = db.BeginTransaction();
        cmd.Transaction = migration;
        foreach (var (column, definition) in new[] { ("kind", "TEXT NOT NULL DEFAULT 'portable'"), ("compatible", "INTEGER NOT NULL DEFAULT 0") })
        {
            cmd.CommandText = $"SELECT count(*) FROM pragma_table_info('packages') WHERE name='{column}'";
            if ((long)cmd.ExecuteScalar()! != 0) continue;
            cmd.CommandText = $"ALTER TABLE packages ADD COLUMN {column} {definition}";
            cmd.ExecuteNonQuery();
        }
        migration.Commit();
    }
    public void Dispose() => db.Dispose();
    public string? Get(string key)
    {
        using var c = db.CreateCommand();
        c.CommandText = "SELECT value FROM preferences WHERE key=$key";
        c.Parameters.AddWithValue("$key", key);
        return c.ExecuteScalar() as string;
    }
    public void Set(string key, string value)
    {
        using var c = db.CreateCommand();
        c.CommandText = "INSERT OR REPLACE INTO preferences VALUES($key,$val)";
        c.Parameters.AddWithValue("$key", key);
        c.Parameters.AddWithValue("$val", value);
        c.ExecuteNonQuery();
    }
    public List<Package> All()
    {
        using var c = db.CreateCommand();
        c.CommandText = "SELECT id,root,entry,name,version,state,kind,compatible FROM packages ORDER BY rowid";
        using var r = c.ExecuteReader();
        List<Package> items = [];
        while (r.Read()) items.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetBoolean(7)));
        return items;
    }
    void Write(Package p)
    {
        using var c = db.CreateCommand();
        c.CommandText = """
            INSERT INTO packages(id,root,entry,name,version,state,kind,compatible) VALUES($id,$root,$entry,$name,$version,$state,$kind,$compatible)
            ON CONFLICT(id) DO UPDATE SET entry=$entry,name=$name,version=$version,state=$state,compatible=$compatible
            """;
        c.Parameters.AddWithValue("$id", p.Id);
        c.Parameters.AddWithValue("$root", p.Root);
        c.Parameters.AddWithValue("$entry", p.Entry);
        c.Parameters.AddWithValue("$name", p.Name);
        c.Parameters.AddWithValue("$version", p.Version);
        c.Parameters.AddWithValue("$state", p.State);
        c.Parameters.AddWithValue("$kind", p.Kind);
        c.Parameters.AddWithValue("$compatible", p.Compatible);
        c.ExecuteNonQuery();
    }

    static void Extract(string zip, string dir)
    {
        using var archive = ZipFile.OpenRead(zip);
        if (archive.Entries.Count > 50000 || archive.Entries.Sum(e => e.Length) > 8L * 1024 * 1024 * 1024)
            throw new InvalidDataException("压缩包超过 5 万项或解压后超过 8 GiB。");
        foreach (var e in archive.Entries)
        {
            string relative = e.FullName.Replace('/', '\\');
            string[] parts = relative.TrimEnd('\\').Split('\\');
            if (parts.Any(v => v.Length == 0 || v.EndsWith('.') || v.EndsWith(' ') || v.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || Regex.IsMatch(v, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)", RegexOptions.IgnoreCase))
                || (e.ExternalAttributes & 0x400) != 0 || ((e.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                throw new InvalidDataException("压缩包包含不安全的路径或链接。");
            string dest = Path.GetFullPath(relative, dir);
            if (!dest.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("路径越界。");
            if (relative.EndsWith('\\')) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            e.ExtractToFile(dest, false);
        }
    }

    public async Task<Package> ImportAsync(string source, string folder, CancellationToken token = default,
        Func<IReadOnlyList<string>,Task<string?>>? choose = null, Task? finish = null, bool extractMsi = true, string? expectedKind = null)
    {
        source = Path.GetFullPath(source);
        var kind = Imports.Kind(source);
        if (kind == "msi" && extractMsi) kind = "payload";
        if (expectedKind != null && expectedKind != kind) throw new IOException("源文件类型已变化，请重新选择。");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!Regex.IsMatch(root, @"^[A-Za-z]:\\") || root.IndexOfAny(['%', '*', '?', '\r', '\n']) >= 0)
            throw new IOException("请选择本机磁盘目录。");
        var engine = new Sandboxie();
        if (!(await engine.InspectAsync()).Ready) throw new IOException("Sandboxie 未运行。");
        foreach (var existing in All().Where(x => !x.Native))
        {
            var prefix = existing.DirectoryPath + "\\";
            if ((root + "\\").StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new IOException("不能把新应用放入其他应用的目录。");
        }
        for (var parent = new DirectoryInfo(root); parent != null; parent = parent.Parent)
            if (File.Exists(Path.Combine(parent.FullName, ".owner")) && Regex.IsMatch(parent.Name, "^AppBox[0-9a-f]{24}$"))
                throw new IOException("请选择独立的应用根目录。");
        string id = "AppBox" + Guid.NewGuid().ToString("N")[..24];
        var p = new Package(id, root, "pending.exe", Path.GetFileNameWithoutExtension(source), "", "importing", kind);
        p.Check();
        if (Directory.Exists(p.DirectoryPath)) throw new IOException("目录冲突。");
        Write(p);
        try
        {
            Directory.CreateDirectory(p.DirectoryPath);
            File.WriteAllText(Path.Combine(p.DirectoryPath, ".owner"), id);
            Directory.CreateDirectory(p.ProgramPath);
            if (p.Installed)
            {
                await engine.CreateAsync(p);
                await engine.InstallAsync(p, source, token, finish);
            }
            else if (kind == "payload") await Task.Run(() => MsiPayload.Extract(source, p.ProgramPath));
            else if (kind == "folder") await Task.Run(() => Imports.CopyFolder(source, p.ProgramPath));
            else await Task.Run(() => Extract(source, p.ProgramPath));
            var ranked = await Task.Run(() => Imports.Entries(p, source));
            token.ThrowIfCancellationRequested();
            var entry = ranked[0].Path;
            if (ranked.Count > 1 && (p.Installed || ranked[0].Score == ranked[1].Score))
            {
                if (choose == null) throw new InvalidDataException("发现多个入口，请选择主程序。");
                entry = await choose(ranked.Select(x => x.Path).ToList()) ?? throw new OperationCanceledException("已取消导入。");
                if (!ranked.Any(x => x.Path == entry)) throw new InvalidDataException("入口不匹配。");
            }
            p = Imports.Describe(p with { Entry = entry });
            p.Check();
            if (!p.Installed) await engine.CreateAsync(p);
            p = p with { State = "ready" };
            File.WriteAllText(Path.Combine(p.DirectoryPath, "manifest.json"), JsonSerializer.Serialize(p));
            Write(p);
            return p;
        }
        catch (Exception failure)
        {
            try { await RemoveAsync(p); }
            catch (Exception cleanup) { throw new AggregateException("导入未完成，请重试清理。", failure, cleanup); }
            throw;
        }
    }

    public async Task RemoveAsync(Package p)
    {
        p.Check();
        var record = All().Single(x => x.Id == p.Id);
        if (record.Native) { Forget(record.Id); return; }
        if (record.Root != p.Root || record.Kind != p.Kind) throw new IOException("目录归属不符。");
        p = record;
        string proof = Path.Combine(p.DirectoryPath, ".owner");
        if (Directory.Exists(p.DirectoryPath))
        {
            bool empty = !Directory.EnumerateFileSystemEntries(p.DirectoryPath).Any();
            if (!empty || record.State == "ready")
            {
                if (!File.Exists(proof) || File.ReadAllText(proof) != p.Id)
                    throw new IOException("目录标识不匹配。");
                var owned = new[] { proof, p.ProgramPath, p.Box, Path.Combine(p.DirectoryPath, "manifest.json") };
                if (Directory.EnumerateFileSystemEntries(p.DirectoryPath).Except(owned, StringComparer.OrdinalIgnoreCase).Any())
                    throw new IOException("应用根目录还有未管理文件，请先移出。");
                Package.CheckPath(p.ProgramPath);
                Package.CheckPath(p.Box);
            }
        }
        var engine = new Sandboxie();
        Write(record with { State = "removing" });
        await engine.DetachAsync(p);
        await Task.Run(async () =>
        {
            foreach (var dir in new[] { p.Box, p.ProgramPath })
            {
                for (int i = 0; Directory.Exists(dir); i++)
                {
                    Package.CheckPath(dir);
                    try
                    {
                        File.SetAttributes(dir, File.GetAttributes(dir) & ~FileAttributes.ReadOnly);
                        Directory.Delete(dir, true);
                    }
                    catch (IOException) when (i < 15) { await Task.Delay(300); }
                }
            }
            if (Directory.Exists(p.DirectoryPath))
            {
                File.Delete(Path.Combine(p.DirectoryPath, "manifest.json"));
                if (Directory.EnumerateFileSystemEntries(p.DirectoryPath).Any(x => x != proof))
                    throw new IOException("发现未管理文件，请先移出。");
                File.Delete(proof);
                Directory.Delete(p.DirectoryPath);
            }
        });
        Forget(p.Id);
    }
    void Forget(string id)
    {
        using var c = db.CreateCommand();
        c.CommandText = "DELETE FROM packages WHERE id=$id";
        c.Parameters.AddWithValue("$id", id);
        c.ExecuteNonQuery();
    }
}
