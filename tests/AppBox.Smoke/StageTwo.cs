using AppBox.Core;
using System.Diagnostics;
using System.IO.Compression;

static class StageTwo
{
    public static async Task<int> Run()
    {
        string root = Directory.CreateTempSubdirectory("AppBox Stage2 ").FullName;
        string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        string exe = Path.Combine(source, "Fixture.exe");
        string marker = "StageTwo" + Guid.NewGuid().ToString("N");
        string outside = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), marker, "Sample.exe");
        File.WriteAllText(Path.Combine(root, "fixture.cs"), $$"""
            using System;
            using System.IO;
            using System.Diagnostics;
            class Fixture {
                static int Main() {
                    var me = Process.GetCurrentProcess();
                    bool boxed = false;
                    foreach (ProcessModule m in me.Modules) if (m.ModuleName.Equals("SbieDll.dll",StringComparison.OrdinalIgnoreCase)) boxed=true;
                    if (!boxed) { System.Threading.Thread.Sleep(1800); return 10; }
                    string path = me.MainModule.FileName;
                    if (Path.GetFileName(path) == "Fail.exe") return 42;
                    if (Path.GetFileName(path) == "Sample.exe") { System.Threading.Thread.Sleep(30000); return 0; }
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "{{marker}}");
                    Directory.CreateDirectory(dir);
                    File.Copy(path, Path.Combine(dir, "Sample.exe"));
                    return 0;
                }
            }
            """);
        var compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        using var build = Process.Start(new ProcessStartInfo(compiler) { WorkingDirectory = root,
            ArgumentList = { "/nologo", "/target:winexe", "/out:" + exe, "fixture.cs" } })!;
        await build.WaitForExitAsync();
        if (build.ExitCode != 0) throw new Exception("fixture compilation failed");
        var engine = new Sandboxie();
        string db = Path.Combine(root, "test.db");
        using (var old = new Catalog(db)) old.Set("test", "retained");
        using (var database = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=False"))
        {
            database.Open();
            using var sql = database.CreateCommand();
            sql.CommandText = """
                DROP TABLE packages;
                CREATE TABLE packages(id TEXT PRIMARY KEY,root TEXT,entry TEXT,name TEXT,version TEXT,state TEXT);
                INSERT INTO packages VALUES('test','old','old.exe','old','','ready');
                """;
            sql.ExecuteNonQuery();
        }
        using (var migrated = new Catalog(db))
        {
            if (migrated.All().Single() is not { Kind: "portable", Compatible:false, Entry:"old.exe" }
                || migrated.Get("test") != "retained") throw new Exception("migration failed");
            Console.WriteLine("PASS stage one migration");
        }
        File.Delete(db);
        using (var catalog = new Catalog(db))
        {
            var native = catalog.RegisterNative(exe);
            try { catalog.RegisterNative(exe); throw new Exception("duplicate accepted"); }
            catch (IOException) { }
            Imports.LaunchNative(native);
            await Task.Delay(300);
            if (!Imports.Running(native)) throw new Exception("native launch failed");
            await catalog.RemoveAsync(native);
            if (!Imports.Running(native)) throw new Exception("registration removal stopped native process");
            await Task.Delay(2000);
            if (!File.Exists(exe)) throw new Exception("lost native exe");
            Console.WriteLine("PASS native launch, duplicate and removal without stopping or deleting");
            File.Copy(exe, Path.Combine(root, "Fail.exe"));
            try { await catalog.ImportAsync(Path.Combine(root, "Fail.exe"), root); throw new Exception("failed installer accepted"); }
            catch (IOException e) when (e.Message.Contains("42")) { }
            if (catalog.All().Count != 0 || Directory.EnumerateDirectories(Path.Combine(root,"Apps")).Any()) throw new Exception("rollback failed");
            Console.WriteLine("PASS failed EXE rollback");
            string sleeper = Path.Combine(root,"Sample.exe");
            File.Copy(exe, sleeper);
            using (var cancel = new CancellationTokenSource())
            {
                var importing = catalog.ImportAsync(sleeper, root, cancel.Token);
                await Task.Delay(2500);
                cancel.Cancel();
                try { await importing; throw new Exception("cancel ignored"); }
                catch (OperationCanceledException) { }
            }
            File.Delete(sleeper);
            if (catalog.All().Count != 0 || Directory.EnumerateDirectories(Path.Combine(root,"Apps")).Any()) throw new Exception("cancel rollback failed");
            Console.WriteLine("PASS cancelled installer rollback");
            string second = Path.Combine(source, "Other.exe");
            File.Copy(exe, second);
            try { await catalog.ImportAsync(source, root, choose: _ => Task.FromResult<string?>(null)); throw new Exception("selection cancel ignored"); }
            catch (OperationCanceledException) { }
            var selected = await catalog.ImportAsync(source, root, choose: entries => Task.FromResult<string?>(entries.Single(x => x == "Other.exe")));
            if (selected.Entry != "Other.exe") throw new Exception("wrong entry");
            await catalog.RemoveAsync(selected);
            File.Delete(second);
            Console.WriteLine("PASS ambiguous entry cancel and selection");
            string zip = Path.Combine(root,"Fixture.zip");
            ZipFile.CreateFromDirectory(source, zip);
            string script = Path.Combine(AppContext.BaseDirectory, "Fixture.ps1");
            using var msi = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                ArgumentList = { "-NoProfile", "-File", script, root, marker }
            })!;
            await msi.WaitForExitAsync();
            if (msi.ExitCode != 0) throw new Exception("MSI generation failed");
            string cab = Path.Combine(root, "files.cab");
            new WixToolset.Dtf.Compression.Cab.CabInfo(cab).PackFiles(root, ["Sample.exe"], ["App"]);
            using (var package = new WixToolset.Dtf.WindowsInstaller.Database(Path.Combine(root,"Fixture.msi"), WixToolset.Dtf.WindowsInstaller.DatabaseOpenMode.Transact))
            using (var record = new WixToolset.Dtf.WindowsInstaller.Record(2))
            {
                record.SetString(1, "files.cab");
                record.SetStream(2, cab);
                package.Execute("INSERT INTO `_Streams` (`Name`, `Data`) VALUES (?, ?)", record);
                package.Commit();
            }
            foreach (var input in new[] { zip, source, exe, Path.Combine(root, "Fixture.msi") })
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var p = await catalog.ImportAsync(input, root, timeout.Token);
                try
                {
                    if (!File.Exists(p.Exe) || File.Exists(outside) || p.Installed && p.LaunchPath != outside) throw new IOException("mapping failure");
                    Console.WriteLine("PASS import " + p.Kind);
                    if (p.Kind == "folder")
                    {
                        await catalog.ChangeModeAsync(p, true);
                        await catalog.ChangeModeAsync(catalog.All().Single(), false);
                        Console.WriteLine("PASS compatibility setting round trip");
                    }
                    if (p.Installed || p.Kind == "payload")
                    {
                        using var reopened = new Catalog(db);
                        await engine.LaunchAsync(reopened.All().Single());
                        await Task.Delay(1200);
                        if (!await engine.ActiveAsync(p)) throw new Exception("installed process exited");
                        await engine.StopAsync(p);
                        Console.WriteLine($"PASS {p.Kind} launch and stop");
                    }
                }
                finally { await catalog.RemoveAsync(catalog.All().Single()); }
                if (Directory.Exists(p.DirectoryPath) || !File.Exists(exe)) throw new IOException("removal failed");
            }
        }
        Directory.Delete(root, true);
        return 0;
    }
}
