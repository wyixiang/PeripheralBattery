namespace PeripheralBattery;

internal static class RazerProtocol
{
    internal const int ReportLength = 91;
    internal const byte BatteryLevel = 0x80;
    internal const byte ChargingStatus = 0x84;
    const byte TransactionId = 0x1f;
    const byte PowerClass = 0x07;

    internal static byte[] Request(byte command)
    {
        if (command is not (BatteryLevel or ChargingStatus))
            throw new ArgumentOutOfRangeException(nameof(command));

        var report = new byte[ReportLength];
        report[2] = TransactionId;
        report[6] = 2;
        report[7] = PowerClass;
        report[8] = command;
        report[89] = Checksum(report);
        return report;
    }

    internal static bool TryReadResponse(ReadOnlySpan<byte> report, byte command, out byte value)
    {
        value = 0;
        if (report.Length != ReportLength || report[0] != 0 || report[1] != 2 ||
            report[2] != TransactionId || report[3] != 0 || report[4] != 0 || report[5] != 0 ||
            report[6] != 2 || report[7] != PowerClass || report[8] != command || report[89] != Checksum(report))
            return false;

        value = report[10];
        return command switch
        {
            BatteryLevel => value != 0,
            ChargingStatus => value <= 1,
            _ => false
        };
    }

    internal static int ToPercent(byte level) => (level * 100 + 127) / 255;

    static byte Checksum(ReadOnlySpan<byte> report)
    {
        byte checksum = 0;
        foreach (byte value in report[3..89])
            checksum ^= value;
        return checksum;
    }
}
