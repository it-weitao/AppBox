using AppBox.Core;
using System.Threading.Tasks;

namespace AppBox.Desktop;

internal record EngineStatusViewModel(string Title, string Description)
{
    public static async Task<EngineStatusViewModel> ReadAsync()
    {
        try
        {
            var state = await new Sandboxie().InspectAsync();
            return new(state.Ready ? "引擎可用" : "引擎未就绪",
                $"Sandboxie 核心   {state.Version}\n" +
                $"后台服务   {(state.ServiceRunning ? "运行中" : "未运行")}     驱动   {(state.DriverRunning ? "运行中" : "未运行")}\n" +
                $"配置读取   {(state.CanQuery ? "正常" : "未验证")}\n\n" +
                "便携应用和安装包使用独立沙盒，原生应用直接运行。");
        }
        catch (Exception e)
        {
            return new("无法连接 Sandboxie", e.Message);
        }
    }
}
