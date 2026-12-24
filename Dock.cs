using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("AralShyq")]
[assembly: AssemblyProduct("AralShyq")]
[assembly: AssemblyFileVersion("1.2.0.0")]

partial class Dock {
    bool testing;
    int ticks;
    bool onBattery;
    DateTime powerRefresh;
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    Window win;
    Logic history = new Logic();
    uint sequence;
    DateTime? end;
    bool done;
    T Find<T>(string name) where T:class { return win.FindName(name) as T; }

    void Refresh(){
        if(Expanded && Find<Border>("MusicCard").IsVisible) SyncVolume();
        if(DateTime.UtcNow>=powerRefresh){
        powerRefresh=DateTime.UtcNow.AddSeconds(15);
        var battery=Forms.SystemInformation.PowerStatus;
        onBattery=battery.PowerLineStatus==Forms.PowerLineStatus.Offline;
        SpectrumRate(onBattery);
        UpdateVinyl();
        float level=battery.BatteryLifePercent;
        Find<TextBlock>("Power").Text=level>=0 && level<=1 && battery.BatteryChargeStatus!=Forms.BatteryChargeStatus.NoSystemBattery
            ? (battery.PowerLineStatus==Forms.PowerLineStatus.Online ? "⚡ " : "") + Math.Round(level*100)+"%" : "AralShyq";
        }
        if(end.HasValue && DateTime.UtcNow>=end.Value){
            done=true;
            ShowSection(false);
            SelectMode(false);
            end=null;
            System.Media.SystemSounds.Exclamation.Play();
        }
        DisplayTime();
        if(Find<CheckBox>("History").IsChecked!=true) return;
        uint current=GetClipboardSequenceNumber();
        if(sequence==current) return;
        try {
            if(Clipboard.ContainsImage()){
                CapturePicture();
            } else if(Clipboard.ContainsText()){
                history.Add(Clipboard.GetText());
                DrawHistory();
            }
            sequence=current;
        } catch(ExternalException) { /* Another process owns the clipboard. Retry next tick. */ }
    }

    void DrawHistory(){
        var panel=Find<StackPanel>("Clips");
        panel.Children.Clear();
        var query=Find<TextBox>("Query").Text.Trim();
        var pictures=Find<System.Windows.Controls.Primitives.UniformGrid>("Pictures");
        pictures.Visibility=filter=="All" && query.Length==0?Visibility.Visible:Visibility.Collapsed;
        foreach(string s in history.Items){
            if(filter!="All" && Logic.Kind(s)!=filter || s.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)<0) continue;
            string value=s;
            var preview=new TextBlock {Text=value.Replace('\n',' ').Replace('\r',' '),Width=300,TextTrimming=TextTrimming.CharacterEllipsis};
            var button=new Button{Content=preview,ToolTip="Скопировать"};
            button.Click+=delegate {
                try {
                    Clipboard.SetText(value);
                    Message("Скопировано");
                } catch(ExternalException){ Message("Буфер занят"); }
            };
            panel.Children.Add(button);
        }
        var empty=Find<TextBlock>("Empty");
        empty.Visibility=panel.Children.Count==0 && (pictures.Visibility!=Visibility.Visible || pictures.Children.Count==0)?Visibility.Visible:Visibility.Collapsed;
        empty.Text=query.Length>0 || filter!="All"?"Ничего не найдено":"История пуста";
    }

    void Click(object sender, RoutedEventArgs e){
        var button=e.Source as Button;
        if(button==null) return;

        if(button.Name=="QuickOpen"){HeaderClick();return;}
        if(button.Name=="Quit"){ win.Close(); return; }
        if(button.Name=="Toggle"){
            HeaderClick();
            return;
        }
        if(HandleAction(button.Name)) return;
        string tag=button.Tag as string;
        if(tag==null) return;
        byte code;
        if(!byte.TryParse(tag,out code)){
            try { Process.Start(System.IO.Path.Combine(Environment.GetFolderPath(tag=="explorer.exe" ? Environment.SpecialFolder.Windows : Environment.SpecialFolder.System),tag)); }
            catch(System.ComponentModel.Win32Exception){ Message("Не удалось открыть программу"); }
        } else if(code<60){
            end=DateTime.UtcNow.AddMinutes(code);
            done=false;
            paused=null;
            Refresh();
        } else {
            Transport(code);
        }
    }

    double? centerX, top;
    void Center(){
        ShapeIsland();
        Rect r=WorkArea();
        if(edge=="West" || edge=="East"){
            win.Left=edge=="West" ? r.Left+8 : r.Right-win.ActualWidth-8;
            win.Top=r.Top+Math.Max(0,(r.Height-win.ActualHeight)/2);
            return;
        }
        win.Left=Math.Max(r.Left,Math.Min(r.Right-win.ActualWidth,(centerX ?? r.Left+r.Width/2)-win.ActualWidth/2));
        win.Top=Math.Max(r.Top,Math.Min(r.Bottom-win.ActualHeight,top ?? r.Top+(Find<CheckBox>("Notch").IsChecked==true?0:8)));
    }
    void Preview(string filename,Window target=null){
        var view=(FrameworkElement)(target??win).Content;
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*2),(int)Math.Ceiling(view.ActualHeight*2),192,192,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var file=System.IO.File.Create(filename)) encoder.Save(file);
    }
    void Run(bool test, bool probe, Action inspect=null){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Dock.xaml"))
            win=(Window)XamlReader.Load(stream);

        using(var logo=Assembly.GetExecutingAssembly().GetManifestResourceStream("Brand.png")){
            var mark=DecodeArtwork(logo);
            win.Icon=mark;
            Find<Image>("Brand").Source=mark;
            Find<Image>("FullNote").Source=mark;
        }
        win.PreviewMouseLeftButtonDown+=(s,e)=>{
            if((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift)==0) return;
            e.Handled=true;
            edge=null;
            win.DragMove();
            monitor=Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(win).Handle).DeviceName;
            centerX=win.Left+win.ActualWidth/2;
            top=win.Top;
            SaveLocation();
            Center();
        };
        win.SizeChanged+=delegate { Center(); };
        win.SourceInitialized+=delegate {
            var source=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(win);
            source.CompositionTarget.RenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        };
        win.AddHandler(Button.ClickEvent,new RoutedEventHandler(Click));
        testing=test;
        if(!test) win.SourceInitialized+=delegate {SetupKey();};
        SetupSeek();
        SetupPlayer();
        SetupExtras();
        SetupIsland();
        SetupFeatures();
        SetupWidgets();
        SetupTray();
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape && Expanded){ if(Find<Border>("PlayerPicker").IsVisible) ClosePicker(); else TogglePanel(); }};
        var check=Find<CheckBox>("History");
        check.Checked+=delegate { sequence=GetClipboardSequenceNumber(); Find<StackPanel>("SearchTools").Visibility=Visibility.Visible; DrawHistory(); };
        check.Unchecked+=delegate { ClearHistory(); Find<StackPanel>("SearchTools").Visibility=Visibility.Collapsed; };
        if(!test){
            LoadPrefs();
            win.SourceInitialized+=delegate {ApplyPrefs("");};
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--interaction")>=0)section=2;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--widgets")>=0)section=5;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--settings")>=0)
                win.Loaded+=delegate {if(settings==null)OpenSettings();};
            win.Closed+=delegate {CloseDesktop();if(settings!=null)settings.Close();};
            check.Click+=delegate {
                prefs["history"]=check.IsChecked==true?"1":"0";
                SavePrefs();
                if(settings!=null)PaintSettings();
            };
        }
        var tick=new DispatcherTimer{ Interval=TimeSpan.FromMilliseconds(500) };
        tick.Tick+=delegate {
            ticks++;
            FeatureTick();
            WidgetTick();
            if(ticks%2==0)TickClock();
            if(!onBattery || ticks%(Eco?4:2)==0)RefreshApps();
            Refresh();
            if(win.IsVisible && ticks%(onBattery && !Expanded && !playingNow?4:2)==0)UpdateMedia();
        };
        win.Closed+=delegate{tick.Stop();};
        Refresh();
        tick.Start();
        if(test){
            if(win.Title!="AralShyq") throw new Exception("Window title");
            tick.Stop();
            win.Opacity=0;
            win.Show();
            if(!probe && inspect!=null){
                try {inspect();} finally {win.Close();}
                return;
            }
            if(probe){
                var frame=new DispatcherFrame();
                var wait=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
                tick.Stop();
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                UpdateMedia();
                int settle=0;
                wait.Tick+=delegate { if(!loading && ++settle>=7) frame.Continue=false; };
                wait.Start();
                Dispatcher.PushFrame(frame);
                wait.Stop();
                if(inspect!=null) inspect();
                win.Close();
                return;
            }
            if(win.Icon==null || Find<Button>("MusicTab")==null) throw new Exception("Brand and navigation");
            if(Find<Slider>("Volume")==null || Find<Button>("ChoosePlayer")==null) throw new Exception("Player controls missing");
            if(Find<StackPanel>("FullStrip")==null) throw new Exception("Expanded title strip missing");
            double small=win.ActualWidth;
            for(int i=0;i<2;i++){
                Find<Button>("Toggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                win.UpdateLayout();
                if(i==0){
                    Find<Button>("ToolsTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    win.UpdateLayout();
                    if(Find<Border>("MusicCard").IsVisible || !Find<StackPanel>("ToolsPane").IsVisible) throw new Exception("Tools tab");
                    var preset=(Button)Find<System.Windows.Controls.Primitives.UniformGrid>("Presets").Children[0];
                    preset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    HandleAction("Pause");
                    if(!paused.HasValue || paused.Value.TotalMinutes>5 || end.HasValue) throw new Exception("Pause");
                    HandleAction("WatchTab");
                    HandleAction("Pause");
                    if(!watch.IsRunning || !paused.HasValue) throw new Exception("Concurrent timers");
                    HandleAction("Reset");
                    HandleAction("TimerTab");
                    HandleAction("Pause");
                    if(!end.HasValue || paused.HasValue || watch.IsRunning) throw new Exception("Resume");
                    HandleAction("Reset");
                    HandleAction("West");
                    if(Math.Abs(win.Left-SystemParameters.WorkArea.Left-8)>1) throw new Exception("Left");
                    HandleAction("East");
                    Console.WriteLine("Right gap {0}",SystemParameters.WorkArea.Right-win.Left-win.ActualWidth);
                    if(Math.Abs(win.Left+win.ActualWidth-SystemParameters.WorkArea.Right+8)>1) throw new Exception("Right");
                    HandleAction("North");
                    win.UpdateLayout();
                    Preview("preview-tools.png");
                    Find<Button>("MusicTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    win.UpdateLayout();
                    if(!Find<Border>("MusicCard").IsVisible || Find<StackPanel>("ToolsPane").IsVisible) throw new Exception("Music tab");
                }
                Preview("preview"+i+".png");
                if((win.ActualWidth>small)!=(i==0) || Math.Abs(win.Left+win.ActualWidth/2-SystemParameters.WorkArea.Left-SystemParameters.WorkArea.Width/2)>2)
                    throw new Exception("Panel layout");
            }
            motionTest=true;
            for(int step=0;step<2;step++){
                TogglePanel();
                var loop=new DispatcherFrame();
                var timeout=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(450)};
                timeout.Tick+=delegate {loop.Continue=false;};
                timeout.Start();
                Dispatcher.PushFrame(loop);
                timeout.Stop();
                if(Find<StackPanel>("Body").IsVisible!=(step==0) || closing) throw new Exception("Motion");
            }
            Action<int> pump=ms=>{
                var frame=new DispatcherFrame();
                var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
                timer.Tick+=delegate {frame.Continue=false;};
                timer.Start();
                Dispatcher.PushFrame(frame);
                timer.Stop();
            };
            win.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
            pump(55);
            if(Expanded) throw new Exception("No hover delay");
            pump(165);
            if(!temporary || !Expanded || win.ActualWidth<=small || win.ActualWidth>=382.1) throw new Exception("Hover transition "+win.ActualWidth);
            pump(380);
            win.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
            pump(125);
            win.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
            pump(410);
            if(!Expanded) throw new Exception("Return to island");
            dragging=true;
            win.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
            pump(475);
            if(!Expanded) throw new Exception("Seek interrupted");
            dragging=false;
            pump(730);
            if(Expanded || closing || Math.Abs(win.ActualWidth-small)>2) throw new Exception("Did not collapse");
            win.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
            pump(520);
            HeaderClick();
            win.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
            pump(490);
            if(!Expanded || temporary) throw new Exception("Pin");
            HeaderClick();
            pump(330);
            history.Add("https://example.org");
            history.Add("var sample = 1;");
            FilterClips("Links");
            if(Find<StackPanel>("Clips").Children.Count!=1) throw new Exception("Links");
            Find<TextBox>("Query").Text="sample";
            if(Find<StackPanel>("Clips").Children.Count!=0) throw new Exception("Search");
            FilterClips("Code");
            if(Find<StackPanel>("Clips").Children.Count!=1) throw new Exception("Code");
            ClearHistory();
            Console.WriteLine("Hover, pin, drag, history filters OK");
            var clock=Stopwatch.StartNew();
            double previous=0,worst=0;
            int frames=0;
            EventHandler sample=delegate{
                double now=clock.Elapsed.TotalMilliseconds;
                if(previous>0) worst=Math.Max(worst,now-previous);
                previous=now;
                frames++;
            };
            System.Windows.Media.CompositionTarget.Rendering+=sample;
            ShowMini(true,"Ночной рейс","Pulse Ensemble",null);
            pump(400);
            System.Windows.Media.CompositionTarget.Rendering-=sample;
            Console.WriteLine("Mini composition: {0} callbacks in {1:0} ms, max gap {2:0.0} ms",frames,clock.Elapsed.TotalMilliseconds,worst);
            Preview("preview-mini.png");
            if(win.ActualWidth<=small || Expanded || Find<TextBlock>("MiniTitle").Text!="Ночной рейс") throw new Exception("Mini playback");
            double musicWidth=win.ActualWidth;
            var warm=SampleArt(0xFF752F,0x551639);
            var cool=SampleArt(0x36B4FF,0x20237C);
            Present(true,"Медный закат","Тёплый берег",warm);
            pump(650);

            var sunset=ShellColor();
            if(sunset.R<=sunset.B) throw new Exception("Warm cover");
            Preview("preview-warm.png");
            previous=worst=0;
            frames=0;
            clock.Restart();
            System.Windows.Media.CompositionTarget.Rendering+=sample;
            Present(true,"Полярное сияние","Северный ветер",cool);
            pump(165);
            var mid=ShellColor();
            if(SystemParameters.ClientAreaAnimation && (mid==sunset || Find<StackPanel>("MiniLabels").Opacity>=1))
                throw new Exception("Missing transition");
            pump(480);
            System.Windows.Media.CompositionTarget.Rendering-=sample;
            Console.WriteLine("Track change: {0} callbacks in {1:0} ms, max gap {2:0.0} ms",frames,clock.Elapsed.TotalMilliseconds,worst);
            if(ShellColor().B<=ShellColor().R || Math.Abs(win.ActualWidth-musicWidth)>1) throw new Exception("Cool cover");
            Preview("preview-cool.png");
            Find<StackPanel>("Placement").Visibility=Visibility.Collapsed;
            TogglePanel();
            pump(420);
            Present(true,"Медный закат","Тёплый берег",warm);
            pump(660);
            if(Find<TextBlock>("Track").Text!="Медный закат" || Find<System.Windows.Media.ImageBrush>("Cover").ImageSource!=warm) throw new Exception("Expanded art");
            Preview("preview-player.png");
            TogglePanel();
            pump(395);
            Present(true,"Первый","",warm);
            pump(70);
            Present(true,"Второй","",cool);
            pump(70);
            Present(true,"Третий","",warm);
            pump(650);
            if(Find<TextBlock>("MiniTitle").Text!="Третий" || ShellColor()!=sunset) throw new Exception("Rapid change");
            Present(true,"Без обложки","",null);
            pump(650);
            if(Find<System.Windows.Media.ImageBrush>("MiniCover").ImageSource!=null || ShellColor()==sunset)
                throw new Exception("Fallback");
            ShowMini(true,new string('Я',190),"",null);
            pump(340);
            if(Math.Abs(win.ActualWidth-musicWidth)>1) throw new Exception("Long title resize");
            var strip=Find<StackPanel>("TitleStrip");
            pump(1500);
            if(SystemParameters.ClientAreaAnimation && (!playbackTimer.IsEnabled || strip.RenderTransform.Value.OffsetX>-5)) throw new Exception("Marquee");
            Console.WriteLine("Marquee offset {0:0.0}",strip.RenderTransform.Value.OffsetX);
            ShowMini(true,"Волна","",null);
            pump(370);
            if(strip.RenderTransform.Value.OffsetX!=0 || Find<TextBlock>("RepeatTitle").IsVisible || playbackTimer.IsEnabled) throw new Exception("Short title timer");
            Find<CheckBox>("Notch").IsChecked=true;
            pump(100);
            if(Math.Abs(win.Top-SystemParameters.WorkArea.Top)>1) throw new Exception("Notch");
            Present(true,"Полярное сияние — вечерняя версия","Северный ветер",cool);
            var tone=new Bands(48000);
            for(int n=0;n<4800;n++) tone.Push(.15*Math.Sin(2*Math.PI*820*n/48000));
            ApplySpectrum(tone.Take(),60);
            if(levels[2]<=levels[0] || levels[2]<=levels[4]) throw new Exception("Band rendering");
            pump(850);
            Preview("preview-notch.png");
            if(SystemParameters.ClientAreaAnimation){
                var travel=Find<TextBlock>("MiniTitle").DesiredSize.Width+32;
                double threshold=-travel+14;
                bool nearEnd=false,wrapped=false;
                for(int j=0;j<135 && !wrapped;j++){
                    pump(100);
                    double offset=strip.RenderTransform.Value.OffsetX;
                    if(offset<threshold) nearEnd=true;
                    if(nearEnd && offset>-2) wrapped=true;
                }
                if(!wrapped) throw new Exception("Marquee loop");
                Console.WriteLine("Marquee wrapped OK");
            }
            ApplySpectrum(new double[5],1500);
            if(levels[2]!=0) throw new Exception("Meter decay");
            var shell=Find<Border>("Shell");
            if(shell.Clip==null) throw new Exception("Missing notch shoulders");
            double narrow=shell.ActualWidth;
            double midScreen=SystemParameters.WorkArea.Left+SystemParameters.WorkArea.Width/2;
            int count=0;
            double maxShift=0,maxTop=0,maxGap=0;
            var motion=Stopwatch.StartNew();
            double last=0;
            EventHandler trace=delegate {
                double now=motion.Elapsed.TotalMilliseconds;
                if(last>0) maxGap=Math.Max(maxGap,now-last);
                last=now;
                var point=shell.TranslatePoint(new Point(shell.ActualWidth/2,0),win);
                maxShift=Math.Max(maxShift,Math.Abs(win.Left+point.X-midScreen));
                maxTop=Math.Max(maxTop,Math.Abs(win.Top+point.Y-SystemParameters.WorkArea.Top));
                count++;
            };
            System.Windows.Media.CompositionTarget.Rendering+=trace;
            Pointer(true);
            pump(260);
            if(shell.ActualWidth<=narrow || shell.ActualHeight<50) throw new Exception("Notch does not expand");
            pump(410);
            System.Windows.Media.CompositionTarget.Rendering-=trace;
            Console.WriteLine("Notch: {0} render events, worst gap {1:0.0} ms, drift {2:0.0}/{3:0.0} DIP",count,maxGap,maxShift,maxTop);
            if(maxShift>2 || maxTop>1 || !Expanded || !temporary) throw new Exception("Notch drift");
            if(shell.ActualHeight>445) throw new Exception("Player too tall");
            if(LevelAt(-5,216)!=0 || LevelAt(108,216)!=50 || LevelAt(225,216)!=100) throw new Exception("Volume bounds");
            var volume=Find<Slider>("Volume");
            for(int percent=0;percent<=100;percent++) volume.Value=percent;
            volume.Value=73;
            Find<TextBlock>("PlayerName").Text="Авто · Плеер";
            Find<Grid>("Times").Visibility=Visibility.Visible;
            Find<TextBlock>("Elapsed").Text="01:58";
            Find<TextBlock>("Length").Text="02:42";
            var progress=Find<Grid>("SeekBar");
            progress.Opacity=1;
            progress.Height=20;
            PreviewSeek(progress.ActualWidth*118/162);
            Console.WriteLine("Volume range, sweep and compact height OK");
            if(Find<TextBlock>("Percent").Text!="73%") throw new Exception("Volume binding");
            pump(60);
            Preview("preview-open.png");
            var fullStrip=Find<StackPanel>("FullStrip");
            pump(1600);
            if(SystemParameters.ClientAreaAnimation && fullStrip.RenderTransform.Value.OffsetX>=-3) throw new Exception("Expanded title did not scroll");
            ShowSection(false);
            pump(350);
            if(fullStrip.RenderTransform.Value.OffsetX!=0) throw new Exception("Hidden title still moving");
            ShowSection(true);
            pump(350);
            Labels(false,"Арал","AralShyq");
            pump(340);
            if(Find<TextBlock>("FullRepeat").IsVisible || fullStrip.RenderTransform.Value.OffsetX!=0) throw new Exception("Short title should be stationary");
            Console.WriteLine("Expanded marquee, short title and tabs OK");
            OpenPicker();
            pump(220);
            if(Find<StackPanel>("Players").Children.Count<1) throw new Exception("Player chooser");
            ClosePicker();
            if(Find<StackPanel>("Players").Children.Count!=0)throw new Exception("Closed picker retains player sessions");
            if(((System.Windows.Media.Imaging.BitmapSource)win.Icon).PixelWidth>224)throw new Exception("Oversized application icon");
            Console.WriteLine("Picker cleanup and compact logo OK");
            Find<Grid>("Times").Visibility=Visibility.Collapsed;
            progress.Opacity=0;
            progress.Height=12;
            Pointer(false);
            for(int n=0;n<20 && (Expanded || closing || Math.Abs(shell.ActualWidth-narrow)>1);n++) pump(75);
            if(Expanded || closing || Math.Abs(shell.ActualWidth-narrow)>1) throw new Exception("Notch collapse: "+shell.ActualWidth+" expected "+narrow+" closing="+closing);
            Find<CheckBox>("Notch").IsChecked=false;
            TogglePanel();
            pump(400);
            if(win.ActualWidth>385 || Find<Grid>("Mini").ActualWidth>1) throw new Exception("Duplicate header");
            TogglePanel();
            for(int n=0;n<16 && (closing || Math.Abs(win.ActualWidth-musicWidth)>1);n++)pump(60);
            if(closing || Math.Abs(win.ActualWidth-musicWidth)>1) throw new Exception("Mini restore "+win.ActualWidth+" expected "+musicWidth);
            var beforePause=ShellColor();
            Present(false,"Полярное сияние — вечерняя версия","Северный ветер",cool,paused:true);
            pump(600);
            if(playingNow || !miniVisible || ShellColor()!=beforePause || Find<System.Windows.Media.ImageBrush>("MiniCover").ImageSource!=cool || !Find<TextBlock>("Paused").IsVisible) throw new Exception("Paused appearance");
            Preview("preview-paused.png");
            TogglePanel();
            pump(420);
            TogglePanel();
            pump(420);
            if(!miniVisible || ShellColor()!=beforePause || Math.Abs(win.ActualWidth-musicWidth)>1) throw new Exception("Pause hover");
            Present(true,"Полярное сияние — вечерняя версия","Северный ветер",cool);
            if(!playingNow || !miniVisible || Find<TextBlock>("Paused").IsVisible) throw new Exception("Resume");
            ShowMini(false,"","",null);
            pump(390);
            if(Math.Abs(win.ActualWidth-small)>1 || playbackTimer.IsEnabled) throw new Exception("Stop");
            Console.WriteLine("Idle playback timer stopped OK");
            Console.WriteLine("Mini playback, title change, hover, pause OK");
            Present(false,"Сейчас тихо","Запустите музыку или видео",null);
            Find<CheckBox>("Notch").IsChecked=true;
            pump(620);
            Preview("preview-idle.png");
            Pointer(true);
            pump(230);
            Preview("preview-mid.png");
            pump(400);
            double openWidth=shell.ActualWidth;
            Pointer(false);
            pump(415);
            Pointer(true);
            pump(580);
            if(!Expanded || !temporary || Math.Abs(shell.ActualWidth-openWidth)>1) throw new Exception("Notch reversal");
            Pointer(false);
            for(int attempt=0;attempt<15 && (Expanded || closing || shell.ActualHeight>42);attempt++) pump(80);
            if(Expanded || closing || shell.ActualHeight>42) throw new Exception("Notch idle, height="+shell.ActualHeight);
            Console.WriteLine("Idle notch and reverse on re-entry OK");
            tray.ContextMenuStrip.Items[0].PerformClick();
            pump(450);
            if(!Expanded || !Find<Border>("MusicCard").IsVisible) throw new Exception("Tray music");
            tray.ContextMenuStrip.Items[1].PerformClick();
            if(!Find<StackPanel>("ToolsPane").IsVisible) throw new Exception("Tray tools");
            ToggleVisibility();
            if(win.IsVisible) throw new Exception("Tray hide");
            pump(400);
            ToggleVisibility();
            if(!win.IsVisible) throw new Exception("Tray show");
            Console.WriteLine("Tray commands and motion OK");
            CheckV12(pump);
            CheckFeatures(pump);
            CheckPreferences(pump);
            win.Close();
        } else new Application().Run(win);
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1 && args[0]=="--test-apps"){
            var all=ScanWindows();
            Console.WriteLine("Apps {0}, windows {1}, launchable {2}",all.Count,System.Linq.Enumerable.Sum(all,a=>a.windows.Count),all.FindAll(a=>!a.key.StartsWith("#")).Count);
            return all.Count==0?1:0;
        }
        if(args.Length==2 && args[0]=="--guard-bar")return GuardBar(args[1]);
        if(args.Length==1 && args[0]=="--test-taskbar")return TaskbarTest();
        bool probe=args.Length>0 && args[0]=="--media-test";
        bool test=probe || (args.Length>0 && args[0]=="--test");
        bool first;
        // Keep the shared instance guard compatible with earlier builds.
        using(var mutex=new System.Threading.Mutex(true,test?"AralShyq.Check":"PulseDock.Main",out first)){
            if(!first) return 0;
            try { new Dock().Run(test,probe); return Environment.ExitCode; }
            catch(Exception ex){
                if(test) Console.Error.WriteLine(ex);
                else MessageBox.Show(ex.Message,"AralShyq");
                return 1;
            }
        }
    }
}
