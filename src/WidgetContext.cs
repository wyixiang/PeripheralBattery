using System.Diagnostics;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Win32;
namespace PeripheralBattery;

internal sealed class WidgetContext : IDisposable
{
    internal readonly bool InspectUi;
    internal readonly Preferences Settings=Preferences.Load();
    internal DeviceState? State;
    internal string? Error;
    internal DeviceState? KeyboardState;
    internal string? KeyboardError;
    internal bool Busy;
    internal ChargingEstimate? MouseCharge;
    readonly ChargingEstimator chargeEstimator;
    internal bool IsQuitting => stopping || disposed || !UiDispatch.Available(dispatcher);
    internal bool IsDark => Settings.Theme=="dark" || Settings.Theme=="system" && SystemTheme.IsDark;
    internal DockWindow Dock { get; }
    DetailsWindow? details;
    System.Windows.Controls.ContextMenu? menu;
    readonly TaskbarLayerWatcher layerWatcher;
    readonly DispatcherTimer timer=new() { Interval=TimeSpan.FromSeconds(1) };
    readonly Dispatcher dispatcher=System.Windows.Application.Current.Dispatcher;
    readonly List<EventWaitHandle> events=new();
    readonly List<RegisteredWaitHandle> waits=new();
    int tick;
    volatile bool disposed,stopping;
    bool? lastTheme;
    internal WidgetContext(bool inspectUi=false)
    {
        InspectUi=inspectUi;
        chargeEstimator=ChargeHistoryStore.Load(Preferences.Folder,Settings.ChargingEstimate,DateTimeOffset.Now,ChargeHistoryError);
        Dock=new(this);
        layerWatcher=new(System.Windows.Application.Current.Dispatcher,()=>
        {
            if(IsQuitting) return;
            try { Dock.DockToTaskbar(); } catch(Exception e) { Log(e); }
        });
        foreach(var name in new[]{"Show","Menu","Exit"})
        {
            var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PeripheralBattery."+name); events.Add(signal);
            waits.Add(ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>PostUi(()=> { if(name=="Exit") Quit("command-line --exit"); else if(name=="Menu") ShowMenu(); else ShowDetails(); }),null,-1,false));
        }
        SystemEvents.DisplaySettingsChanged+=DisplaysChanged;
        SystemEvents.PowerModeChanged+=PowerChanged;
        timer.Tick+=(_,_)=>
        {
            try
            {
                if(IsQuitting) return;
                if(lastTheme!=IsDark) { lastTheme=IsDark; Repaint(); }
                Dock.DockToTaskbar();
                if(++tick%30==0) { Program.History?.Heartbeat(Busy); _=Refresh(); }
            }
            catch(Exception e) { Log(e); }
        };
        timer.Start(); Dock.Show(); Dock.DockToTaskbar(); PostUi(()=>_=Refresh());
    }
    void PostUi(Action action)=>UiDispatch.Post(dispatcher,()=>!IsQuitting,action);
    void DisplaysChanged(object? sender,EventArgs e) => PostUi(()=> { Dock.PrepareForReconnect(); Dock.DockToTaskbar(); });
    void PowerChanged(object sender,PowerModeChangedEventArgs e)
    {
        if(IsQuitting) return;
        Program.History?.Note("power-mode",e.Mode.ToString());
        if(e.Mode==PowerModes.Resume) PostUi(()=> { Dock.PrepareForReconnect(); _=Refresh(); });
    }
    internal async Task Refresh()
    {
        if(!dispatcher.CheckAccess() || SynchronizationContext.Current is not DispatcherSynchronizationContext) { PostUi(()=>_=Refresh()); return; }
        if(Busy || IsQuitting) return;
        Busy=true; Repaint();
        async Task ReadOne(bool keyboard)
        {
            try
            {
                Func<Task<DeviceState>> reader=keyboard?KeyboardReader.Read:BatteryReader.Read;
                var value=await Task.Run(reader);
                if(IsQuitting) return;
                if(keyboard) { KeyboardState=value; KeyboardError=null; }
                else
                {
                    State=value; Error=null;
                    MouseCharge=value.Power is { } power?chargeEstimator.Observe(new(value.ProductId,value.Source,value.UpdatedAt,power.Percent,power.Charging)):null;
                    if(value.Power is null) chargeEstimator.Reset();
                    ChargeHistoryStore.Save(Preferences.Folder,chargeEstimator,ChargeHistoryError);
                }
            }
            catch(Exception e)
            {
                if(IsQuitting) return;
                string error=e is OperationCanceledException?(keyboard?"键盘":"鼠标")+"休眠、离线或接口忙碌":e.Message;
                if(keyboard) KeyboardError=error;
                else { Error=error; MouseCharge=null; chargeEstimator.Reset(); ChargeHistoryStore.Save(Preferences.Folder,chargeEstimator,ChargeHistoryError); }
                Log(e);
            }
        }
        try { await Task.WhenAll(ReadOne(false),ReadOne(true)); }
        finally
        {
            Busy=false;
            if(!IsQuitting)
            {
                Repaint();
                try
                {
                    Directory.CreateDirectory(Preferences.Folder);
                    File.WriteAllText(Path.Combine(Preferences.Folder,"status.json"),JsonSerializer.Serialize(new { State,Error,KeyboardState,KeyboardError,MouseCharge,Busy,Time=DateTimeOffset.Now },new JsonSerializerOptions { WriteIndented=true }));
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException) { Log(e); }
            }
        }
    }
    internal void Repaint()
    {
        if(IsQuitting) return;
        Dock.Repaint();
        if(details is { IsDisposed:false }) details.Repaint();
    }
    static void ChargeHistoryError(Exception error)=>Program.History?.Note("charging-history-error","充电记录不可用，继续使用本次实时数据",error);
    internal void ShowDetails()
    {
        if(IsQuitting) return;
        // With no tray icon, reopening the app must restore the user's only settings entry.
        if(!Settings.Visible) Change(s=>s.Visible=true);
        Program.History?.Note("details-opened");
        if(details is { CanUse:true }) { details.WindowState=System.Windows.WindowState.Normal; details.Show(); details.Activate(); return; }
        if(details is { IsClosing:true }) return;
        details=new(this); details.Show(); details.Activate();
    }
    internal void ShowMenu()
    {
        if(IsQuitting || !Dock.CanRestore) return;
        if(menu?.IsOpen==true) { menu.IsOpen=false; return; }
        menu=WidgetMenu.Create(this);
        menu.PlacementTarget=Dock;
        menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen=true;
    }
    internal void Change(Action<Preferences> change) { if(IsQuitting) return; change(Settings); Settings.Save(); Repaint(); Dock.DockToTaskbar(); }
    internal static void OpenGearLink()=>Process.Start(new ProcessStartInfo("https://gearlink.asus.com/zh-cn") { UseShellExecute=true });
    internal bool Autostart
    {
        get { using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); return key?.GetValue("PeripheralBattery") is string value && value.Contains(Environment.ProcessPath!,StringComparison.OrdinalIgnoreCase); }
    }
    internal void ToggleAutostart()
    {
        try
        {
            bool enabled=Autostart;
            using var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if(enabled) key.DeleteValue("PeripheralBattery",false); else key.SetValue("PeripheralBattery","\""+Environment.ProcessPath+"\"");
        }
        catch(Exception e) { System.Windows.MessageBox.Show("无法修改开机启动："+e.Message,"外设电量"); }
    }
    internal void BeginStopping()=>stopping=true;
    internal void Quit(string reason="user-menu-exit") { if(IsQuitting) return; Program.History?.RequestExit(reason); BeginStopping(); Dispose(); System.Windows.Application.Current.Shutdown(); }
    internal static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Preferences.Folder);
            var path=Path.Combine(Preferences.Folder,"error.log");
            if(File.Exists(path) && new FileInfo(path).Length>128*1024) File.WriteAllText(path,"");
            File.AppendAllText(path,$"{DateTimeOffset.Now:o} {ExceptionDiagnostics.Describe(e)}\n");
        }
        catch { }
    }
    public void Dispose()
    {
        if(disposed) return; BeginStopping(); disposed=true;
        Program.History?.Note("disposing","清理计时器和窗口");
        timer.Stop();
        layerWatcher.Dispose();
        SystemEvents.DisplaySettingsChanged-=DisplaysChanged; SystemEvents.PowerModeChanged-=PowerChanged;
        foreach(var wait in waits) wait.Unregister(null);
        foreach(var signal in events) signal.Dispose();
        // Release popup capture while WPF input services are still alive. Deferring
        // it to HWND teardown can leave the dispatcher waiting on the pen thread.
        if(menu is not null)
        {
            if(menu.IsMouseCaptureWithin) System.Windows.Input.Mouse.Capture(null);
            menu.IsOpen=false;
        }
        if(details is { IsDisposed:false }) details.Close();
        if(!Dock.IsDisposed) Dock.Close();
        Program.History?.MarkCleanupComplete();
    }
}
