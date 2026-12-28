using AppBox.Core;
using System.IO.Compression;

static class Acceptance
{
    internal static async Task<int> Run(string zip)
    {
        var root = Directory.CreateTempSubdirectory("AppBoxAcceptance 中文 ").FullName;
        var db = Path.Combine(root, "test.db");
        Console.WriteLine(root);
        using (var first = new Catalog(db))
        {
            var invalid = Path.Combine(root, "invalid.zip");
            using (var z = ZipFile.Open(invalid, ZipArchiveMode.Create)) z.CreateEntry("../escape.txt");
            try { await first.ImportAsync(invalid, root); throw new Exception("Traversal accepted"); }
            catch (InvalidDataException) { if (first.All().Count != 0) throw; }
            Console.WriteLine("PASS: traversal refused and rolled back");
            File.Delete(invalid);
            var p = await first.ImportAsync(zip, root);
            Console.WriteLine($"{p.Name} {p.Version} {p.Entry} {p.Id}");
            if (p.Measure().Program == 0) throw new IOException("empty program");
            string keep = Path.Combine(p.DirectoryPath, "not-managed.txt");
            File.WriteAllText(keep, "keep");
            try { await first.RemoveAsync(p); throw new Exception("unexpected removal"); }
            catch (IOException) when (File.Exists(keep) && File.Exists(p.Exe)) { File.Delete(keep); }
            Console.WriteLine("PASS: foreign file protected");
        }
        using (var reopened = new Catalog(db))
        {
            var engine = new Sandboxie();
            var app = reopened.All().Single();
            try
            {
                if (await engine.ActiveAsync(app)) throw new Exception("Unexpected running process");
                await engine.LaunchAsync(app);
                await Task.Delay(1900);
                if (!await engine.ActiveAsync(app)) throw new Exception("Process exited");
                Console.WriteLine($"PASS: restart, launch and usage {app.Measure()}");
                await engine.StopAsync(app);
                if (await engine.ActiveAsync(app)) throw new Exception("Still running");
                Console.WriteLine("PASS: stopped");
            }
            finally
            {
                using (var held = File.Open(app.Exe, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { await reopened.RemoveAsync(app); throw new Exception("locked file removed"); }
                    catch (IOException) when (reopened.All().Single().State == "removing") { }
                    catch (UnauthorizedAccessException) when (reopened.All().Single().State == "removing") { }
                }
                using var repair = new Catalog(db);
                await repair.RemoveAsync(repair.All().Single());
                Console.WriteLine("PASS: resumed interrupted removal");
            }
            if (reopened.All().Count != 0 || Directory.Exists(app.DirectoryPath) || !File.Exists(zip)) throw new IOException("uninstall failed");
        }
        File.Delete(db);
        Directory.Delete(Path.Combine(root, "Apps"));
        Directory.Delete(root);
        Console.WriteLine("PASS: uninstall and cleanup");
        return 0;
    }
}
