using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class Dock {
    Window desktopClock,launcher;
    TextBlock dateLine;
    TextBlock[] digits;
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    void LowerClock(){
        if(desktopClock!=null && desktopClock.IsVisible && !testing)
            SetWindowPos(new WindowInteropHelper(desktopClock).Handle,new IntPtr(1),0,0,0,0,0x13);
    }
    Window Floating(FrameworkElement content,bool bar){
        return new Window{Title=bar?"AralShyq Dock":"AralShyq Clock",WindowStyle=WindowStyle.None,
            ShowActivated=false,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
            Background=Brushes.Transparent,Topmost=bar,SizeToContent=SizeToContent.WidthAndHeight,
            Content=content,Opacity=testing?0:1,FontFamily=new FontFamily("Segoe UI")};
    }
    void CloseDesktop(){
        if(desktopClock!=null)desktopClock.Close();
        if(launcher!=null)launcher.Close();
        desktopClock=launcher=null;
        digits=null;
    }
    void UpdateDesktop(string key){
        bool all=key=="" || key=="monitor" || key=="lang";
        if(all || key=="clockWidget" || key=="face"){
            if(desktopClock!=null)desktopClock.Close();
            desktopClock=null;digits=null;
            if(Opt("clockWidget",2)==1) CreateClock();
        }
        if(all || key=="launcher" || key=="side" || key=="dockSize" || key=="dockStyle" || key=="pins"){
            if(launcher!=null)launcher.Close();
            launcher=null;
            if(Opt("launcher",2)==1)CreateLauncher();
        }
    }
    void PlaceClock(){
        var area=WorkArea();
        int x,y;
        var content=(FrameworkElement)desktopClock.Content;
        double scale=.7+Opt("clockScale",10)*.1;
        if(ReadPref("clockScale")=="")scale=1;
        content.LayoutTransform=new ScaleTransform(scale,scale);
        content.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var size=content.DesiredSize;
        double left=int.TryParse(ReadPref("clockX"),out x)?x:area.Left+(area.Width-size.Width)/2;
        double topPos=int.TryParse(ReadPref("clockY"),out y)?y:area.Top+area.Height*.17;
        desktopClock.Left=Math.Max(area.Left,Math.Min(left,area.Right-size.Width));
        desktopClock.Top=Math.Max(area.Top,Math.Min(topPos,area.Bottom-size.Height));
    }
    void CreateClock(){
        int face=Opt("face",4);
        bool flip=face==1;
        var body=new StackPanel();
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        dateLine=new TextBlock{Foreground=Brushes.White,FontSize=16,FontWeight=FontWeights.SemiBold,
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,4)};
        if(face==3)body.Children.Add(dateLine);
        body.Children.Add(row);
        if(face!=3)body.Children.Add(dateLine);
        digits=new TextBlock[flip?3:2];
        for(int i=0;i<digits.Length;i++){
            if(i>0 && !flip)row.Children.Add(new TextBlock{Text=":",FontSize=56,Foreground=Brushes.White});
            var number=new TextBlock{FontSize=flip?46:56,FontWeight=flip?FontWeights.Bold:FontWeights.SemiBold,
                FontFamily=new FontFamily(face==2?"Consolas":"Segoe UI"),TextAlignment=TextAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Foreground=i==2?new SolidColorBrush(RGB(0x86F5D7)):Brushes.White,
                RenderTransformOrigin=new Point(.5,.5)};
            digits[i]=number;
            var tile=new Grid{Width=flip?79:76,Height=78};
            if(flip)tile.Children.Add(new Border{Background=new SolidColorBrush(Color.FromArgb(230,19,25,32)),CornerRadius=new CornerRadius(16)});
            tile.Children.Add(number);
            if(flip)tile.Children.Add(new Border{Background=Brushes.Black,Opacity=.55,Height=2,VerticalAlignment=VerticalAlignment.Center});
            row.Children.Add(new Border{Child=tile,Margin=new Thickness(flip?3:0)});
        }
        var frame=new Border{Child=body,CornerRadius=new CornerRadius(28),Padding=new Thickness(20,9,20,12),
            Background=new SolidColorBrush(Color.FromArgb((byte)(flip?70:145),11,21,28)),Cursor=System.Windows.Input.Cursors.SizeAll};
        desktopClock=Floating(frame,false);
        frame.MouseLeftButtonDown+=delegate{
            var w=desktopClock;
            w.DragMove();
            if(w!=desktopClock)return;
            prefs["clockX"]=Math.Round(w.Left).ToString();prefs["clockY"]=Math.Round(w.Top).ToString();
            PlaceClock();LowerClock();SavePrefs();
        };
        frame.MouseWheel+=(s,e)=>{
            int scale=ReadPref("clockScale")==""?3:Opt("clockScale",10);
            prefs["clockScale"]=Math.Max(0,Math.Min(9,scale+Math.Sign(e.Delta))).ToString();
            PlaceClock();SavePrefs();
        };
        TickClock();PlaceClock();desktopClock.Show();LowerClock();
    }
    void TickClock(){
        if(digits==null)return;
        var now=DateTime.Now;
        var culture=CultureInfo.GetCultureInfo(L("ru-RU|kk-KZ|en-US"));
        dateLine.Text=now.ToString(Opt("face",4)==3?"dddd":"dddd, d MMMM",culture);
        for(int i=0;i<digits.Length;i++){
            var number=digits[i];
            string value=now.ToString(i==0?"HH":i==1?"mm":"ss",CultureInfo.InvariantCulture);
            if(number.Text==value)continue;
            if(number.Text!="" && SystemParameters.ClientAreaAnimation && Motion>0){
                var scale=new ScaleTransform();
                number.RenderTransform=scale;
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(230*Motion)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            }
            number.Text=value;
        }
    }
    void AddIcon(StackPanel row,string name,string path,string symbol,int tint,Action action){
        var scale=new ScaleTransform();
        var tile=new Border{Width=42,Height=42,CornerRadius=new CornerRadius(12),Background=new SolidColorBrush(RGB(tint)),
            RenderTransformOrigin=new Point(.5,.5),RenderTransform=scale,Child=new TextBlock{Text=symbol,
            FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=Brushes.White,FontSize=23,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}};
        if(path==null)tile.Child=new Image{Source=win.Icon};
        else if(File.Exists(path)){
            try{
                using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(path)){
                    if(icon!=null)tile.Child=new Image{Width=34,Height=34,Source=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions())};
                }
            }catch(System.ComponentModel.Win32Exception){}catch(ArgumentException){}catch(IOException){}
        }
        var b=new Button{Content=tile,Background=Brushes.Transparent,ToolTip=name,Template=pill,Padding=new Thickness(6),
            Cursor=System.Windows.Input.Cursors.Hand};
        System.Windows.Automation.AutomationProperties.SetName(b,name);
        Action<double> grow=factor=>{
            if(!SystemParameters.ClientAreaAnimation || Motion==0)return;
            var anim=new DoubleAnimation(factor,TimeSpan.FromMilliseconds(165*Motion)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
        };
        b.MouseEnter+=delegate{grow(1.28);};b.MouseLeave+=delegate{grow(1);};
        b.Click+=delegate{
            try{action();}catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(ex.Message,"AralShyq");}
        };
        row.Children.Add(b);
    }
    void CreateLauncher(){
        int side=Opt("side",3);
        var row=new StackPanel{Orientation=side==0?Orientation.Horizontal:Orientation.Vertical};
        AddIcon(row,"AralShyq",null,"",0x112D32,delegate{OpenSettings();});
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
        AddIcon(row,L("Файлы|Файлдар|Files"),folder,"\uE838",0x33465A,delegate{Process.Start(folder);});
        foreach(string exe in new[]{"calc.exe","notepad.exe"}){
            string file=Path.Combine(Environment.SystemDirectory,exe);
            AddIcon(row,exe=="calc.exe"?L("Калькулятор|Калькулятор|Calculator"):L("Блокнот|Блокнот|Notepad"),
                file,"\uE70B",0x354256,delegate{Process.Start(file);});
        }
        foreach(string pin in pins){
            string file=pin;
            if(!Directory.Exists(file) && !(File.Exists(file) && String.Equals(Path.GetExtension(file),".exe",StringComparison.OrdinalIgnoreCase)))continue;
            AddIcon(row,Path.GetFileNameWithoutExtension(file),file,"\uE838",0x38576A,delegate{Process.Start(file);});
        }
        AddIcon(row,L("Музыка|Музыка|Music"),"","\uE8D6",0x137665,delegate{OpenFromTray(true);});
        AddIcon(row,L("Инструменты|Құралдар|Tools"),"","\uE916",0x865239,delegate{OpenFromTray(false);});
        bool flush=Opt("dockStyle",2)>0;
        var frame=new Border{Child=row,Padding=new Thickness(6),CornerRadius=!flush?new CornerRadius(23):
            side==0?new CornerRadius(23,23,0,0):side==1?new CornerRadius(0,23,23,0):new CornerRadius(23,0,0,23),
            Background=new SolidColorBrush(Color.FromArgb(232,15,23,30)),BorderThickness=new Thickness(1),
            BorderBrush=new SolidColorBrush(Color.FromArgb(60,220,255,244))};
        var area=WorkArea();
        double size=Math.Min(new[]{1,.85,1.15,1.3}[Opt("dockSize",4)],(side==0?area.Width:area.Height)/(row.Children.Count*54+14));
        frame.LayoutTransform=new ScaleTransform(size,size);
        frame.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var r=frame.DesiredSize;
        double gap=flush?0:10;
        launcher=Floating(frame,true);
        launcher.Left=side==0?area.Left+(area.Width-r.Width)/2:side==1?area.Left+gap:area.Right-gap-r.Width;
        launcher.Top=side==0?area.Bottom-gap-r.Height:area.Top+(area.Height-r.Height)/2;
        launcher.Show();
    }
    void TestDesktop(){
        UpdateDesktop("");
        if(launcher!=null || desktopClock!=null)throw new Exception("Widgets must be opt-in");
        prefs["clockWidget"]="1";prefs["launcher"]="1";
        for(int i=0;i<4;i++){
            prefs["face"]=prefs["dockSize"]=i.ToString();prefs["side"]=(i%3).ToString();
            UpdateDesktop("");TickClock();
            if(!desktopClock.IsVisible || !launcher.IsVisible || digits[0].Text.Length!=2)throw new Exception("Desktop widgets");
        }
        prefs["clockWidget"]="0";UpdateDesktop("clockWidget");
        if(desktopClock!=null || !launcher.IsVisible)throw new Exception("Clock toggle");
        prefs["launcher"]="0";UpdateDesktop("launcher");
        if(launcher!=null)throw new Exception("Dock toggle");
        Console.WriteLine("Opt-in widgets, 4 clock faces, 3 dock positions, independent disable OK");
    }
}

