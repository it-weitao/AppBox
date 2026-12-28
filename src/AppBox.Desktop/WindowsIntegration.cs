using Microsoft.Win32;
using System.IO;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

partial class Demo
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "AppBox.Desktop";
    static readonly string[] Menus = [@"Directory", @"SystemFileAssociations\.zip", @"SystemFileAssociations\.exe", @"SystemFileAssociations\.msi"];
    static string MenuKey(string kind) => @"Software\Classes\" + kind + @"\shell\AppBox.Import";
    static string Command => "\"" + Environment.ProcessPath + "\"";
    static string ImportCommand => Command + " --import \"%1\"";
    static string Registered(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }
    static bool StartupEnabled => Registered(RunKey, ValueName) == Command + " --tray";
    static bool MenuEnabled => Menus.All(kind => Registered(MenuKey(kind) + @"\command", "") == ImportCommand);
    Forms.NotifyIcon tray;
    System.Drawing.Icon appIcon;
    bool quitting;
    readonly CancellationTokenSource shutdown = new();
    static string PipeName => "AppBox.Import." + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
    static string RequestedFile(string[] args) => args is ["--import", var path] ? path : "";
    static void Forward(string[] args)
    {
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
        pipe.Connect(2000);
        using var writer = new StreamWriter(pipe);
        writer.WriteLine(RequestedFile(args));
    }
    void HandleRequest(string file)
    {
        Reveal();
        if (file.Length == 0) return;
        if (busy || F<Grid>("Shade").IsVisible) { MessageBox.Show(w, "请先完成当前操作，再重新导入。", "AppBox"); return; }
        if (file.Length < 32000 && System.Text.RegularExpressions.Regex.IsMatch(file, @"^[A-Za-z]:\\"))
            Import(file);
    }
    async Task Listen(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                using var reader = new StreamReader(pipe);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(2000);
                var path = await reader.ReadLineAsync(timeout.Token);
                if (!token.IsCancellationRequested && path != null) HandleRequest(path);
            }
            catch (OperationCanceledException) { }
            catch (IOException) { await Task.Delay(400); }
            catch (Exception) { return; }
        }
    }
    void SetTray(bool enabled)
    {
        if (enabled && tray == null)
        {
            appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开 AppBox", null, (_, _) => Reveal());
            menu.Items.Add("快捷启动", null, (_, _) => { if (!busy) Launcher(); });
            menu.Items.Add("退出", null, (_, _) =>
            {
                if (busy) { Reveal(); return; }
                quitting = true; w.Close();
            });
            tray = new Forms.NotifyIcon { Icon = appIcon, Text = "AppBox", ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (_, _) => Reveal();
        }
        else if (!enabled && tray != null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            appIcon?.Dispose();
            tray = null;
        }
    }
    void ConnectWindows()
    {
        string[] args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        w.Closing += (_, e) =>
        {
            if (!quitting && tray != null && !busy && !e.Cancel) { e.Cancel = true; w.Hide(); }
        };
        w.Closed += (_, _) => { shutdown.Cancel(); SetTray(false); };
        w.Loaded += (_, _) =>
        {
            if (catalog.Get("tray") == "1" || args.Contains("--tray")) SetTray(true);
            if (args.Contains("--tray")) w.Hide();
            _ = Listen(shutdown.Token);
            if (catalog.NeedsRecovery) { Reveal(); BackupCenter(); return; }
            string input = RequestedFile(args);
            if (input.Length != 0) HandleRequest(input);
        };
    }
    void WindowsSettings()
    {
        Dialog("系统集成", "以下选项仅影响当前 Windows 用户，可随时关闭。");
        void ToggleOption(string name, bool active, Action<bool> apply)
        {
            var button = B((active ? "✓   " : "○   ") + name, () =>
            {
                try { apply(!active); WindowsSettings(); }
                catch (Exception ex) { Dialog("设置未完成", ex.Message); }
            });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            if (active) button.Foreground = C(blue);
            Put("Modal", button);
        }
        ToggleOption("关闭窗口时保留在系统托盘", tray != null, enabled =>
        {
            SetTray(enabled);
            catalog.Set("tray", enabled ? "1" : "0");
        });
        ToggleOption("登录 Windows 后启动到托盘", StartupEnabled, enabled =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, Command + " --tray");
            else if (StartupEnabled) key.DeleteValue(ValueName, false);
        });
        ToggleOption("右键菜单 · 使用 AppBox 导入", MenuEnabled, enabled =>
        {
            foreach (string kind in Menus)
            {
                string path = MenuKey(kind);
                if (enabled)
                {
                    using var key = Registry.CurrentUser.CreateSubKey(path);
                    key.SetValue("", "使用 AppBox 导入");
                    key.SetValue("Icon", Command);
                    using var command = key.CreateSubKey("command");
                    command.SetValue("", ImportCommand);
                }
                else
                {
                    using var command = Registry.CurrentUser.OpenSubKey(path + @"\command");
                    if (command?.GetValue("") as string != ImportCommand) continue;
                    Registry.CurrentUser.DeleteSubKey(path + @"\command", false);
                    Registry.CurrentUser.DeleteSubKey(path, false);
                }
            }
        });
        Section("快捷启动与引擎");
        Put("Modal", H(B("快捷键与剪贴板", QuickSettings), B("检查 Sandboxie", ShowEngine)));
    }
}
