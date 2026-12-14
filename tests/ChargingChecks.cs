using PeripheralBattery;
using System.Text.Json;

internal static class ChargingChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var start=DateTimeOffset.Parse("2026-12-08T12:00:00+08:00");
        ChargingObservation Sample(int seconds,int percent,bool charging=true,ushort id=1)=>new(id,"fixture",start.AddSeconds(seconds),percent,charging);
        var engine=new ChargingEstimator();
        check(engine.Observe(Sample(0,40)) is {Remaining:null,Full:false},"first reading shows collecting, not a guessed fixed charge rate");
        engine.Observe(Sample(60,42));
        var ready=engine.Observe(Sample(120,44));
        check(ready?.Remaining==TimeSpan.FromMinutes(28) && ready.FullAt==start.AddMinutes(30),"actual linear progress yields remaining time and full-at time");
        check(ready!.CompactText=="充电≈28分","taskbar uses a compact approximate ETA");
        check(engine.Observe(Sample(120,44))?.Remaining==ready.Remaining && engine.History.Count==3,"duplicate polls do not inflate charge speed");
        check(engine.Observe(Sample(150,45,false)) is null && engine.History.Count==0,"unplugging clears the charging estimate");
        check(engine.Observe(Sample(180,100)) is {Full:true,Remaining.TotalMinutes:0,CompactText:"已充满"},"full battery reports complete instead of a negative ETA");
        engine.Reset(); engine.Observe(Sample(0,98)); engine.Observe(Sample(60,98));
        check(engine.Observe(Sample(120,98))?.Remaining is null,"flat high battery is not assigned an invented completion time");
        engine.Reset(); engine.Observe(Sample(0,40)); engine.Observe(Sample(60,41));
        check(engine.Observe(Sample(120,41))?.Remaining is null,"small quantized changes wait for sufficient progress");
        engine.Reset(); engine.Observe(Sample(0,40)); engine.Observe(Sample(60,42)); engine.Observe(Sample(120,44));
        check(engine.Observe(Sample(150,43))?.Remaining is null && engine.History.Count==1,"a gauge decrease starts a fresh estimate");
        check(engine.Observe(Sample(180,44,id:2))?.Remaining is null && engine.History.Count==1,"a different device cannot reuse another device's rate");
        check(engine.Observe(Sample(400,50,id:2))?.Remaining is null && engine.History.Count==1,"long gaps do not bridge unknown charging conditions");
        check(engine.Observe(Sample(390,51,id:2))?.Remaining is null && engine.History.Count==1,"clock rollback resets the observation window");
        check(engine.Observe(Sample(420,101,id:2)) is null && engine.History.Count==0,"invalid percentages cannot generate an estimate");
        var recent=new ChargingEstimator(new() {RecentWindowMinutes=2,MinimumObservationSeconds=60,MaximumSamples=3});
        foreach(var seconds in new[]{0,30,60,90,120,150}) recent.Observe(Sample(seconds,40+seconds/30));
        check(recent.History.Count==3 && recent.History[0].At==start.AddSeconds(90),"history is bounded and only recent charging progress contributes");
        var slow=new ChargingEstimator();
        slow.Observe(Sample(0,40)); slow.Observe(Sample(60,42)); var earlier=slow.Observe(Sample(120,44));
        slow.Observe(Sample(180,44)); var tapered=slow.Observe(Sample(240,44));
        check(tapered?.Remaining>earlier?.Remaining,"a charging plateau lengthens rather than freezes the ETA");
        var custom=new ChargingEstimator(new() {MinimumObservationSeconds=60,MinimumIncreasePercent=1});
        custom.Observe(Sample(0,50)); custom.Observe(Sample(30,51));
        check(custom.Observe(Sample(60,52))?.Remaining is not null,"sampling thresholds are configurable without device-specific constants");
        var invalidPolicy=new ChargingEstimator(new() {MinimumObservationSeconds=double.NaN});
        check(invalidPolicy.Observe(Sample(0,50)) is {Remaining:null},"invalid estimation settings safely use validated defaults");
        var folder=Path.Combine(Path.GetTempPath(),"PeripheralBattery-charge-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var persisted=new ChargingEstimator(); persisted.Observe(Sample(0,40)); persisted.Observe(Sample(60,42)); persisted.Observe(Sample(120,44));
            ChargeHistoryStore.Save(folder,persisted);
            var loaded=ChargeHistoryStore.Load(folder,new(),start.AddSeconds(150));
            check(loaded.Observe(Sample(150,45))?.Remaining is not null,"fresh actual charging history survives a restart");
            check(ChargeHistoryStore.Load(folder,new(),start.AddMinutes(20)).History.Count==0,"stale cached history is discarded");
            File.WriteAllText(Path.Combine(folder,ChargeHistoryStore.FileName),JsonSerializer.Serialize(new[]{Sample(1000,80)}));
            check(ChargeHistoryStore.Load(folder,new(),start).History.Count==0,"future-dated cached history cannot produce an estimate");
            File.WriteAllText(Path.Combine(folder,ChargeHistoryStore.FileName),"broken");
            check(ChargeHistoryStore.Load(folder,new(),start).History.Count==0,"corrupt charge cache does not prevent the widget from starting");
            File.WriteAllText(Path.Combine(folder,ChargeHistoryStore.FileName),"[null]");
            bool rejected=false;
            check(ChargeHistoryStore.Load(folder,new(),start,_=>rejected=true).History.Count==0 && rejected,"null samples cannot prevent startup");
            var blocked=Path.Combine(folder,"blocked"); File.WriteAllText(blocked,"not a directory");
            bool reported=false; ChargeHistoryStore.Save(blocked,persisted,_=>reported=true);
            check(reported,"cache write errors are reported without losing live progress");
        }
        finally { foreach(var file in Directory.EnumerateFiles(folder)) File.Delete(file); Directory.Delete(folder); }
    }
}
