using W=System.Windows;
using I=System.Windows.Input;
using System.Windows.Threading;
namespace PeripheralBattery;

internal static class Program
{
    internal static HistoryStub? History=>null;
    static int checks;
    static void Check(bool value,string name) { if(!value) throw new Exception(name); checks++; }
    static void Pump()
    {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static I.KeyEventArgs Escape(W.Window window)
    {
        var key=new I.KeyEventArgs(I.Keyboard.PrimaryDevice,W.PresentationSource.FromVisual(window),0,I.Key.Escape) { RoutedEvent=I.Keyboard.PreviewKeyDownEvent };
        window.RaiseEvent(key); return key;
    }
    [STAThread] static void Main(string[] args)
    {
        if(args.Length==2 && args[0]=="--render-previews") { ChargingPreview.Render(args[1]); return; }
        var bar=new Rectangle(-1920,1032,1920,48);
        var ai=new Rectangle(-1200,1034,186,44);
        var left=CardPlacement.Create(bar,260,1,ai);
        Check(left.Left(0)==ai.Left-260-8,"same-screen AI card anchors the default position on a negative-coordinate display");
        var adjacent=CardPlacement.Create(bar,260,1,new Rectangle(400,1034,186,44));
        Check(adjacent==CardPlacement.Create(bar,260,1,null),"a card at the same height on another screen is ignored");
        var nearEdge=new Rectangle(bar.Left+12,1034,186,44);
        Check(CardPlacement.Create(bar,260,1,nearEdge).Left(0)==nearEdge.Right+8,"use the other side if the AI card is at the left edge");
        var scaled=CardPlacement.Create(bar,390,1.5,ai);
        Check(scaled.Left(10)==ai.Left-390-12+15,"gap and manual offsets scale with the taskbar");
        int edge=scaled.Left(int.MinValue);
        Check(scaled.Left(scaled.OffsetFor(edge+30))==edge+30,"an out-of-range preference does not trap the card at the edge");
        var app=new W.Application { ShutdownMode=W.ShutdownMode.OnExplicitShutdown };
        bool asyncComplete=false,wpfContext=false; int before=0,after=0;
        UiDispatch.Post(app.Dispatcher,()=>true,async ()=> { before=Environment.CurrentManagedThreadId; wpfContext=SynchronizationContext.Current is DispatcherSynchronizationContext; await Task.Run(()=>Thread.Sleep(20)); after=Environment.CurrentManagedThreadId; asyncComplete=true; });
        var wait=System.Diagnostics.Stopwatch.StartNew();
        while(!asyncComplete && wait.Elapsed<TimeSpan.FromSeconds(3)) { Pump(); Thread.Sleep(5); }
        Check(asyncComplete && wpfContext && before==after && before==Environment.CurrentManagedThreadId,"initial queued async refresh captures WPF context before the main Run loop");
        var context=new WidgetContext { InspectUi=true };
        var dock=new DockWindow(context) { Left=-20000,Top=-20000 };
        context.Dock=dock;
        Check(dock.Handle==IntPtr.Zero,"reading Handle never creates a native window");
        var batteryWidth=dock.Width;
        context.KeyboardState=new("USB keyboard",2,null,DateTimeOffset.Now,"USB"); dock.Repaint();
        Check(dock.Width<batteryWidth && dock.Width==dock.CardWidth,"wired keyboard compacts the card and shares its width with taskbar positioning");
        context.KeyboardState=new("Wireless keyboard",2,new(100,false,0),DateTimeOffset.Now,"HID"); dock.Repaint();
        Check(dock.Width==batteryWidth,"switching back to a battery keyboard restores space for the percentage and bar");
        dock.Show();
        var originalHandle=dock.Handle;
        Check(originalHandle!=IntPtr.Zero && !dock.ShowInTaskbar,"card has a handle but no independent taskbar button even in inspect mode");
        bool blockedDuringClosing=false;
        dock.Closing+=(_,e)=> { blockedDuringClosing=!dock.CanRestore; e.Cancel=false; };
        dock.Close();
        Check(blockedDuringClosing && !dock.IsDisposed && !dock.IsClosing && dock.Handle==originalHandle,"unexpected Close is cancelled and transient closing state resets");
        dock.DockToTaskbar(); dock.RestoreTopmost();
        Check(!dock.IsDisposed && dock.Handle==originalHandle,"position/restore after cancelled Close retains the same live card");
        dock.Show(); Escape(dock);
        Check(!dock.IsDisposed && dock.IsVisible,"Esc does not destroy the persistent card");
        var details=new DetailsWindow(context) { Left=-20000,Top=-20000,WindowStartupLocation=W.WindowStartupLocation.Manual };
        for(int i=0;i<3;i++) { details.Show(); if(i==1) details.WindowState=W.WindowState.Minimized; else details.Close(); Check(!details.ShowInTaskbar && !details.IsDisposed && !details.IsClosing && !details.IsVisible && details.WindowState==W.WindowState.Normal,"details Close/system minimize dismisses without destroying window or showing taskbar button #"+i); }
        details.Show(); var escaped=Escape(details);
        Check(escaped.Handled && !details.IsDisposed && !details.IsVisible && !dock.IsDisposed,"details Esc dismisses only the floating window");
        int late=0;
        Check(UiDispatch.Post(dock.Dispatcher,()=>!context.IsQuitting,()=> { late++; dock.DockToTaskbar(); dock.RestoreTopmost(); }),"restore can be queued while live");
        context.IsQuitting=true;
        details.Close(); dock.Close(); Pump();
        Check(late==0 && dock.IsDisposed && details.IsDisposed,"queued restore is ignored after real exit and windows are destroyed");
        // Even an obsolete owner accidentally marked live must not resurrect Closed.
        context.IsQuitting=false; context.Settings.Visible=true;
        dock.DockToTaskbar(); dock.RestoreTopmost(); dock.Repaint();
        Check(dock.Handle==IntPtr.Zero && dock.Bounds.IsEmpty && !dock.IsVisible,"Closed instance is rejected without Show or EnsureHandle");
        int updates=0;
        using(var watcher=new TaskbarLayerWatcher(Dispatcher.CurrentDispatcher,()=>updates++,installHooks:false))
        {
            watcher.QueueUpdate(); watcher.QueueUpdate(); Pump();
            Check(updates==1,"layer callbacks coalesce");
            watcher.QueueUpdate(); watcher.Dispose(); Pump(); watcher.QueueUpdate(); Pump();
            Check(updates==1,"disposed layer watcher ignores already queued and new callbacks");
        }
        // Exercise real native hook installation/unhooking in this isolated process.
        using(var hooked=new TaskbarLayerWatcher(Dispatcher.CurrentDispatcher,()=>updates++)) { hooked.Dispose(); hooked.QueueUpdate(); Pump(); }
        Check(updates==1,"native watcher can be disposed repeatedly without reviving callbacks");
        bool rejected=false; int afterShutdown=0; Exception? threadError=null;
        var thread=new Thread(()=>
        {
            try
            {
                var dispatcher=Dispatcher.CurrentDispatcher;
                UiDispatch.Post(dispatcher,()=>true,()=>afterShutdown++,DispatcherPriority.Background);
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                Dispatcher.Run();
                rejected=!UiDispatch.Post(dispatcher,()=>true,()=>afterShutdown++);
            }
            catch(Exception error) { threadError=error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Check(thread.Join(5000) && threadError is null && rejected && afterShutdown==0,"dispatcher shutdown rejects late work and abandons queued restores");
        Console.WriteLine($"PASS: {checks} isolated STA/WPF lifecycle checks");
        app.Shutdown();
    }
}
