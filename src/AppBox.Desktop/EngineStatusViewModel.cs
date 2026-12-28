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
                "应用库仍使用示例数据。启动、停止和导入均为模拟操作。");
        }
        catch (Exception e)
        {
            return new("无法连接 Sandboxie", e.Message);
        }
    }
}
