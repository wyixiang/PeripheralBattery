using PeripheralBattery;
int checks=0;
void Check(bool condition,string name) { if(!condition) throw new Exception(name); checks++; }
void Reject(Action action,string name) { try { action(); } catch(InvalidDataException) { checks++; return; } throw new Exception("Accepted invalid data: "+name); }
var pair=BatteryProtocol.ParsePairing(Convert.FromHexString("A00001000E1C0305"));
Check(pair.Count==1 && pair[0].ProductId==7182 && pair[0].ControlReport==3,"actual receiver capture");
Check(BatteryProtocol.ParsePairing(Convert.FromHexString("A0000000")).Count==0,"unpaired receiver");
Check(BatteryProtocol.ParsePairing(Convert.FromHexString("A00002000E1C0305651D0204")).Count==1,"ignore paired keyboard");
Reject(()=>BatteryProtocol.ParsePairing(Convert.FromHexString("A00002000E1C0305")),"truncated pairing");
Reject(()=>BatteryProtocol.ParsePairing(Convert.FromHexString("A000FF7F")),"invalid count");
Reject(()=>BatteryProtocol.ParsePairing(Convert.FromHexString("A1000000")),"wrong command");
var power=BatteryProtocol.ParsePower(Convert.FromHexString("120700005C0214E40F000001"));
Check(power.Percent==92 && !power.Charging && power.Millivolts==4068,"actual battery capture");
Check(BatteryProtocol.ParsePower(Convert.FromHexString("12070000640214E40F010001")).Charging,"charging");
Check(BatteryProtocol.ParsePower(Convert.FromHexString("12070000000214E40F000001")).Percent==0,"empty battery");
Reject(()=>BatteryProtocol.ParsePower(Convert.FromHexString("12070000FF0214E40F000001")),"offline sentinel");
Reject(()=>BatteryProtocol.ParsePower(Convert.FromHexString("120700005C0214E40F020001")),"bad charging flag");
Reject(()=>BatteryProtocol.ParsePower(Convert.FromHexString("120700005C0214E40F")),"truncated battery");
Reject(()=>BatteryProtocol.ParsePower(Convert.FromHexString("120100005C0214E40F000001")),"keyboard response");

var razerLevel = RazerProtocol.Request(RazerProtocol.BatteryLevel);
Check(razerLevel.Length == 91 && razerLevel[2] == 0x1f && razerLevel[7] == 7 && razerLevel[8] == 0x80 && razerLevel[89] == 0x85,
    "Viper V3 Pro battery request");
razerLevel[1] = 2;
razerLevel[10] = 140;
razerLevel[89] ^= 140;
Check(RazerProtocol.TryReadResponse(razerLevel, RazerProtocol.BatteryLevel, out byte level) && RazerProtocol.ToPercent(level) == 55,
    "Viper V3 Pro reports 0–255 battery units");
Check(RazerProtocol.ToPercent(255) == 100 && RazerProtocol.ToPercent(1) == 0, "Razer battery scaling at the endpoints");
Check(!RazerProtocol.TryReadResponse(razerLevel, RazerProtocol.ChargingStatus, out _), "Razer rejects another command's response");
Check(!RazerProtocol.TryReadResponse(razerLevel.AsSpan(0, 90), RazerProtocol.BatteryLevel, out _), "Razer rejects truncated reports");
razerLevel[89] ^= 1;
Check(!RazerProtocol.TryReadResponse(razerLevel, RazerProtocol.BatteryLevel, out _), "Razer rejects a corrupted response");
razerLevel[10] = 0;
razerLevel[89] = 0x85;
Check(!RazerProtocol.TryReadResponse(razerLevel, RazerProtocol.BatteryLevel, out _), "Razer receiver zero sentinel is not live battery data");
var razerCharge = RazerProtocol.Request(RazerProtocol.ChargingStatus);
razerCharge[1] = 2;
Check(razerCharge[89] == 0x81 && RazerProtocol.TryReadResponse(razerCharge, RazerProtocol.ChargingStatus, out byte charging) && charging == 0,
    "Razer accepts a valid not-charging response");
razerCharge[10] = 1;
razerCharge[89] ^= 1;
Check(RazerProtocol.TryReadResponse(razerCharge, RazerProtocol.ChargingStatus, out charging) && charging == 1,
    "Razer accepts a valid charging response");
razerCharge[1] = 1;
Check(!RazerProtocol.TryReadResponse(razerCharge, RazerProtocol.ChargingStatus, out _), "Razer retries a busy receiver");

var cherryRequest=CherryProtocol.PowerRequest();
Check(cherryRequest.Length==64 && cherryRequest[0]==4 && cherryRequest[3]==0x1a && cherryRequest[4]==6 && cherryRequest[5]==0 && cherryRequest[6]==0,"read only power command");
Check(cherryRequest.Skip(3).Sum(v=>(int)v)==(cherryRequest[1]|cherryRequest[2]<<8),"CHERRY request checksum");
var cherryResponse=Convert.FromHexString("0420001A060000004E01000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");
var cherryPower=CherryProtocol.ParsePower(cherryResponse);
Check(cherryPower.Percent==78 && cherryPower.Charging,"CHERRY actual MX 10.1 capture, confirmed on keyboard display");
cherryResponse[9]=0; Check(!CherryProtocol.ParsePower(cherryResponse).Charging,"CHERRY not charging");
cherryResponse[9]=2; Check(CherryProtocol.ParsePower(cherryResponse).Charging,"CHERRY charge state 2");
cherryResponse[8]=100; Check(CherryProtocol.ParsePower(cherryResponse).Percent==100,"CHERRY full battery");
cherryResponse[8]=0; Check(CherryProtocol.ParsePower(cherryResponse).Percent==0,"CHERRY empty battery");
cherryResponse[8]=255; Reject(()=>CherryProtocol.ParsePower(cherryResponse),"CHERRY invalid battery");
cherryResponse[8]=78; cherryResponse[9]=255; Reject(()=>CherryProtocol.ParsePower(cherryResponse),"CHERRY invalid charge state");
cherryResponse[9]=0; cherryResponse[3]=0x1b; Reject(()=>CherryProtocol.ParsePower(cherryResponse),"unrelated CHERRY command");
cherryResponse[3]=0x1a; Reject(()=>CherryProtocol.ParsePower(cherryResponse[..12]),"truncated CHERRY report");
cherryResponse[7]=255;
try { CherryProtocol.ParsePower(cherryResponse); throw new Exception("Accepted CHERRY device error"); } catch(IOException) { checks++; }
Check(!CherryProtocol.IsPowerResponse(Convert.FromHexString("143F3F000000000000000000000000000000000000")),"unrelated feature report is not battery data");
Check(CherryDeviceSupport.IsWiredMx100(0x00bb,1,6),"actual MX 10.0 USB keyboard collection");
Check(!CherryDeviceSupport.IsWiredMx100(0x01ef,1,6),"MX 10.1 must not be classified as batteryless");
Check(!CherryDeviceSupport.IsWiredMx100(0x00bb,1,2),"mouse collection is not a wired keyboard");
Check(!CherryDeviceSupport.IsMx101BatteryInterface(0x00bb,0xff1c,0x92,64,64),"never send MX 10.1 power request to MX 10.0 despite identical vendor caps");
Check(CherryDeviceSupport.IsMx101BatteryInterface(0x01ef,0xff1c,0x92,64,64),"keep verified MX 10.1 battery interface");
Check(!CherryDeviceSupport.IsMx101BatteryInterface(0x01ef,1,6,64,64),"never query keyboard input collection");
Check(!CherryDeviceSupport.IsMx101BatteryInterface(0x01ef,0xff1c,0x92,64,32),"reject incompatible report size");
Check(!CherryDeviceSupport.IsMx101BatteryInterface(0xffff,0xff1c,0x92,64,64),"unknown model must not receive power command");
var wired=new DeviceState("CHERRY MX 10.0 RGB",0x00bb,null,DateTimeOffset.Now,"USB 有线连接（无需电池）");
Check(wired.IsWired && wired.Power is null && wired.ValueText=="有线" && wired.ConnectionText=="USB 供电","wired status carries no fabricated percentage");
var wireless=new DeviceState("CHERRY MX 10.1",0x01ef,new BatteryReading(78,true,0),DateTimeOffset.Now,"CHERRY HID 设备接口");
Check(!wireless.IsWired && wireless.ValueText=="78%" && wireless.ConnectionText=="正在充电","wireless percentage and charging preserved");
Check((wireless with { Power=new BatteryReading(0,false,0) }).ValueText=="0%","empty battery must not become wired");
var journalFolder=Path.Combine(Path.GetTempPath(),"PeripheralBattery-check-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(journalFolder);
try
{
    var time=DateTimeOffset.Parse("2026-11-10T14:00:00+08:00");
    RunSnapshot ReadSnapshot()=>System.Text.Json.JsonSerializer.Deserialize<RunSnapshot>(File.ReadAllText(Path.Combine(journalFolder,"session.json")))!;
    string Events()=>File.ReadAllText(Path.Combine(journalFolder,"lifecycle.jsonl"));
    var preferencesPath=Path.Combine(journalFolder,"preferences.json");
    var preferences=new Preferences { Offset=18 };
    Check(preferences.SaveTo(preferencesPath),"initial settings save");
    var saved=File.ReadAllText(preferencesPath);
    preferences.Offset=51;
    using(var held=File.Open(preferencesPath,FileMode.Open,FileAccess.Read,FileShare.Read))
        Check(!preferences.SaveTo(preferencesPath) && File.ReadAllText(preferencesPath)==saved,"a locked preference file retains the previous settings without crashing");
    Check(preferences.SaveTo(preferencesPath) && System.Text.Json.JsonSerializer.Deserialize<Preferences>(File.ReadAllText(preferencesPath))?.Offset==51,"settings can be updated once the lock clears");
    var journal=new RunHistory(journalFolder,"test",()=>time);
    journal.RecordStartup(new LaunchEnvironment(null,false,null),new DataLocation(journalFolder,journalFolder));
    Check(ReadSnapshot().Phase=="running" && journal.Previous is null && ReadSnapshot().Launch?.InJob==false && ReadSnapshot().DataLocation?.ActualDirectory==journalFolder,"first run records startup with actual launch and storage diagnostics");
    time=time.AddSeconds(30); journal.Heartbeat(true);
    Check(ReadSnapshot().HeartbeatAt==time && ReadSnapshot().Busy,"heartbeat persists liveness even while read is busy");
    journal.CardState("hidden-for-fullscreen");
    long stateLength=new FileInfo(Path.Combine(journalFolder,"lifecycle.jsonl")).Length;
    journal.CardState("hidden-for-fullscreen");
    Check(ReadSnapshot().CardState=="hidden-for-fullscreen" && new FileInfo(Path.Combine(journalFolder,"lifecycle.jsonl")).Length==stateLength,"visibility cause persisted and duplicate events coalesced");
    journal.RequestExit("command-line --exit"); journal.MarkCleanupComplete(); journal.ObserveExit(0); journal.Finish("fallback",0); journal.Finish("process-exit",0);
    Check(ReadSnapshot().Phase=="exited" && ReadSnapshot().ExitReason=="command-line --exit" && ReadSnapshot().EndedAt==time,"explicit exit cause survives cleanup");
    Check(Events().Split("process-ended").Length==2,"finish is idempotent");
    var clean=new RunHistory(journalFolder,"test",()=>time);
    Check(clean.Previous?.Phase=="exited" && !Events().Contains("previous-run-incomplete"),"clean previous exit is not falsely marked a crash");
    clean.CardState("visible"); clean.Heartbeat(false);
    // Simulate a hard kill: abandon the running journal without calling Finish.
    var afterKill=new RunHistory(journalFolder,"test",()=>time.AddMinutes(1));
    Check(afterKill.Previous?.Phase=="running" && afterKill.Previous.CardState=="visible" && Events().Contains("previous-run-incomplete"),"missing exit is detected without inventing a cause");
    Check(File.Exists(Path.Combine(journalFolder,"previous-session.json")),"previous run snapshot is retained");
    afterKill.Crash("wpf-dispatcher-unhandled-exception",new InvalidOperationException("simulated failure"));
    afterKill.Finish("main-returned",0);
    Check(ReadSnapshot().Phase=="crashed" && ReadSnapshot().ExitCode==1 && ReadSnapshot().LastException!.Contains("InvalidOperationException") && !ReadSnapshot().LastException!.Contains("simulated failure"),"fatal cause survives zero-code cleanup without copying exception messages");
    var afterCrash=new RunHistory(journalFolder,"test",()=>time);
    Check(afterCrash.Previous?.ExitReason=="wpf-dispatcher-unhandled-exception","next startup keeps exact prior crash cause");
    File.WriteAllText(Path.Combine(journalFolder,"session.json"),"{corrupt");
    var afterCorrupt=new RunHistory(journalFolder,"test",()=>time);
    Check(ReadSnapshot().Phase=="running" && Events().Contains("cache-read-error"),"corrupt cache cannot block startup");
    var bounded=new RunHistory(journalFolder,"test",()=>time,maxLogBytes:800);
    for(int i=0;i<20;i++) bounded.Note("sample",new string('x',150));
    Check(File.Exists(Path.Combine(journalFolder,"lifecycle.previous.jsonl")) && new FileInfo(Path.Combine(journalFolder,"lifecycle.jsonl")).Length<1500,"history rotates and keeps one previous file");
    var blockedPath=Path.Combine(journalFolder,"not-a-directory"); File.WriteAllText(blockedPath,"blocked");
    var unavailable=new RunHistory(blockedPath,"test",()=>time);
    unavailable.Heartbeat(false); unavailable.Note("test"); unavailable.RequestExit("test"); unavailable.MarkCleanupComplete(); unavailable.ObserveExit(0); unavailable.Finish("fallback",0);
    Check(unavailable.Snapshot.Phase=="exited","unwritable diagnostics never prevent startup or exit");
    var unexpected=new RunHistory(journalFolder,"test",()=>time);
    unexpected.MarkCleanupComplete(); unexpected.ObserveExit(0); unexpected.Finish("message-loop-returned",0);
    Check(ReadSnapshot().Phase=="unexpected-exit","zero exit code and successful cleanup without a request are not a normal exit");
    var afterUnexpected=new RunHistory(journalFolder,"test",()=>time);
    Check(afterUnexpected.Previous?.Phase=="unexpected-exit" && Events().Contains("previous-run-abnormal"),"next startup classifies an unrequested exit as abnormal");
    afterUnexpected.RequestExit("user-menu-exit"); afterUnexpected.Finish("process-exit",0);
    Check(ReadSnapshot().Phase=="incomplete-exit" && ReadSnapshot().ExitRequestedAt==time && !ReadSnapshot().CleanupCompleted,"exit request without completed cleanup is distinct");
    var pending=new RunHistory(journalFolder,"test",()=>time);
    pending.RequestExit("windows-session-ending");
    var interrupted=new RunHistory(journalFolder,"test",()=>time);
    Check(interrupted.Previous?.Phase=="stopping" && interrupted.Previous.EndedAt is null,"requested but never finalized exit remains incomplete");
    interrupted.RequestExit("user-menu-exit"); interrupted.MarkCleanupComplete(); interrupted.ObserveExit(1); interrupted.Finish("process-exit",0);
    Check(ReadSnapshot().Phase=="unexpected-exit" && ReadSnapshot().ExitCode==1,"observed nonzero exit is not overwritten by zero-code cleanup");
    Exception secret;
    try { throw new InvalidOperationException("token=DO_NOT_LOG_PAYLOAD https://private.invalid/?key=DO_NOT_LOG_PAYLOAD",new IOException("DO_NOT_LOG_PAYLOAD")); }
    catch(Exception error) { error.Data["credentials"]="DO_NOT_LOG_PAYLOAD"; secret=error; }
    var safe=new RunHistory(journalFolder,"test",()=>time);
    safe.Note("recoverable-task",error:secret);
    Check(!File.ReadAllText(Path.Combine(journalFolder,"session.json")).Contains("DO_NOT_LOG_PAYLOAD") && !Events().Contains("DO_NOT_LOG_PAYLOAD"),"Note never writes exception messages, Data or URLs");
    var diagnostic=ExceptionDiagnostics.Capture(secret);
    Check(diagnostic.Type.EndsWith("InvalidOperationException") && diagnostic.HResult==secret.HResult && diagnostic.Stack.Any(s=>s.Contains("Main")) && diagnostic.Inner.Single().Type.EndsWith("IOException"),"diagnostics retain exception types, HResult, actual stack and inner exception identity");
    safe.Crash("fatal",secret); string fatal=ReadSnapshot().LastException!;
    safe.Note("late-cleanup",error:new Exception("another private message")); safe.MarkCleanupComplete(); safe.ObserveExit(0); safe.Finish("cleanup",0);
    Check(ReadSnapshot().LastException==fatal && ReadSnapshot().Phase=="crashed" && ReadSnapshot().ExitCode==1,"cleanup and recoverable errors never overwrite fatal identity");
    Check(!Events().Contains("DO_NOT_LOG_PAYLOAD"),"Crash shares the same redaction boundary");
    var legacy=ReadSnapshot() with { LastException="DO_NOT_LOG_PAYLOAD",DiagnosticFormat=0 };
    File.WriteAllText(Path.Combine(journalFolder,"session.json"),System.Text.Json.JsonSerializer.Serialize(legacy));
    var upgraded=new RunHistory(journalFolder,"test",()=>time);
    Check(upgraded.Previous?.LastException is null && !File.ReadAllText(Path.Combine(journalFolder,"previous-session.json")).Contains("DO_NOT_LOG_PAYLOAD"),"legacy raw exception text is not copied into new diagnostic records");
    var legacyExited=upgraded.Snapshot with { Phase="exited",ExitCode=0,DiagnosticFormat=0,CleanupCompleted=false,ExitObserved=false,ExitRequestedAt=null };
    File.WriteAllText(Path.Combine(journalFolder,"session.json"),System.Text.Json.JsonSerializer.Serialize(legacyExited));
    _=new RunHistory(journalFolder,"test",()=>time);
    Check(Events().Contains("previous-exit-unverified"),"an old exited label without completion evidence is not silently accepted as normal");
}
finally { foreach(var file in Directory.EnumerateFiles(journalFolder)) File.Delete(file); Directory.Delete(journalFolder); }
ChargingChecks.Run(Check);
Console.WriteLine($"PASS: {checks} protocol, device-state, lifecycle and charging checks");
