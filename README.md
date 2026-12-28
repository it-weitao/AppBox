# AppBox · 第一阶段

Windows 11、.NET 10 WPF、SQLite 与本机 Sandboxie。当前支持便携版 ZIP，适合可信的单入口 Windows 桌面程序。

## 使用方法

1. 拖入一个 ZIP，或点「添加应用」选择文件。在确认页选择存储根目录。优先使用 D:\AppBox，没有 D 盘时使用当前用户本地应用数据目录。更改位置只影响之后的导入。
2. 确认后解压到独立目录，读取 PE 类型、产品名、文件版本和图标，创建专属沙盒。导入不会启动程序。若多个入口得分相同，可以用主程序名命名 ZIP 后再导入。
3. 点「启动」，或在窗口内按 Ctrl + K 搜索后按回车。点「停止」会强制结束该沙盒内的所有进程，请先保存文件。
4. 通过行尾的「…」查看版本、入口、存储位置、程序和数据大小，编辑分类与标签或卸载。确认卸载会删除该副本和沙盒中的所有数据，包括未导出的文件。原 ZIP 不会被删除。清理中断后通过「重试清理」继续。
5. 窗口激活和 F5 会刷新状态。处于前台时每 12 秒刷新一次。关闭管理窗口不会主动停止应用。

## 存储及边界

- 当前用户的 %LOCALAPPDATA%\AppBox\AppBox.db 保存应用记录和设置，使用系统 winsqlite3。首次读取可沿用原型的分组和标签，原型文件保持原样。
- 每个应用位于根目录下 Apps\<独立编号>。program 放解压的程序，sandbox 存放写入重定向数据。manifest.json 保存导入信息，.owner 是卸载归属标记。请勿直接修改这些文件。
- 统计两个目录内文件长度，跳过重解析点，按 1024 换算。该数字可能与 NTFS 实际分配空间不同，未细分缓存。文件管理目前仅打开应用目录。不要从目录内直接双击 EXE，这样可能在沙盒外启动。
- 只接受单个 ZIP，最多 5 万项、声明展开大小最多 8 GiB。尚不支持 EXE/MSI 安装、系统应用接管、自动更新、沙盒外文件共享和备份恢复。未向所有程序开放窗口权限，默认配置下部分应用全局快捷键受限。请只运行来源可信的应用。
- 依赖已安装、运行、可修改配置的官方 Sandboxie。本工程不分发 Sandboxie。非 ASCII 目录在当前版本命令行输出截断时，依赖 Windows 目录下的标准 Sandboxie.ini 进行二次核对。

## 构建

使用 .NET 10 SDK，在项目根目录执行下列 PowerShell 命令。首次还原依赖需要访问 NuGet。编译前关闭运行中的开发版。其他开发机可将 $dot 改为 dotnet 的安装路径。

~~~powershell
$dot="$env:LOCALAPPDATA\AppBoxDev\dotnet\dotnet.exe"
& $dot build AppBox.slnx -c Release
& .\src\AppBox.Desktop\bin\Release\net10.0-windows\AppBox.exe
~~~

## 验收

~~~powershell
$test=".\tests\AppBox.Smoke\bin\Release\net10.0-windows\AppBox.Smoke.exe"
& $test
& $test --probe
& $test --portable 'D:\Packages\Snipaste.zip'
~~~

首条只读检查。第二条创建临时沙盒验证 SbieDll 加载和写入重定向。第三条会实际启动传入的可信便携程序，要求程序保持运行，随后停止、模拟文件占用中断、重新打开数据库并卸载测试副本。测试只使用临时目录与临时数据库。若失败，按控制台打印的位置检查残留。不要批量移除其他沙盒。

[Sandboxie 集成及许可依据](docs/sandboxie.md)
