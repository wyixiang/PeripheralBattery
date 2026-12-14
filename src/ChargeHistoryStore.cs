using System.Text.Json;
namespace PeripheralBattery;

internal static class ChargeHistoryStore
{
    internal const string FileName="charging-history.json";
    const long MaximumBytes=256*1024;
    internal static ChargingEstimator Load(string folder,ChargingEstimateOptions options,DateTimeOffset now,Action<Exception>? onError=null)
    {
        var estimator=new ChargingEstimator(options);
        try
        {
            var path=Path.Combine(folder,FileName);
            if(File.Exists(path) && new FileInfo(path).Length<=MaximumBytes)
            {
                var samples=JsonSerializer.Deserialize<ChargingObservation[]>(File.ReadAllText(path));
                if(samples is null || samples.Any(s=>s is null)) throw new JsonException();
                estimator.Restore(samples,now);
            }
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or JsonException) { onError?.Invoke(error); }
        return estimator;
    }
    internal static void Save(string folder,ChargingEstimator estimator,Action<Exception>? onError=null)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path=Path.Combine(folder,FileName);
            File.WriteAllText(path+".tmp",JsonSerializer.Serialize(estimator.History));
            File.Move(path+".tmp",path,true);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException) { onError?.Invoke(error); }
    }
}
