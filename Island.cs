using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

partial class Dock {
    readonly DispatcherTimer hoverDelay=new DispatcherTimer();
    bool temporary, inside, manualClose;
    string filter="All";
    bool Expanded { get { return !closing && Find<StackPanel>("Body").Visibility==Visibility.Visible; } }

    void Pointer(bool over){
        inside=over;
        hoverDelay.Stop();
        if(!over) manualClose=false;
        if(over && (Expanded || manualClose || Find<CheckBox>("Hover").IsChecked!=true)) return;
        if(!over && !temporary) return;
        hoverDelay.Interval=TimeSpan.FromMilliseconds(over?new[]{95,200,400}[Opt("delay",3)]:330);
        hoverDelay.Start();
    }
    void HoverTick(){
        if(dragging || (!testing && (Mouse.Captured!=null || Mouse.LeftButton==MouseButtonState.Pressed))) return;
        hoverDelay.Stop();
        if(inside && !Expanded && !manualClose && Find<CheckBox>("Hover").IsChecked==true){
            TogglePanel();
            temporary=true;
            Mark();
        } else if(!inside && temporary && Expanded) TogglePanel();
    }
    void Mark(){
        Find<Border>("LockMark").Visibility=Expanded && !temporary && Find<Grid>("Mini").Width<1 ? Visibility.Visible:Visibility.Collapsed;
        Find<Button>("Toggle").ToolTip=temporary?"Нажмите, чтобы оставить открытым":Expanded?"Нажмите, чтобы свернуть":"Колесо — громкость • Shift — перемещение";
    }
    void HeaderClick(){
        hoverDelay.Stop();
        if(temporary && Expanded){
            temporary=false;
            Mark();
        } else TogglePanel();
    }
    void FilterClips(string name){
        filter=name;
        foreach(var mode in new[]{"All","Text","Links","Code"}){
            var button=Find<Button>(mode);
            if(mode==name) button.Background=new SolidColorBrush(Color.FromRgb(37,79,70));
            else button.ClearValue(Control.BackgroundProperty);
        }
        DrawHistory();
    }
    void ClearHistory(){
        history.Items.Clear();
        Find<UniformGrid>("Pictures").Children.Clear();
        Find<TextBox>("Query").Clear();
        FilterClips("All");
    }
    const double MiniWidth=184;
    bool playingNow, hasTrack, miniVisible;
    void ResizeMini(){
        bool show=hasTrack && !Expanded;
        if(show==miniVisible) return;
        miniVisible=show;
        ScrollTitle();
        var mini=Find<Grid>("Mini");
        var span=TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?(show?250:175):0);
        var ease=new CubicEase{EasingMode=EasingMode.EaseInOut};
        mini.BeginAnimation(FrameworkElement.WidthProperty,new DoubleAnimation(mini.Width,show?MiniWidth:0,span){EasingFunction=ease});
        mini.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(mini.Opacity,show?1:0,span){EasingFunction=ease});
    }
    void ShowMini(bool playing,string title,string artist,ImageSource source,bool paused=false){
        playingNow=playing;
        hasTrack=playing || paused;
        Find<StackPanel>("Pulse").Visibility=paused?Visibility.Collapsed:Visibility.Visible;
        Find<TextBlock>("Paused").Visibility=paused?Visibility.Visible:Visibility.Collapsed;
        AnimatePulse(playing);
        ResizeMini();
        if(!hasTrack) return;
        Labels(true,title.Replace('\n',' ').Replace('\r',' ').Trim(),artist.Replace('\n',' ').Replace('\r',' ').Trim());
        Art(true,source as System.Windows.Media.Imaging.BitmapSource);
    }
    OutputMeter meter;
    readonly ScaleTransform[] scales=new ScaleTransform[5];
    readonly double[] levels=new double[5];
    bool animated;
    readonly DispatcherTimer spectrumTimer=new DispatcherTimer(DispatcherPriority.Background);
    readonly double[] samples=new double[5];
    void SpectrumRate(bool battery){
        int ms=battery?41:30;
        spectrumTimer.Interval=TimeSpan.FromMilliseconds(ms);
        if(meter!=null)meter.Interval=ms;
    }
    void AnimatePulse(bool playing){
        bool active=playing && win.IsVisible && Opt("eq",2)==0 && SystemParameters.ClientAreaAnimation && !testing;
        if(animated==active && scales[0]!=null) return;
        animated=active;
        int i=0;
        foreach(Border bar in Find<StackPanel>("Pulse").Children){
            bar.RenderTransformOrigin=new Point(.5,.5);
            bar.RenderTransform=scales[i]=new ScaleTransform();
            levels[i++]=0;
        }
        if(active){
            meter=new OutputMeter{Interval=(int)spectrumTimer.Interval.TotalMilliseconds};
            meter.Start();
            spectrumTimer.Start();
        }else{
            spectrumTimer.Stop();
            if(meter!=null) meter.Stop();
            meter=null;
        }
    }
    readonly System.Diagnostics.Stopwatch audioClock=System.Diagnostics.Stopwatch.StartNew();
    double lastDraw;
    void DrawSpectrum(object sender,EventArgs e){
        if(meter==null) return;
        double now=audioClock.Elapsed.TotalMilliseconds;
        double dt=now-lastDraw;
        if(dt<12) return;
        lastDraw=now;
        meter.ReadLevels(samples);
        ApplySpectrum(samples,dt);
    }
    void ApplySpectrum(double[] values,double dt){
        int i=0;
        foreach(Border bar in Find<StackPanel>("Pulse").Children){
            double target=Math.Min(1,Math.Sqrt(values[i]*(3.4+i*1.4)));
            double ease=1-Math.Exp(-dt/(target>levels[i]?24:145));
            levels[i]+=(target-levels[i])*ease;
            if(levels[i]<.001) levels[i]=0;
            double next=(3+17*levels[i])/bar.Height;
            if(Math.Abs(scales[i].ScaleY-next)*bar.Height>.12)scales[i].ScaleY=next;
            i++;
        }
    }

    void ScrollTitle(bool mini=true){
        var title=Find<TextBlock>(mini?"MiniTitle":"Track");
        var repeat=Find<TextBlock>(mini?"RepeatTitle":"FullRepeat");
        var strip=Find<StackPanel>(mini?"TitleStrip":"FullStrip");
        var move=new TranslateTransform();
        strip.RenderTransform=move;
        repeat.Visibility=Visibility.Collapsed;
        title.Width=double.NaN;
        title.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        double length=title.DesiredSize.Width;
        var window=Find<Canvas>(mini?"TitleWindow":"FullWindow");
        window.OpacityMask=null;
        double viewport=mini?136:window.ActualWidth;
        if(viewport<=0) return;
        if(length<=viewport) return;
        if(!SystemParameters.ClientAreaAnimation || Opt("scroll",2)>0){
            title.Width=viewport;
            return;
        }
        if(!win.IsVisible || (mini?!miniVisible:!window.IsVisible)) return;
        var mask=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new Point(0,0),EndPoint=new Point(viewport,0)};
        var leading=new GradientStop(Colors.Black,0);
        mask.GradientStops.Add(leading);
        mask.GradientStops.Add(new GradientStop(Colors.Black,.05));
        mask.GradientStops.Add(new GradientStop(Colors.Black,.91));
        mask.GradientStops.Add(new GradientStop(Colors.Transparent,1));
        window.OpacityMask=mask;
        repeat.Text=title.Text;
        repeat.Visibility=Visibility.Visible;
        double travel=length+32;
        var slide=new DoubleAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromSeconds(1.2)));
        double cycle=1.2+travel/(mini?32:38);
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(-travel,TimeSpan.FromSeconds(cycle)));
        var shade=new ColorAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
        shade.KeyFrames.Add(new LinearColorKeyFrame(Colors.Black,TimeSpan.FromSeconds(1.2)));
        shade.KeyFrames.Add(new LinearColorKeyFrame(Colors.Transparent,TimeSpan.FromSeconds(1.42)));
        shade.KeyFrames.Add(new LinearColorKeyFrame(Colors.Transparent,TimeSpan.FromSeconds(cycle-.28)));
        shade.KeyFrames.Add(new LinearColorKeyFrame(Colors.Black,TimeSpan.FromSeconds(cycle)));
        Timeline.SetDesiredFrameRate(slide,30);
        Timeline.SetDesiredFrameRate(shade,30);
        leading.BeginAnimation(GradientStop.ColorProperty,shade);
        move.BeginAnimation(TranslateTransform.XProperty,slide);
    }
    bool Docked {
        get { return Find<CheckBox>("Notch").IsChecked==true && edge!="West" && edge!="East" && !top.HasValue; }
    }
    void ShapeIsland(){
        bool docked=Docked;
        var shell=Find<Border>("Shell");
        if(docked==(shell.CornerRadius.TopLeft==0)) return;
        shell.CornerRadius=docked?new CornerRadius(0):new CornerRadius(21);
        shell.BorderThickness=docked?new Thickness(0):new Thickness(1);
        shell.Padding=docked?new Thickness(16,4,16,6):new Thickness(5);
        ClipNotch();
    }
    void ClipNotch(){
        var shell=Find<Border>("Shell");
        if(!Docked){shell.Clip=null;return;}
        double w=shell.ActualWidth,h=shell.ActualHeight;
        if(w<80 || h<30) return;
        const double lip=10;
        double r=15+10*Math.Min(1,(h-30)/235);
        var outline=new StreamGeometry();
        using(var path=outline.Open()){
            path.BeginFigure(new Point(0,0),true,true);
            path.LineTo(new Point(w,0),false,false);
            path.BezierTo(new Point(w-6,0),new Point(w-lip,3),new Point(w-lip,lip),false,true);
            path.LineTo(new Point(w-lip,h-r),false,false);
            path.BezierTo(new Point(w-lip,h-.34*r),new Point(w-lip-.34*r,h),new Point(w-lip-r,h),false,true);
            path.LineTo(new Point(lip+r,h),false,false);
            path.BezierTo(new Point(lip+.34*r,h),new Point(lip,h-.34*r),new Point(lip,h-r),false,true);
            path.LineTo(new Point(lip,lip),false,false);
            path.BezierTo(new Point(lip,3),new Point(6,0),new Point(0,0),false,true);
        }
        outline.Freeze();
        shell.Clip=outline;
    }
    void SetupIsland(){
        var full=Find<Canvas>("FullWindow");
        full.IsVisibleChanged+=delegate { ScrollTitle(false); };
        full.SizeChanged+=delegate { ScrollTitle(false); };
        Find<Border>("Shell").SizeChanged+=delegate {ClipNotch();};
        win.MouseEnter+=(s,e)=>{ if(!testing || (motionTest && e.Timestamp==0)) Pointer(true); };
        win.MouseLeave+=(s,e)=>{ if(!testing || (motionTest && e.Timestamp==0)) Pointer(false); };
        spectrumTimer.Tick+=DrawSpectrum;
        win.IsVisibleChanged+=delegate{
            if(testing)return;
            AnimatePulse(playingNow);
            ScrollTitle();
            if(win.IsVisible)UpdateMedia();
        };
        hoverDelay.Tick+=delegate { HoverTick(); };
        win.Closed+=delegate {hoverDelay.Stop(); AnimatePulse(false);};
        var notch=Find<CheckBox>("Notch");
        notch.Checked+=delegate { HandleAction("North"); };
        notch.Unchecked+=delegate { Center(); };
        if(!testing) notch.IsChecked=true;
        Find<CheckBox>("Hover").Unchecked+=delegate {hoverDelay.Stop(); temporary=false; Mark();};
        Find<Button>("Toggle").PreviewMouseWheel+=(s,e)=>{
            byte key=(byte)(e.Delta>0?175:174);
            keybd_event(key,0,1,UIntPtr.Zero);
            keybd_event(key,0,3,UIntPtr.Zero);
            e.Handled=true;
        };
        Find<TextBox>("Query").TextChanged+=delegate { DrawHistory(); };
        Find<TextBox>("Query").GotKeyboardFocus+=delegate { if(temporary) HeaderClick(); };
        Find<Button>("ClearClips").Click+=delegate { ClearHistory(); };
        foreach(string mode in new[]{"All","Text","Links","Code"}){
            Find<Button>(mode).Click+=(s,e)=>FilterClips(((Button)s).Name);
        }
    }
}
