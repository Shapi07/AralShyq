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
    void TogglePanel(){
        var body=Find<StackPanel>("Body");
        bool open=closing || !body.IsVisible;
        closing=!open;
        if(open){
            Find<ScrollViewer>("Viewport").MaxHeight=Math.Max(150,WorkArea().Height-65);
            body.Visibility=Visibility.Visible;
            if(!testing) UpdateMedia();
        }
        if(!motionTest && (testing || !SystemParameters.ClientAreaAnimation)){
            body.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            closing=false;
            return;
        }
        Find<ScrollViewer>("Viewport").VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        body.BeginAnimation(FrameworkElement.MaxHeightProperty,null);
        body.Measure(new Size(352,double.PositiveInfinity));
        double height=body.DesiredSize.Height;
        var duration=TimeSpan.FromMilliseconds(open?245:155);
        var ease=new CubicEase{EasingMode=open?EasingMode.EaseOut:EasingMode.EaseIn};
        var reveal=new DoubleAnimation(open?0:height,open?height:0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
        body.BeginAnimation(FrameworkElement.MaxHeightProperty,reveal);
        var fade=new DoubleAnimation(open?0:1,open?1:0,duration){EasingFunction=ease};
        if(open) fade.Completed+=delegate { Find<ScrollViewer>("Viewport").VerticalScrollBarVisibility=ScrollBarVisibility.Auto; };
        if(!open) fade.Completed+=delegate {
            if(!closing) return;
            body.Visibility=Visibility.Collapsed;
            closing=false;
        };
        body.BeginAnimation(UIElement.OpacityProperty,fade);
        var size=new DoubleAnimation(open?.88:1,open?1:.88,duration){EasingFunction=ease};
        body.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty,size);
        body.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty,size);
    }

    readonly List<string> pins=new List<string>();
    readonly string pinFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PulseDock","pins.txt");
    void SavePins(){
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
            var b=new Button{Content=label,ToolTip=target+"\nПравая кнопка — открепить",Width=111};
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
            row.Children.Insert(0,b);
            if(row.Children.Count>3) row.Children.RemoveAt(3);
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
            foreach(string file in files){
                if(pins.Count==3){ Message("До трёх ярлыков · ПКМ для удаления"); break; }
                if(!Directory.Exists(file) && !Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase)){
                    Message("Перетащите папку или программу .exe"); continue;
                }
                if(!pins.Contains(file)) pins.Add(file);
            }
            SavePins();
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
