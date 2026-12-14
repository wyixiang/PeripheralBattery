using System.Text.Json;
namespace PeripheralBattery;
internal sealed class Preferences
{
    public int Offset { get; set; }
    public bool Locked { get; set; }
    public bool Visible { get; set; }=true;
    public string Theme { get; set; }="system";
    public string? MonitorIdentity { get; set; }
    public string? MonitorDevice { get; set; }
    public ChargingEstimateOptions ChargingEstimate { get; set; }=new();
    internal static string Folder => AppDataPaths.Folder;
    internal static string FilePath => Path.Combine(Folder,"preferences.json");
    internal static Preferences Load()
    {
        // Program already imports validated legacy settings before creating the widget.
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath))??new(); }
        catch { return new(); }
    }
    internal void Save()=>SaveTo(FilePath);
    internal bool SaveTo(string path)
    {
        var temp=path+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp,JsonSerializer.Serialize(this,new JsonSerializerOptions { WriteIndented=true }));
            File.Move(temp,path,true);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning("Preferences save failed: {0}",e.GetType().Name);
            return false;
        }
    }
}
