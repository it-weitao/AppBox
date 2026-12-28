using AppBox.Core;

static class StorageAcceptance
{
    public static async Task<int> Run()
    {
        var root = Directory.CreateTempSubdirectory("AppBoxStorage ").FullName;
        var other = Path.Combine(Directory.Exists(@"D:\") ? @"D:\" : root, "AppBoxMove" + Guid.NewGuid().ToString("N"));
        var src = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        File.Copy(Environment.ProcessPath!, Path.Combine(src, "Sample.exe"));
        using (var catalog = new Catalog(Path.Combine(root, "test.db")))
        {
            var p = await catalog.ImportAsync(src, root);
            try
            {
                string cache = Path.Combine(p.Box, @"user\current\AppData\Local\Chrome\User Data\Default\Cache\Cache_Data");
                Directory.CreateDirectory(cache);
                File.WriteAllText(Path.Combine(cache, "f_000123"), "temporary");
                File.WriteAllText(Path.Combine(cache, "important.txt"), "keep");
                var before = Storage.Usage(p);
                if (before is not { Program: >0, Data: 4, Cache: 9 }) throw new Exception(before.ToString());
                if (await catalog.CleanCacheAsync(p) != 9 || Storage.Usage(p).Data != 4) throw new Exception("cache");
                var file = Path.Combine(root, "example.txt");
                File.WriteAllText(file, "example");
                await catalog.TransferAsync(p, file, "", true);
                var output = Path.Combine(root, "out");
                if (await catalog.ExportDownloadsAsync(p, output) != 1 || await catalog.ExportDownloadsAsync(p, output) != 0)
                    throw new Exception("download sync");
                if (File.ReadAllText(Path.Combine(output,"example.txt")) != "example") throw new Exception("content");
                Console.WriteLine("PASS cache boundaries and download export");
                var previous = p;
                p = await catalog.MoveAsync(p, other);
                if (Directory.Exists(previous.DirectoryPath) || !File.Exists(p.Exe) ||
                    Storage.Usage(p).Data != 11 || catalog.All().Single() != p) throw new Exception("move");
                Console.WriteLine("PASS migration " + Path.GetPathRoot(root) + " to " + Path.GetPathRoot(other));
                string backup = await catalog.BackupAsync(Path.Combine(root, "snapshots"), p);
                var copy = p with { Root = backup };
                var original = File.ReadAllBytes(copy.Exe);
                File.WriteAllText(copy.Exe, "broken");
                try { await catalog.RestoreAsync(backup, other, true); throw new Exception("corruption accepted"); }
                catch (IOException) { if (!File.ReadAllBytes(p.Exe).SequenceEqual(original)) throw; }
                File.WriteAllBytes(copy.Exe, original);
                Console.WriteLine("PASS corrupted backup rejected");
                await catalog.ResetAsync(p);
                if (Storage.Usage(p).Data != 0 || !File.Exists(p.Exe)) throw new Exception("reset");
                Console.WriteLine("PASS reset preserved program");
                await catalog.RestoreAsync(backup, other, true);
                if (Storage.Usage(p).Data != 11) throw new Exception("rollback");
                Console.WriteLine("PASS snapshot restored");
                var interrupted = p.DirectoryPath + ".previous-" + Guid.NewGuid().ToString("N");
                catalog.Set("storage-transition", System.Text.Json.JsonSerializer.Serialize(new { Before = p, After = p, Previous = interrupted }));
                Directory.Move(p.DirectoryPath, interrupted);
                await catalog.RepairAsync();
                if (catalog.NeedsRecovery || !File.Exists(p.Exe)) throw new Exception("interrupted restore repair");
                catalog.Set("storage-transition", System.Text.Json.JsonSerializer.Serialize(new { Before = previous, After = p, Previous = (string?)null }));
                await catalog.RepairAsync();
                if (catalog.NeedsRecovery || catalog.All().Single() != p) throw new Exception("migration repair");
                Console.WriteLine("PASS interrupted restore and relocation repair");
                var native = catalog.RegisterNative(Path.Combine(src, "Sample.exe"));
                catalog.Set("library", $"<library><app id=\"{p.Id}\" fav=\"true\">example</app></library>");
                string full = await catalog.BackupAsync(Path.Combine(root, "snapshots"));
                await catalog.RemoveAsync(native);
                await catalog.RemoveAsync(p);
                if (await catalog.RestoreAsync(full, root) != 2) throw new Exception("full restore");
                p = catalog.All().Single(x => !x.Native);
                if (Storage.Usage(p).Data != 11 || !File.Exists(p.Exe)) throw new Exception("lost data");
                await catalog.RemoveAsync(catalog.All().Single(x => x.Native));
                Console.WriteLine("PASS full restore to new root");
                using var blank = new Catalog(Path.Combine(root, "blank.db"));
                if (await blank.RebuildAsync(root) != 1 || blank.All().Single() != p) throw new Exception("rebuild");
                Console.WriteLine("PASS fresh database reconstructed from disk");
            }
            finally { await catalog.RemoveAsync(catalog.All().Single()); }
        }
        Directory.Delete(root, true);
        foreach (var rollback in Directory.EnumerateDirectories(Path.Combine(other, "Apps"), "AppBox*.previous-*"))
            Directory.Delete(rollback, true);
        Directory.Delete(Path.Combine(other, "Apps"));
        Directory.Delete(other);
        return 0;
    }
}
