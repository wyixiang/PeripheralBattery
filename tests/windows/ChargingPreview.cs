using W=System.Windows;
using C=System.Windows.Controls;
using M=System.Windows.Media;
using B=System.Windows.Media.Imaging;
namespace PeripheralBattery;

internal static class ChargingPreview
{
    internal static void Render(string folder)
    {
        Directory.CreateDirectory(folder);
        var app=new W.Application { ShutdownMode=W.ShutdownMode.OnExplicitShutdown };
        var now=DateTimeOffset.Parse("2026-12-08T12:00:00+08:00");
        var scenarios=new (string Name,int Percent,ChargingEstimate? Estimate,string? Error)[]
        {
            ("采集进度",48,new(false,null,now),null),
            ("分钟预计",48,new(false,TimeSpan.FromMinutes(26),now),null),
            ("小时预计",72,new(false,TimeSpan.FromMinutes(83),now),null),
            ("已充满",100,new(true,TimeSpan.Zero,now),null),
            ("离线",48,null,"离线"),
            ("0% 边界",0,null,null),
            ("100% 边界",100,null,null)
        };
        const int sheetHeight=620;
        var sheet=new C.Canvas { Width=720,Height=sheetHeight,Background=M.Brushes.White };
        for(int theme=0;theme<2;theme++)
        {
            bool dark=theme==1; var palette=new Palette(dark); double x=theme*360;
            Add(sheet,new C.Border { Width=360,Height=sheetHeight,Background=Palette.Brush(dark?"#20252B":"#E9EFF4") },x,0);
            Add(sheet,new C.TextBlock { Text=dark?"深色 · 实际尺寸":"浅色 · 实际尺寸",FontSize=14,Foreground=palette.Text },x+20,14);
            for(int i=0;i<scenarios.Length;i++)
            {
                var sample=scenarios[i];
                var context=Context(dark,sample.Percent,sample.Estimate,sample.Error,now);
                var dock=new DockWindow(context); context.Dock=dock;
                dock.Content=null; dock.Surface.Width=dock.CardWidth; dock.Surface.Height=40;
                Add(sheet,new C.TextBlock { Text=sample.Name,FontSize=11,Foreground=palette.Muted },x+20,48+i*70);
                Add(sheet,dock.Surface,x+20,67+i*70);
            }
            var wireless=Context(dark,60,new(false,TimeSpan.FromMinutes(26),now),null,now);
            wireless.KeyboardState=new("无线键盘",2,new(79,true,0),now,"设备接口");
            var wirelessDock=new DockWindow(wireless); wireless.Dock=wirelessDock;
            wirelessDock.Content=null; wirelessDock.Surface.Width=wirelessDock.CardWidth; wirelessDock.Surface.Height=40;
            Add(sheet,new C.TextBlock { Text="无线键盘 · 保留电量区",FontSize=11,Foreground=palette.Muted },x+20,538);
            Add(sheet,wirelessDock.Surface,x+20,557);
        }
        Save(sheet,720,sheetHeight,Path.Combine(folder,"charging-taskbar-preview.png"));
        var detailsSheet=new C.Canvas { Width=760,Height=560,Background=Palette.Brush("#E9EFF4") };
        for(int theme=0;theme<2;theme++)
        {
            bool dark=theme==1; double x=theme*380;
            Add(detailsSheet,new C.Border { Width=380,Height=560,Background=Palette.Brush(dark?"#20252B":"#E9EFF4") },x,0);
            var context=Context(dark,48,new(false,TimeSpan.FromMinutes(26),now),null,now);
            context.Dock=new DockWindow(context);
            var details=new DetailsWindow(context); details.Content=null;
            details.Surface.Width=360;
            details.Surface.Measure(new W.Size(360,double.PositiveInfinity));
            details.Surface.Height=details.Surface.DesiredSize.Height;
            Add(detailsSheet,details.Surface,x+10,15);
        }
        Save(detailsSheet,760,560,Path.Combine(folder,"charging-details-preview.png"));
        foreach(var window in app.Windows.Cast<W.Window>().ToArray()) window.Hide();
        app.Shutdown();
        Console.WriteLine("Rendered actual production card and details in both themes.");
    }
    static WidgetContext Context(bool dark,int percent,ChargingEstimate? estimate,string? error,DateTimeOffset now)=>new()
    {
        IsDark=dark,
        State=new("预览鼠标",1,new(percent,estimate is not null,0),now,"设备接口"),
        KeyboardState=new("USB 键盘",2,null,now,"USB 供电"),
        MouseCharge=estimate,Error=error
    };
    static void Add(C.Canvas canvas,W.UIElement element,double x,double y) { C.Canvas.SetLeft(element,x); C.Canvas.SetTop(element,y); canvas.Children.Add(element); }
    static void Save(W.FrameworkElement content,int width,int height,string path)
    {
        content.Measure(new W.Size(width,height)); content.Arrange(new W.Rect(0,0,width,height)); content.UpdateLayout();
        var bitmap=new B.RenderTargetBitmap(width,height,96,96,M.PixelFormats.Pbgra32); bitmap.Render(content);
        var png=new B.PngBitmapEncoder(); png.Frames.Add(B.BitmapFrame.Create(bitmap));
        using var file=File.Create(path); png.Save(file);
    }
}
