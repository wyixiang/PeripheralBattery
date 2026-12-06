using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace PeripheralBattery;

internal static class RazerReader
{
    const ushort Vendor = 0x1532;
    const ushort ViperV3ProReceiver = 0x00c1;

    internal static HidDevice? FindViperV3Pro() => Hid.Enumerate(Vendor).FirstOrDefault(device =>
        device.ProductId == ViperV3ProReceiver && device.UsagePage == 1 && device.Usage == 2 &&
        device.FeatureLength == RazerProtocol.ReportLength);

    internal static async Task<DeviceState> Read(HidDevice device)
    {
        using var handle = Hid.OpenFeature(device);
        byte level = await Query(handle, RazerProtocol.BatteryLevel);
        byte charging = await Query(handle, RazerProtocol.ChargingStatus);
        var power = new BatteryReading(RazerProtocol.ToPercent(level), charging == 1, 0);
        return new("Razer Viper V3 Pro", device.ProductId, power, DateTimeOffset.Now, "Razer 无线接收器");
    }

    static async Task<byte> Query(SafeFileHandle handle, byte command)
    {
        var request = RazerProtocol.Request(command);
        var response = new byte[RazerProtocol.ReportLength];
        foreach (int delay in new[] { 80, 150, 250, 500 })
        {
            if (!Hid.HidD_SetFeature(handle, request, request.Length))
                throw new Win32Exception("无法查询 Razer 鼠标状态");

            await Task.Delay(delay);
            Array.Clear(response);
            if (Hid.HidD_GetFeature(handle, response, response.Length) &&
                RazerProtocol.TryReadResponse(response, command, out byte value))
                return value;
        }

        throw new IOException("Razer 鼠标休眠、离线或接收器忙碌");
    }
}
