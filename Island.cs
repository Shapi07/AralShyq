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
        hoverDelay.Interval=TimeSpan.FromMilliseconds(over?115:390);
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
    bool playingNow, miniVisible;
    void ResizeMini(){
        bool show=playingNow && !Expanded;
        if(show==miniVisible) return;
        miniVisible=show;
        var mini=Find<Grid>("Mini");
        var span=TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?(show?250:175):0);
        var ease=new CubicEase{EasingMode=EasingMode.EaseInOut};
        mini.BeginAnimation(FrameworkElement.WidthProperty,new DoubleAnimation(mini.Width,show?MiniWidth:0,span){EasingFunction=ease});
        mini.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(mini.Opacity,show?1:0,span){EasingFunction=ease});
    }
    void ShowMini(bool playing,string title,string artist,ImageSource source){
        playingNow=playing;
        AnimatePulse(playing);
        ResizeMini();
        if(!playing) return;
        var name=Find<TextBlock>("MiniTitle");
        var by=Find<TextBlock>("MiniArtist");
        title=title.Replace('\n',' ').Replace('\r',' ').Trim();
        artist=artist.Replace('\n',' ').Replace('\r',' ').Trim();
        if(name.Text!=title || by.Text!=artist){
            name.Text=title;
            by.Text=artist;
            by.Visibility=artist.Length==0?Visibility.Collapsed:Visibility.Visible;
            Find<Grid>("Mini").ToolTip=artist.Length==0?title:title+" · "+artist;
            if(SystemParameters.ClientAreaAnimation)
                Find<StackPanel>("MiniLabels").BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(215)));
        }
        var brush=Find<ImageBrush>("MiniCover");
        if(brush.ImageSource==source) return;
        brush.ImageSource=source;
        Find<TextBlock>("MiniNote").Visibility=source==null?Visibility.Visible:Visibility.Hidden;
        if(source!=null && SystemParameters.ClientAreaAnimation)
            Find<System.Windows.Shapes.Rectangle>("MiniArt").BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(200)));
    }
    bool animated;
    void AnimatePulse(bool playing){
        bool active=playing && SystemParameters.ClientAreaAnimation;
        if(animated==active) return;
        animated=active;
        int n=0;
        foreach(Border bar in Find<StackPanel>("Pulse").Children){
            var scale=new ScaleTransform();
            bar.RenderTransformOrigin=new Point(.5,.5);
            bar.RenderTransform=scale;
            if(!active) continue;
            var bounce=new DoubleAnimation(.48,18/bar.Height,TimeSpan.FromMilliseconds(190+(n*83)%210)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},
                AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever
            };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,bounce);
            n++;
        }
    }
    void SetupIsland(){
        win.MouseEnter+=delegate { if(!testing || motionTest) Pointer(true); };
        win.MouseLeave+=delegate { if(!testing || motionTest) Pointer(false); };
        hoverDelay.Tick+=delegate { HoverTick(); };
        win.Closed+=delegate {hoverDelay.Stop();};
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
