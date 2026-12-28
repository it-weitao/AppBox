using AppBox.Core;
using System.Diagnostics;
using System.Text.RegularExpressions;

if (args is ["--marker",var marker]) {
    if (!Regex.IsMatch(marker,@"^AppBoxTest[0-9a-f]{16}\.txt$")) return 2;
    using var process = Process.GetCurrentProcess();
    if (!process.Modules.Cast<ProcessModule>().Any(m=>m.ModuleName.Equals("SbieDll.dll",StringComparison.OrdinalIgnoreCase))) return 3;
    string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),marker);
    await using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
    await file.WriteAsync(System.Text.Encoding.UTF8.GetBytes(marker));
    return 0;
}
try {
    if(args is ["--search"])
    {
        var key = QuickSearch.Key("文件管理");
        if (!key.Contains("wjgl", StringComparison.OrdinalIgnoreCase) || !key.Contains("wenjian", StringComparison.OrdinalIgnoreCase)
            || QuickSearch.Calculate("(1+2)*4") != "12" || QuickSearch.Calculate("1/0") != null || QuickSearch.Calculate("foo") != null)
            throw new Exception(key);
        Console.WriteLine("PASS pinyin and arithmetic");
        return 0;
    }
    if(args is ["--storage"])return await StorageAcceptance.Run();
    if(args is ["--stage2"])return await StageTwo.Run();
    if(args is ["--portable",var zip])return await Acceptance.Run(zip);
    var engine=new Sandboxie();
    var info=await engine.InspectAsync();
    Console.WriteLine(info);
    if (!info.Ready) return 1;
    if (args is ["--probe"]) {
        await engine.RunProbeAsync(Environment.ProcessPath!);
        Console.WriteLine("PASS: test box removed");
    }
    return 0;
} catch (Exception ex) {Console.Error.WriteLine(ex);return 1;}
