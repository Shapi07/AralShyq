using System.Windows.Controls.Primitives;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

partial class Dock {
    readonly Stopwatch watch=new Stopwatch();
    bool watchMode;
    TimeSpan? paused;
    string edge;
    DateTime hideMessage;
    void Message(string text){
        var label=Find<TextBlock>("Status");
        label.Text=text;
        label.Visibility=Visibility.Visible;
        hideMessage=DateTime.UtcNow.AddSeconds(3);
    }
    void DisplayTime(){
        if(DateTime.UtcNow>hideMessage) Find<TextBlock>("Status").Visibility=Visibility.Collapsed;
        var remaining=end.HasValue ? end.Value-DateTime.UtcNow : paused;
        bool actions=watchMode || remaining.HasValue || done;
        Find<UniformGrid>("Presets").Visibility=actions ? Visibility.Collapsed : Visibility.Visible;
        Find<UniformGrid>("Actions").Visibility=actions ? Visibility.Visible : Visibility.Collapsed;
        var pause=Find<Button>("Pause");
        pause.IsEnabled=watchMode || !done;
        pause.Content=watchMode ? (watch.IsRunning?"Пауза":watch.ElapsedTicks>0?"Продолжить":"Старт") : done?"Готово":paused.HasValue?"Продолжить":"Пауза";
        string countdown=Logic.Left(remaining.GetValueOrDefault().TotalSeconds);
        string elapsed=Logic.Duration(watch.Elapsed.TotalSeconds);
        Find<TextBlock>("TimeValue").Text=watchMode ? elapsed : countdown;
        Find<TextBlock>("Clock").Text=done?"Готово":remaining.HasValue?(paused.HasValue?"Ⅱ ":"")+countdown:watch.IsRunning?elapsed:DateTime.Now.ToString("HH:mm");
    }
    void SelectMode(bool stopwatch){
        watchMode=stopwatch;
        foreach(string name in new[]{"TimerTab","WatchTab"}){
            var b=Find<Button>(name);
            bool active=(name=="WatchTab")==watchMode;
            b.Background=active?new SolidColorBrush(Color.FromRgb(37,70,63)):Brushes.Transparent;
            b.Foreground=active?new SolidColorBrush(Color.FromRgb(128,245,212)):Brushes.White;
        }
        DisplayTime();
    }
    void ShowSection(bool music){
        ClosePicker();
        var player=Find<Border>("MusicCard");
        var tools=Find<StackPanel>("ToolsPane");
        var active=music?(FrameworkElement)player:tools;
        if(active.Visibility==Visibility.Visible) return;
        var pages=Find<Grid>("Pages");
        double prior=pages.ActualHeight;
        player.Visibility=music?Visibility.Visible:Visibility.Collapsed;
        tools.Visibility=music?Visibility.Collapsed:Visibility.Visible;
        foreach(string name in new[]{"MusicTab","ToolsTab"}){
            var b=Find<Button>(name);
            bool selected=(name=="MusicTab")==music;
            b.Background=selected?new SolidColorBrush(currentTone.HasValue?Blend(RGB(0x11161D),currentTone.Value,.35):RGB(0x294844)):Brushes.Transparent;
            b.Foreground=selected?new SolidColorBrush(currentTone.HasValue?Blend(currentTone.Value,Colors.White,.67):RGB(0x98F6D8)):Brushes.LightGray;
            b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        }
        Find<ScrollViewer>("Viewport").ScrollToTop();
        if(pages.IsVisible && (!testing || motionTest) && SystemParameters.ClientAreaAnimation){
            active.Measure(new Size(336,double.PositiveInfinity));
            var resize=new System.Windows.Media.Animation.DoubleAnimation(prior,active.DesiredSize.Height,TimeSpan.FromMilliseconds(250)){
                EasingFunction=new System.Windows.Media.Animation.CubicEase(),
                FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop
            };
            pages.BeginAnimation(FrameworkElement.HeightProperty,resize);
            var slide=new TranslateTransform();
            active.RenderTransform=slide;
            var time=TimeSpan.FromMilliseconds(210);
            slide.BeginAnimation(TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(music?-10:10,0,time){EasingFunction=new System.Windows.Media.Animation.CubicEase()});
            active.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.1,1,time));
        }
    }
    bool HandleAction(string name){
        switch(name){
            case "MusicTab": case "ToolsTab": ShowSection(name=="MusicTab"); break;
            case "BackTen": case "ForwardTen": SkipSeconds(name=="BackTen"?-10:10); break;
            case "TimerTab": case "WatchTab": SelectMode(name=="WatchTab"); break;
            case "Pause":
                if(watchMode){ if(watch.IsRunning) watch.Stop(); else watch.Start(); }
                else if(end.HasValue){ paused=end.Value-DateTime.UtcNow; end=null; }
                else if(paused.HasValue){ end=DateTime.UtcNow+paused.Value; paused=null; }
                break;
            case "Reset":
                if(watchMode) watch.Reset();
                else { end=null; paused=null; done=false; }
                break;
            case "Position":
                OpenSettings();
                break;
            case "West": case "East": case "North":
                edge=name;
                foreach(string option in new[]{"West","North","East"}){
                    var choice=Find<Button>(option);
                    if(name==option) choice.Background=new SolidColorBrush(Color.FromRgb(37,79,70));
                    else choice.ClearValue(Control.BackgroundProperty);
                }
                centerX=top=null;
                Center();
                break;
            default:return false;
        }
        DisplayTime();
        return true;
    }
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    void SetupKey(){
        var hwnd=new WindowInteropHelper(win).Handle;
        HwndSource.FromHwnd(hwnd).AddHook(KeyMessage);
        if(!RegisterHotKey(hwnd,1,0x4003,0x44)){
            Find<TextBlock>("Hint").Text="Ctrl + Alt + D уже используется";
            return;
        }
        win.Closing+=delegate {UnregisterHotKey(hwnd,1);};
    }
    bool layoutPending;
    IntPtr KeyMessage(IntPtr hwnd,int msg,IntPtr id,IntPtr data,ref bool handled){
        // WM_DISPLAYCHANGE and WM_DPICHANGED arrive before WPF finishes layout.
        if((msg==0x007E || msg==0x02E0) && !layoutPending){
            layoutPending=true;
            win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate{
                layoutPending=false;
                if(!win.IsLoaded)return;
                Find<ScrollViewer>("Viewport").MaxHeight=Math.Max(150,WorkArea().Height/Zoom-65);
                Center();
                if(desktopClock!=null)PlaceClock();
                if(launcher!=null)CreateLauncher();
            }));
        }
        if(msg==0x312 && id.ToInt32()==1){
            handled=true;
            if(win.IsVisible){TogglePanel();if(Expanded)win.Activate();}else OpenFromTray(true);
        }
        return IntPtr.Zero;
    }
}
