using System.Text.RegularExpressions;
using WixToolset.Dtf.Compression.Cab;
using WixToolset.Dtf.WindowsInstaller;

namespace AppBox.Core;

// Read only File/Component/Directory/Media metadata and embedded cabinets.
// No custom actions, product registration, or external cabinet resolution.
internal static class MsiPayload
{
    static string Segment(string value)
    {
        string name = value.Split('|').Last();
        if (name.Length == 0 || name.EndsWith('.') || name.EndsWith(' ') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)", RegexOptions.IgnoreCase))
            throw new InvalidDataException("MSI 包含无效的目标路径。");
        return name;
    }

    internal static void Extract(string msi, string root)
    {
        using var db = new Database(msi, DatabaseOpenMode.ReadOnly);
        var dirs = new Dictionary<string,(string Parent,string Name)>();
        var components = new Dictionary<string,string>();
        var files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Read(string query, Action<Record> add)
        {
            using var view = db.OpenView(query);
            view.Execute();
            while (true)
            {
                using var row = view.Fetch();
                if (row == null) break;
                add(row);
            }
        }
        Read("SELECT `Directory`,`Directory_Parent`,`DefaultDir` FROM `Directory`",
            r => dirs.Add(r.GetString(1), (r.GetString(2), r.GetString(3))));
        Read("SELECT `Component`,`Directory_` FROM `Component`", r => components.Add(r.GetString(1), r.GetString(2)));
        Read("SELECT `File`,`Component_`,`FileName` FROM `File`", r =>
        {
            var path = Segment(r.GetString(3));
            string id = components[r.GetString(2)];
            var seen = new HashSet<string>();
            while (!string.IsNullOrEmpty(id) && id != "TARGETDIR")
            {
                if (!seen.Add(id) || seen.Count > 100) throw new InvalidDataException("MSI 目录层级异常。");
                var dir = dirs[id];
                var name = dir.Name.Split(':')[0];
                if (name != ".") path = Path.Combine(Segment(name), path);
                id = dir.Parent;
            }
            if (!destinations.Add(path) || files.Count >= 50000) throw new InvalidDataException("MSI 目标路径冲突或文件过多。");
            files.Add(Segment(r.GetString(1)), path);
        });

        long bytes = 0;
        int cabinets = 0;
        Read("SELECT `Cabinet` FROM `Media`", r =>
        {
            var cabinet = r.GetString(1);
            if (!cabinet.StartsWith('#') || ++cabinets > 128)
                throw new InvalidDataException("仅支持内嵌 CAB 的 MSI。可尝试沙盒安装向导。");
            using var stream = db.OpenView("SELECT `Data` FROM `_Streams` WHERE `Name` = ?");
            using var param = new Record(1);
            param.SetString(1, cabinet[1..]);
            stream.Execute(param);
            using var row = stream.Fetch() ?? throw new InvalidDataException("MSI 缺少内嵌 CAB。");
            var temp = Path.Combine(root, Guid.NewGuid().ToString("N") + ".cab");
            try
            {
                row.GetStream(1, temp);
                var cab = new CabInfo(temp);
                var names = new List<string>();
                var targets = new List<string>();
                foreach (var item in cab.GetFiles())
                {
                    if (!files.Remove(item.Name, out var target) || (bytes += item.Length) > 8L * 1024 * 1024 * 1024)
                        throw new InvalidDataException("MSI 文件清单不匹配或超过 8 GiB。");
                    names.Add(item.Name);
                    targets.Add(target);
                }
                cab.UnpackFiles(names, root, targets);
            }
            finally { File.Delete(temp); }
        });
        if (files.Count != 0 || destinations.Any(x => !File.Exists(Path.Combine(root, x))))
            throw new InvalidDataException("MSI 文件不完整，请尝试沙盒安装向导。");
    }
}
