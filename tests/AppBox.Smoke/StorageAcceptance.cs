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
                await catalog.ResetAsync(p);
                if (Storage.Usage(p).Data != 0 || !File.Exists(p.Exe)) throw new Exception("reset");
                Console.WriteLine("PASS reset preserved program");
            }
            finally { await catalog.RemoveAsync(catalog.All().Single()); }
        }
        Directory.Delete(root, true);
        Directory.Delete(Path.Combine(other, "Apps"));
        Directory.Delete(other);
        return 0;
    }
}
