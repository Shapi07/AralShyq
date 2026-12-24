using System;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Forms=System.Windows.Forms;

partial class Dock {
    bool quickOpen,smartHidden,dockHidden;
    readonly DispatcherTimer noticeTimeout=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(2200)};
    IEasingFunction OpeningEase(IEasingFunction normal){
        return Opt("spring",2)==1?new BackEase{Amplitude=.55,EasingMode=EasingMode.EaseOut}:normal;
    }
    void Reveal(FrameworkElement row,double target,bool instant){
        if(target==0 && row.Visibility==Visibility.Collapsed)return;
        double from=row.Height;
        row.BeginAnimation(FrameworkElement.HeightProperty,null);
        row.Height=target;
        if(instant || !SystemParameters.ClientAreaAnimation || Motion==0){
            row.Visibility=target==0?Visibility.Collapsed:Visibility.Visible;
            return;
        }
        row.Visibility=Visibility.Visible;
        var anim=new DoubleAnimation(from,target,TimeSpan.FromMilliseconds((target>0?235:155)*Motion)){
            EasingFunction=target>0?OpeningEase(new CubicEase{EasingMode=EasingMode.EaseOut}):new SineEase{EasingMode=EasingMode.EaseInOut},
            FillBehavior=FillBehavior.Stop};
        if(target==0)anim.Completed+=delegate{if(row.Height==0)row.Visibility=Visibility.Collapsed;};
        row.BeginAnimation(FrameworkElement.HeightProperty,anim);
    }
    void Quick(bool show,bool instant=false){
        quickOpen=show;
        if(show){
            DismissNotice();
            Find<Button>("QuickPlay").Background=Find<Button>("Play").Background;
        }
        Reveal(Find<Grid>("Quick"),show?51:0,instant);
    }
    void DismissNotice(){
        noticeTimeout.Stop();
        Reveal(Find<Border>("Notice"),0,true);
    }
    void NotifyIsland(string icon,string text){
        if(Opt("notices",2)==0 || !win.IsVisible || Expanded || closing || quickOpen)return;
        Find<TextBlock>("NoticeIcon").Text=icon;
        Find<TextBlock>("NoticeText").Text=text;
        var row=Find<Border>("Notice");
        if(!noticeTimeout.IsEnabled)Reveal(row,30,false);
        noticeTimeout.Stop();noticeTimeout.Start();
    }
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)]struct Bounds {public int left,top,right,bottom;}
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Bounds rect);
    [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref System.Drawing.Point point);
    bool FullScreen(){
        var h=GetForegroundWindow();
        if(h==IntPtr.Zero || IsIconic(h))return false;
        int pid;
        GetWindowThreadProcessId(h,out pid);
        if(pid==ownPid)return false;
        var cls=new StringBuilder(128);
        GetClassName(h,cls,128);
        string kind=cls.ToString();
        if(kind=="Progman" || kind=="WorkerW" || kind.Contains("TrayWnd"))return false;
        return CoversScreen(h);
    }
    bool CoversScreen(IntPtr h){
        var display=Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(win).Handle);
        Bounds r;
        var pt=new System.Drawing.Point();
        if(!GetClientRect(h,out r) || !ClientToScreen(h,ref pt))return false;
        var b=display.Bounds;
        return pt.X<=b.Left+1 && pt.Y<=b.Top+1 && pt.X+r.right>=b.Right-1 && pt.Y+r.bottom>=b.Bottom-1;
    }
    void SmartHide(bool hide){
        if(hide){
            if(win.IsVisible){
                smartHidden=true;
                hoverDelay.Stop();Quick(false,true);DismissNotice();
                if(temporary && Expanded)TogglePanel();
                win.Hide();
            }
            if(launcher!=null && launcher.IsVisible){dockHidden=true;launcher.Hide();}
        }else{
            if(smartHidden){smartHidden=false;win.Show();Center();}
            if(dockHidden){dockHidden=false;if(launcher!=null)launcher.Show();}
        }
    }
    int ownPid;
    int previousVolume=-1;
    Forms.PowerLineStatus? previousPower;
    DeviceWatcher bluetooth;
    bool ready;
    void SetupFeatures(){
        using(var process=System.Diagnostics.Process.GetCurrentProcess())ownPid=process.Id;
        noticeTimeout.Tick+=delegate{noticeTimeout.Stop();Reveal(Find<Border>("Notice"),0,false);};
        win.Closed+=delegate{noticeTimeout.Stop();StopBluetooth();};
        win.IsVisibleChanged+=delegate{if(!win.IsVisible){Quick(false,true);DismissNotice();}};
    }
    void StopBluetooth(){
        var old=bluetooth;
        bluetooth=null;ready=false;
        if(old==null)return;
        try{old.Stop();}catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
    }
    void StartBluetooth(){
        if(testing || bluetooth!=null)return;
        try{
            var watcher=DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));
            bluetooth=watcher;
            watcher.EnumerationCompleted+=(s,e)=>win.Dispatcher.BeginInvoke(new Action(delegate{if(s==bluetooth)ready=true;}));
            watcher.Added+=(s,e)=>BluetoothNotice(s,true);
            watcher.Removed+=(s,e)=>BluetoothNotice(s,false);
            watcher.Start();
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e);StopBluetooth();}
    }
    void BluetoothNotice(DeviceWatcher source,bool connected){
        win.Dispatcher.BeginInvoke(new Action(delegate{
            if(ready && source==bluetooth)NotifyIsland("\uE702",L(connected?"BT подключён|BT қосылды|BT connected":"BT отключён|BT ажыратылды|BT disconnected"));
        }));
    }
    void ApplyFeatures(){
        if(Opt("smartHide",2)==0)SmartHide(false);
        if(Opt("quick",2)==0 || Opt("hover",2)>0)Quick(false,true);
        if(Opt("notices",2)==0){
            StopBluetooth();DismissNotice();previousPower=null;previousVolume=-1;
        }else StartBluetooth();
    }
    void FeatureTick(){
        if(Opt("smartHide",2)>0)SmartHide(FullScreen());
        if(Opt("notices",2)==0 || ticks%2!=0)return;
        var status=Forms.SystemInformation.PowerStatus.PowerLineStatus;
        if(previousPower.HasValue && previousPower!=status && status!=Forms.PowerLineStatus.Unknown){
            powerRefresh=DateTime.MinValue;
            NotifyIsland("\uE945",L(status==Forms.PowerLineStatus.Online?"Зарядка|Зарядталуда|Charging":"От батареи|Батарея|On battery"));
        }
        previousPower=status;
        if(!win.IsVisible || Expanded || quickOpen){previousVolume=-1;return;}
        try{
            float amount;bool mute;
            OutputMeter.Volume(null,false,out amount,out mute);
            int level=mute?-2:(int)Math.Round(amount*100);
            if(previousVolume!=-1 && previousVolume!=level)
                NotifyIsland(mute?"\uE74F":"\uE995",mute?L("Без звука|Дыбыссыз|Muted"):L("Громкость|Дыбыс|Volume")+"  "+level+"%");
            previousVolume=level;
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
    }
    void CheckFeatures(Action<int> pump){
        using(var form=new Forms.Form{FormBorderStyle=Forms.FormBorderStyle.None,ShowInTaskbar=false,StartPosition=Forms.FormStartPosition.Manual}){
            var monitorArea=Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(win).Handle).Bounds;
            var handle=form.Handle;
            form.Bounds=monitorArea;
            if(!CoversScreen(handle))throw new Exception("Full screen missed");
            form.Height-=50;
            if(CoversScreen(handle))throw new Exception("Windowed app hidden");
        }
        if(Expanded)TogglePanel();
        pump(440);
        Present(true,"Арал","AralShyq",SampleArt(0x27A8CD,0x182451));
        prefs["spring"]=prefs["quick"]=prefs["notices"]="1";
        inside=true;manualClose=false;HoverTick();pump(420);
        Pointer(false);pump(580);
        if(quickOpen || Find<Grid>("Quick").IsVisible)throw new Exception("Mini did not close");
        Pointer(true);pump(480);
        if(!quickOpen || Find<Grid>("Quick").ActualHeight<50 || Expanded)throw new Exception("Mini player");
        Preview("preview-quick.png");
        HeaderClick();pump(540);
        if(!Expanded || quickOpen)throw new Exception("Mini to full");
        TogglePanel();pump(490);
        NotifyIsland("\uE995","Громкость  65%");pump(360);
        if(!noticeTimeout.IsEnabled || Find<Border>("Notice").ActualHeight<29)throw new Exception("Notice");
        Preview("preview-notice.png");
        pump(2250);
        if(Find<Border>("Notice").IsVisible)throw new Exception("Notice timeout");
        SmartHide(true);if(win.IsVisible)throw new Exception("Auto hide");
        SmartHide(false);if(!win.IsVisible)throw new Exception("Restore");
        win.Hide();SmartHide(true);SmartHide(false);
        if(win.IsVisible)throw new Exception("Manual hide lost");
        win.Show();inside=false;
        prefs.Clear();ApplyFeatures();
        Console.WriteLine("Mini hover, spring, alerts, smart and manual hide OK");
    }
}
