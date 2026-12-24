using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Dock {
    delegate bool EnumProc(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f,IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int WindowStyleBits(IntPtr h,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder text,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder text,int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr handle,int flags,StringBuilder name,ref int len);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetApplicationUserModelId(IntPtr process,ref int size,StringBuilder id);
    static readonly StringComparer ignoreCase=StringComparer.OrdinalIgnoreCase;
    class DockApp {
        public string key,path;
        public List<IntPtr> windows=new List<IntPtr>();
    }
    static string WindowLabel(IntPtr h){
        var text=new StringBuilder(512);
        GetWindowText(h,text,text.Capacity);
        return text.ToString();
    }
    static string AppKey(string path){
        switch(Path.GetFileName(path).ToLowerInvariant()){
            case "calculatorapp.exe":case "calculator.exe":if(path.IndexOf("\\WindowsApps\\",StringComparison.OrdinalIgnoreCase)>=0)return Path.Combine(Environment.SystemDirectory,"calc.exe");break;
            case "notepad.exe":if(path.IndexOf("\\WindowsApps\\",StringComparison.OrdinalIgnoreCase)>=0)return Path.Combine(Environment.SystemDirectory,"notepad.exe");break;
        }
        return path;
    }
    static List<DockApp> ScanWindows(){
        var apps=new List<DockApp>();
        int self;
        using(var current=Process.GetCurrentProcess())self=current.Id;
        var cls=new StringBuilder(128);
        var buf=new StringBuilder(2048);
        EnumWindows((h,data)=>{
            int pid,cloaked;
            GetWindowThreadProcessId(h,out pid);
            if(pid==self || !IsWindowVisible(h))return true;
            int flags=WindowStyleBits(h,-20);
            if((flags&0x40000)==0 && ((flags&0x8000080)!=0 || GetWindow(h,4)!=IntPtr.Zero))return true;
            if(DwmGetWindowAttribute(h,14,out cloaked,4)==0 && cloaked!=0)return true;
            if(GetClassName(h,cls,cls.Capacity)==0)return true;
            string kind=cls.ToString();
            if(kind=="Progman" || kind=="WorkerW" || kind.Contains("TrayWnd") || GetWindowText(h,buf,2)==0)return true;
            string path="",key="#"+pid;
            var process=OpenProcess(0x1000,false,pid);
            if(process!=IntPtr.Zero){
                try{
                    int len=buf.Capacity;
                    if(QueryFullProcessImageName(process,0,buf,ref len)){
                        path=buf.ToString();
                        key=AppKey(path);
                        if(path.EndsWith("\\ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase))key="#"+h;
                        else if(key==path && path.IndexOf("\\WindowsApps\\",StringComparison.OrdinalIgnoreCase)>=0){
                            len=buf.Capacity;
                            if(GetApplicationUserModelId(process,ref len,buf)==0 && buf.ToString().Contains("!"))key="@"+buf;
                        }
                    }
                }finally{CloseHandle(process);}
            }
            var app=apps.Find(a=>ignoreCase.Equals(a.key,key));
            if(app==null){app=new DockApp{key=key,path=path};apps.Add(app);}
            app.windows.Add(h);
            return true;
        },IntPtr.Zero);
        return apps;
    }
    List<DockApp> runningApps=new List<DockApp>();
    readonly Dictionary<string,ImageSource> appIcons=new Dictionary<string,ImageSource>(ignoreCase);
    bool scanning,menuOpen;
    List<string> DockPins(){
        if(!prefs.ContainsKey("dockPins"))return new List<string>{
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
            Path.Combine(Environment.SystemDirectory,"calc.exe"),Path.Combine(Environment.SystemDirectory,"notepad.exe")};
        return ReadPref("dockPins").Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries).ToList();
    }
    void PinApp(string key){
        var list=DockPins();
        if(list.RemoveAll(k=>ignoreCase.Equals(k,key))==0)list.Add(key);
        prefs["dockPins"]=string.Join("|",list);
        SavePrefs();
        if(launcher!=null)CreateLauncher();
    }
    static ImageSource ReadIcon(string file){
        try{
            if(file.StartsWith("@") || !File.Exists(file))return null;
            using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(file)){
                if(icon==null)return null;
                var bitmap=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();return bitmap;
            }
        }catch(Win32Exception){}catch(ArgumentException){}catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    async void LoadAppIcon(string path,Border tile){
        ImageSource icon;
        if(!appIcons.TryGetValue(path,out icon)){
            icon=testing?ReadIcon(path):await Task.Run(()=>ReadIcon(path));
            if(launcher==null && !testing)return;
            if(appIcons.Count>=64)appIcons.Clear();
            appIcons[path]=icon;
        }
        if(icon!=null)tile.Child=new Image{Width=34,Height=34,Source=icon};
    }
    async void RefreshApps(){
        if(scanning || launcher==null || testing || menuOpen)return;
        scanning=true;
        try{
            var next=await Task.Run(()=>ScanWindows());
            if(launcher==null || menuOpen)return;
            // Keep the order stable when focus moves between windows.
            var ordered=next.OrderBy(a=>{
                int i=runningApps.FindIndex(old=>ignoreCase.Equals(old.key,a.key));
                return i<0?int.MaxValue:i;
            }).ToList();
            bool changed=!ordered.Select(a=>a.key).SequenceEqual(runningApps.Select(a=>a.key),ignoreCase);
            runningApps=ordered;
            if(changed)CreateLauncher();
        }catch(Win32Exception ex){Debug.WriteLine(ex);}
        finally{scanning=false;}
    }
    static void FocusApp(IntPtr h){
        if(!IsWindowVisible(h))return;
        if(IsIconic(h))ShowWindowAsync(h,9);
        SetForegroundWindow(h);
    }
    void LaunchApp(string key){
        var app=runningApps.Find(a=>ignoreCase.Equals(a.key,key));
        if(app!=null && app.windows.Count!=0){FocusApp(app.windows[0]);return;}
        if(key.StartsWith("@") && System.Text.RegularExpressions.Regex.IsMatch(key,@"^@[\w.\-]+![\w.\-]+$"))
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"shell:AppsFolder\\"+key.Substring(1));
        else if(key.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && File.Exists(key))Process.Start(key);
        else if(Directory.Exists(key))Process.Start(key);
        else MessageBox.Show(L("Приложение недоступно|Қолданба қолжетімсіз|App unavailable"),"AralShyq");
    }
    void DockMenu(Button button,string key,bool islandPin){
        var menu=new ContextMenu();
        menu.Items.Add(new MenuItem{Header=button.ToolTip,IsEnabled=false});
        button.ContextMenu=menu;
        menu.Opened+=delegate{
            menuOpen=true;
            menu.Items.Clear();
            var app=runningApps.Find(a=>ignoreCase.Equals(a.key,key));
            if(app!=null)foreach(var handle in app.windows){
                var h=handle;
                var item=new MenuItem{Header=new TextBlock{Text=WindowLabel(h),MaxWidth=340,TextTrimming=TextTrimming.CharacterEllipsis}};
                item.Click+=delegate{FocusApp(h);};
                menu.Items.Add(item);
            }
            if(!key.StartsWith("#")){
                if(menu.Items.Count>0)menu.Items.Add(new Separator());
                bool pinned=DockPins().Contains(key,ignoreCase);
                var toggle=new MenuItem{Header=pinned?L("Открепить от Dock|Dock-тан алу|Remove from Dock"):L("Закрепить в Dock|Dock-қа бекіту|Keep in Dock")};
                toggle.Click+=delegate{PinApp(key);};
                menu.Items.Add(toggle);
                if(islandPin)menu.Items.Add(new MenuItem{Header=L("Ярлык острова|Арал таңбашасы|Island shortcut"),IsEnabled=false});
            }
        };
        menu.Closed+=delegate{menuOpen=false;menu.Items.Clear();menu.Items.Add(new MenuItem{Header=button.ToolTip,IsEnabled=false});};
    }
    void AddApps(StackPanel row){
        var keys=DockPins().Concat(pins).Concat(runningApps.Select(a=>a.key)).Distinct(ignoreCase);
        foreach(string id in keys){
            string key=id;
            var app=runningApps.Find(a=>ignoreCase.Equals(a.key,key));
            string path=app==null?key:app.path;
            string name=key.StartsWith("#")?WindowLabel(app.windows[0]):key.StartsWith("@")?key.Substring(1).Split('!')[0]:Path.GetFileNameWithoutExtension(key);
            var b=AddIcon(row,name,path,"\uE8A5",0x354256,delegate{LaunchApp(key);});
            DockMenu(b,key,pins.Contains(key,ignoreCase));
            if(app!=null){
                AttachPreview(b,key);
                var tile=(Border)b.Content;
                b.Content=null;
                var grid=new Grid();
                grid.Children.Add(tile);
                grid.Children.Add(new Border{Width=5,Height=5,CornerRadius=new CornerRadius(3),
                    Background=new SolidColorBrush(RGB(0x93F6D7)),VerticalAlignment=VerticalAlignment.Bottom,
                    HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,-6),IsHitTestVisible=false});
                b.Content=grid;
            }
        }
    }
    void TestDockApps(Action<int> pump){
        prefs["dockSize"]="0";
        string key=Path.Combine(Environment.SystemDirectory,"cmd.exe");
        runningApps.Add(new DockApp{key=key,path=key,windows=new List<IntPtr>{IntPtr.Zero,IntPtr.Zero}});
        CreateLauncher();
        var row=(StackPanel)((Border)launcher.Content).Child;
        var candidate=row.Children.OfType<Button>().Single(b=>object.Equals(b.ToolTip,"cmd"));
        var menu=candidate.ContextMenu;
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
        if(menu.Items.Count!=4)throw new Exception("Grouped app windows");
        var pin=(MenuItem)menu.Items[3];
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
        pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        LoadPrefs();
        launcher.UpdateLayout();
        pump(150);
        row=(StackPanel)((Border)launcher.Content).Child;
        candidate=row.Children.OfType<Button>().Single(b=>object.Equals(b.ToolTip,"cmd"));
        var tile=(Border)((Grid)candidate.Content).Children[0];
        var scale=(ScaleTransform)((TransformGroup)tile.RenderTransform).Children[0];
        var clock=Stopwatch.StartNew();
        int frames=0;
        double last=0,gap=0,peak=1;
        EventHandler trace=delegate{
            double now=clock.Elapsed.TotalMilliseconds;
            if(frames++>0)gap=Math.Max(gap,now-last);
            last=now;peak=Math.Max(peak,scale.ScaleX);
        };
        CompositionTarget.Rendering+=trace;
        for(int cycle=0;cycle<3;cycle++)
        foreach(var ev in new[]{UIElement.MouseEnterEvent,UIElement.MouseLeaveEvent}){
            candidate.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=ev});
            pump(225);
        }
        CompositionTarget.Rendering-=trace;
        Console.WriteLine("Dock hover: {0} frames, max gap {1:0.0} ms, peak {2:0.00}",frames,gap,peak);
        if(SystemParameters.ClientAreaAnimation && (peak<1.1 || Math.Abs(scale.ScaleX-1)>.01))throw new Exception("Dock hover");
        if(DockPins().Count(k=>k==key)!=1)throw new Exception("Dock pin persistence");
        Preview("preview-apps.png",launcher);
        runningApps.Clear();CreateLauncher();
        if(!DockPins().Contains(key))throw new Exception("Closed pin lost");
        PinApp(key);LoadPrefs();
        if(DockPins().Contains(key))throw new Exception("Unpin");
        Console.WriteLine("Dock pin, close and unpin OK");
    }
}
