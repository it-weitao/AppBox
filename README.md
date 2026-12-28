# AppBox

Windows 11 / .NET 10 / WPF。当前版本用于验证 Sandboxie 集成。

- 左下角「引擎状态」读取本机数据。主界面应用列表和空间统计仍使用示例。启动、停止、安装和文件操作尚未连接真实应用。
- 为保留原型的修改，目前沿用当前用户目录下 AppBoxPrototype 的 library.xml 记录分类与标签。尚未迁移到 SQLite。
- 桌面项目保留已有原型代码。独立的引擎状态视图模型是首个迁移单元。后续按功能迁移其他页面。
- 核心项目通过本机已注册的 Sandboxie 服务定位命令行工具。构建不会安装 Sandboxie、复制其二进制文件或修改系统配置。

## 构建与运行

在项目根目录打开 PowerShell，使用 .NET 10 SDK。本机已在用户目录准备独立 SDK，未修改 PATH。

~~~powershell
$dot="$env:LOCALAPPDATA\AppBoxDev\dotnet\dotnet.exe"
& $dot build AppBox.slnx -c Release
& .\src\AppBox.Desktop\bin\Release\net10.0-windows\AppBox.exe
~~~

重新编译前请关闭对应的开发预览，避免 Windows 锁定程序。其他开发机可以用 PATH 中的 dotnet 替代 $dot。

## 集成测试

~~~powershell
$test=".\tests\AppBox.Smoke\bin\Release\net10.0-windows\AppBox.Smoke.exe"
& $test
& $test --probe
~~~

第一条仅检查状态。第二条需要可配置的本机 Sandboxie，临时创建 AppBoxTest 前缀的随机沙盒，执行测试进程，检查 DLL 加载和文件重定向，最后撤销配置并删除测试目录。建议在专用测试环境中运行。测试失败时检查标准错误以及本机是否留有该次测试的目录或配置，不要批量移除其他沙盒。

详见 [Sandboxie 集成决策](docs/sandboxie.md)。
