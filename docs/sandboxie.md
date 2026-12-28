# Sandboxie 集成决策

2026-12-28 · Windows 11 · Sandboxie Plus 1.19.2 · 核心 5.74.2

## 本轮结论

首版使用用户已安装的官方版本，通过独立进程操作，仅管理 AppBox 自己创建的沙盒。AppBox 界面无需让用户逐项操作管理器。现有控制端 SbieCtrl 在测试期间保持运行。未验证退出所有控制端后或全新系统首次安装时的体验。

不安装、重签、重命名或嵌入驱动，不修改系统启动项，不接管其他应用的沙盒。后续如要提供一体化安装，先评估官方原版安装器作为独立依赖的部署，单独处理安装授权、签名校验、管理员提升、已有版本、失败回滚和共享引擎的卸载归属。当前不承诺免 UAC、无弹窗或免重启。

## 许可边界

- [1.19.2 版许可原文](https://github.com/sandboxie-plus/Sandboxie/blob/v1.19.2/LICENSE.Plus) 区分多个组件。SandMan 使用定制许可，核心标注 GPLv3，QSbieAPI 标注 LGPL。不能将整个 Plus 安装包视作同一种许可。
- 该许可允许免费再分发原始且未修改的二进制文件。商业使用要求业务证书，有限期且不超过三台设备的商业评估有例外。教育场景也需核对[官方证书说明](https://sandboxie-plus.com/feature-comparison/)。不得把个人用途许可直接套用于企业部署。
- 自编译 Plus 二进制公开发布受到源码公开、保留名称、作者与版权标识等条件限制。若仅分发核心，需按所选组件和版本单独履行对应的许可及源码提供义务。
- AppBox 暂不打包 Sandboxie。即使通过进程调用，也不能据此推断商业客户自动获得使用权。付费捆绑、OEM 白标、终端用户证书覆盖范围及安装界面变更尚未获得许可方确认。正式商业发布前应取得书面答复并复核相关条款。
- 本文记录技术决策及许可原文依据，不构成法律意见。

## 已验证的接口

1. 读取服务注册路径并检查 SbieSvc 与 SbieDrv 的运行状态。当地驱动 Authenticode 返回 Valid，本轮没有执行安装。检查页的核心版本来自 Start.exe。
2. 以普通用户通过 [SbieIni](https://github.com/sandboxie-plus/sandboxie-docs/blob/main/docs/Content/SbieIniCommandLine.md) 逐项写入测试配置并回读。此版本空沙盒列表下 query /boxes 返回 1，改用 query GlobalSettings 判断读取是否正常。状态可读并不保证有写权限。
3. 仅对临时沙盒设置 DropAdminRights=y、AutoDelete=n、ConfigLevel=10、独立根目录、Enabled=y 及 [BorderColor](https://sandboxie-plus.com/sandboxie/bordercolor/) 的 off 模式。配置已回读。测试进程没有可见窗口，黄色边框是否消失仍需 GUI 实测。没有启用 OpenWinClass=* 或全盘开放规则。
4. 使用 [Start.exe](https://sandboxie-plus.com/sandboxie/startcommandline/) 的指定沙盒、silent 与 wait 参数调用本地测试进程，核对退出码。silent 只能减少部分提示。子进程核对 SbieDll 再创建随机标记文件。宿主原路径无文件，沙盒映射路径内容匹配。
5. 测试进程正常退出后调用指定沙盒的 terminate，然后核对所有权，移除该配置段并清理测试目录。只读根目录需先清除只读属性。复测前后 Sandboxie.ini 文件散列一致。此次没有测试强制结束运行中的第三方应用，测试清理代码不能直接作为生产卸载实现。

## 便携版验收记录

已使用 Snipaste 2.10.3 的本地程序文件制作测试 ZIP，排除原有配置和历史。验证导入、沙盒进程启动与停止、关闭并重启 AppBox、状态恢复、删除沙盒及程序目录。测试前后 Sandboxie.ini 的 SHA-256 一致，原版进程保持运行。另行覆盖中文和空格目录、越界路径回滚、根目录额外文件保护和文件占用后的恢复。未验证所有安装器兼容性。
[官方常见问题](https://sandboxie-plus.com/sandboxie/frequentlyaskedquestions/) 说明默认策略可能允许读取宿主文件。文件写入重定向不等于阻止信息外传。共享目录、窗口例外和系统集成须按应用显式建模，不能承诺卸载后全部外部写入自动恢复。
