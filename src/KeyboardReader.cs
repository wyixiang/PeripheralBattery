using System.ComponentModel;

namespace PeripheralBattery;

internal static class KeyboardReader
{
    internal static async Task<DeviceState> Read()
    {
        Exception? cherryError = null;
        try
        {
            var cherry = await CherryReader.ReadIfPresent();
            if (cherry is not null) return cherry;
        }
        catch (Exception e) when (e is IOException or Win32Exception or OperationCanceledException or InvalidOperationException)
        {
            cherryError = e;
        }

        var keychron = Hid.Enumerate(0x3434).FirstOrDefault(device =>
            device.ProductId == 0x0253 && device.UsagePage == 1 && device.Usage == 6);
        if (keychron is not null)
            return new("Keychron K5 Pro", keychron.ProductId, null, DateTimeOffset.Now, "USB 有线连接，未提供电量百分比");

        throw cherryError ?? new IOException("未检测到支持的键盘");
    }
}
