using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

partial class Dock {
    string monitor;
    Rect WorkArea(){
        if(monitor==null || testing) return SystemParameters.WorkArea;
        foreach(var screen in Forms.Screen.AllScreens){
            if(screen.DeviceName!=monitor) continue;
            var source=PresentationSource.FromVisual(win);
            if(source==null) break;
            var m=source.CompositionTarget.TransformFromDevice;
            var r=screen.WorkingArea;
            return new Rect(m.Transform(new Point(r.Left,r.Top)),m.Transform(new Point(r.Right,r.Bottom)));
        }
        return SystemParameters.WorkArea;
    }
    void NextScreen(){
        var screens=Forms.Screen.AllScreens;
        if(screens.Length==1){ Message("Подключён один экран"); return; }
        int index=Array.FindIndex(screens,s=>s.DeviceName==(monitor??Forms.Screen.PrimaryScreen.DeviceName));
        monitor=screens[(index+1)%screens.Length].DeviceName;
        centerX=top=null;
        Center();
    }
    bool closing, motionTest;
    int transition;
    void TogglePanel(){
        Quick(false,true);
        DismissNotice();
        hoverDelay.Stop();
        var body=Find<StackPanel>("Body");
        var view=Find<ScrollViewer>("Viewport");
        var shell=Find<Border>("Shell");
        var stage=Find<Grid>("Stage");
        double startWidth=shell.ActualWidth,startHeight=shell.ActualHeight;
        bool open=!Expanded;
        int id=++transition;
        temporary=false;
        manualClose=!open && inside;
        closing=!open;
        double miniBefore=Find<Grid>("Mini").Width;
        double width=view.ActualWidth;
        double height=view.ActualHeight;
        double opacity=body.IsVisible?body.Opacity:0;
        if(!open) ClosePicker();
        if(open){
            body.Visibility=Visibility.Visible;
            SyncVolume();
            if(!testing) UpdateMedia(true);
        }
        ResizeMini();
        Theme(hasTrack || open ? swatch:null);
        Mark();
        double limit=Math.Max(150,WorkArea().Height/Zoom-65);
        view.MaxHeight=limit;
        view.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        body.Measure(new Size(352,double.PositiveInfinity));
        double full=Math.Min(body.DesiredSize.Height,limit);
        var header=Find<Button>("Toggle");
        header.Measure(new Size(double.PositiveInfinity,30));
        double small=header.DesiredSize.Width-miniBefore+(!open && hasTrack?MiniWidth:0);
        Action finish=delegate {
            if(transition!=id) return;
            if(!open) body.Visibility=Visibility.Collapsed;
            closing=false;
            stage.Width=stage.Height=double.NaN;
            view.Width=view.Height=double.NaN;
            shell.BeginAnimation(FrameworkElement.WidthProperty,null);
            shell.BeginAnimation(FrameworkElement.HeightProperty,null);
            Mark();
            view.BeginAnimation(FrameworkElement.WidthProperty,null);
            view.BeginAnimation(FrameworkElement.HeightProperty,null);
            view.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            body.BeginAnimation(UIElement.OpacityProperty,null);
            body.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            body.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        };
        if(!motionTest && (testing || Motion==0 || !SystemParameters.ClientAreaAnimation)){ finish(); return; }
        if(Docked){
            // One fixed, transparent host avoids recentering the native window every frame.
            double wide=352+shell.Padding.Left+shell.Padding.Right;
            double cap=header.Height+shell.Padding.Top+shell.Padding.Bottom;
            stage.Width=wide;
            stage.Height=full+cap;
            view.Width=352;
            view.Height=full;
            var span=TimeSpan.FromMilliseconds((open?370:285)*Motion);
            var widen=new DoubleAnimation(startWidth,open?wide:small+shell.Padding.Left+shell.Padding.Right,span){
                EasingFunction=open?(IEasingFunction)new QuarticEase{EasingMode=EasingMode.EaseOut}:new SineEase{EasingMode=EasingMode.EaseInOut}
            };
            var drop=new DoubleAnimation(startHeight,open?full+cap:cap,span){
                EasingFunction=new CubicEase{EasingMode=open?EasingMode.EaseOut:EasingMode.EaseInOut}
            };
            drop.Completed+=delegate {finish();};
            shell.BeginAnimation(FrameworkElement.WidthProperty,widen);
            shell.BeginAnimation(FrameworkElement.HeightProperty,drop);
            var fade=new DoubleAnimation(opacity,open?1:0,TimeSpan.FromMilliseconds((open?260:190)*Motion)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
            };
            body.BeginAnimation(UIElement.OpacityProperty,fade);
            double initial=Math.Max(.25,(startWidth-shell.Padding.Left-shell.Padding.Right)/352);
            var zoom=new DoubleAnimation(initial,open?1:small/352,span){EasingFunction=open?OpeningEase(widen.EasingFunction):widen.EasingFunction};
            body.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty,zoom);
            body.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty,zoom);
            return;
        }
        var time=TimeSpan.FromMilliseconds((open?320:235)*Motion);
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        var curve=new SineEase{EasingMode=EasingMode.EaseInOut};
        var reveal=new DoubleAnimation(height,open?full:0,time){EasingFunction=open?(IEasingFunction)ease:curve};
        reveal.Completed+=delegate {finish();};
        view.BeginAnimation(FrameworkElement.HeightProperty,reveal);
        view.BeginAnimation(FrameworkElement.WidthProperty,new DoubleAnimation(Math.Max(header.DesiredSize.Width,width),open?352:small,time){EasingFunction=open?(IEasingFunction)ease:curve});
        body.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(opacity,open?1:0,time){EasingFunction=curve});
        var size=new DoubleAnimation(.94+.06*opacity,open?1:.94,time){EasingFunction=open?OpeningEase(ease):ease};
        body.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty,size);
        body.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty,size);
    }
    readonly List<string> pins=new List<string>();
    readonly string pinFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PulseDock","pins.txt");
    void SavePins(){
        UpdateDesktop("pins");
        DrawPins();
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(pinFile));
            File.WriteAllLines(pinFile,pins);
        } catch(Exception){ Message("Не удалось сохранить ярлыки"); }
    }
    void DrawPins(){
        var row=Find<StackPanel>("Pins");
        row.Children.Clear();
        foreach(string path in pins){
            string target=path;
            var label=new TextBlock{Text=Path.GetFileNameWithoutExtension(target),TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=90};
            var b=new Button{Content=label,ToolTip=target+"\nПравая кнопка — открепить",Width=106};
            b.Click+=delegate {
                try{
                    if(Directory.Exists(target) || (File.Exists(target) && Path.GetExtension(target).Equals(".exe",StringComparison.OrdinalIgnoreCase))) Process.Start(target);
                    else Message("Ярлык недоступен");
                }catch(Exception){Message("Не удалось открыть ярлык");}
            };
            b.MouseRightButtonUp+=(s,e)=>{pins.Remove(target); SavePins(); e.Handled=true;};
            row.Children.Add(b);
        }
    }
    void CapturePicture(){
        var row=Find<System.Windows.Controls.Primitives.UniformGrid>("Pictures");
        try {
            var image=Clipboard.GetImage();
            if(image==null || (long)image.PixelWidth*image.PixelHeight>8500000) return;
            var copy=new System.Windows.Media.Imaging.WriteableBitmap(image);
            copy.Freeze();
            var b=new Button{Height=62,Content=new Image{Source=copy,Height=54,MaxWidth=100},ToolTip="Скопировать изображение"};
            b.Click+=delegate {
                try {
                    Clipboard.SetImage(copy);
                    sequence=GetClipboardSequenceNumber();
                    Message("Изображение скопировано");
                }catch(System.Runtime.InteropServices.ExternalException){ Message("Буфер занят"); }
            };
            b.Tag=(long)copy.BackBufferStride*copy.PixelHeight;
            row.Children.Insert(0,b);
            int keep=Logic.PictureCount((long)b.Tag,row.Children.Count>1?(long)((Button)row.Children[1]).Tag:0,
                row.Children.Count>2?(long)((Button)row.Children[2]).Tag:0);
            while(row.Children.Count>keep) row.Children.RemoveAt(row.Children.Count-1);
            DrawHistory();
        }catch(NotSupportedException){Message("Формат изображения не поддерживается");}
        catch(ArgumentException){Message("Не удалось прочитать изображение");}
    }
    void SetupExtras(){
        if(!testing){
            try{
                if(File.Exists(pinFile)) foreach(string path in File.ReadLines(pinFile)){
                    if(pins.Count==3) break;
                    if(Path.IsPathRooted(path)) pins.Add(path);
                }
                DrawPins();
            }catch(Exception){Message("Не удалось прочитать ярлыки");}
        }
        win.AllowDrop=true;
        win.Drop+=(s,e)=>{
            var files=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(files==null) return;
            if(Opt("shelf",2)>0 && AddShelf(files))return;
            foreach(string file in files){
                if(pins.Count==3){ Message("До трёх ярлыков · ПКМ для удаления"); break; }
                if(!Directory.Exists(file) && !Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase)){
                    Message("Перетащите папку или программу .exe"); continue;
                }
                if(!pins.Contains(file)) pins.Add(file);
            }
            SavePins();
            ShowSection(false);
        };
        Find<Button>("Screen").Click+=delegate { NextScreen(); };
        var sample=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
        var detector=new Shake();
        var time=Stopwatch.StartNew();
        sample.Tick+=delegate {
            if(Forms.Control.MouseButtons!=Forms.MouseButtons.None) return;
            if(detector.Move(Forms.Cursor.Position.X,time.ElapsedMilliseconds)) TogglePanel();
        };
        var shake=Find<CheckBox>("Shake");
        shake.Checked+=delegate { sample.Start(); };
        shake.Unchecked+=delegate { sample.Stop(); };
        win.Closed+=delegate { sample.Stop(); };
    }
}
