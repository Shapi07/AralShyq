using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;

partial class Dock {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string name);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
    static IntPtr TaskbarOn(string device){
        foreach(var cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            IntPtr h=IntPtr.Zero;
            while((h=FindWindowEx(IntPtr.Zero,h,cls,null))!=IntPtr.Zero)
                if(Forms.Screen.FromHandle(h).DeviceName==device)return h;
        }
        return IntPtr.Zero;
    }
    // The helper owns the visibility change. The pipe closes even if the UI process crashes.
    static int GuardBar(string device){
        IntPtr hidden=IntPtr.Zero;
        try{
            var stop=System.Threading.Tasks.Task.Factory.StartNew(()=>Console.In.ReadLine());
            while(!stop.IsCompleted){
                var h=TaskbarOn(device);
                if(h!=IntPtr.Zero && IsWindowVisible(h)){
                    if(ShowWindowAsync(h,0))hidden=h;
                }
                stop.Wait(350);
            }
        }finally{
            if(hidden!=IntPtr.Zero && TaskbarOn(device)==hidden)ShowWindowAsync(hidden,8);
        }
        return 0;
    }
    Process guard;
    string guardedDevice;
    void StopGuard(){
        if(guard==null)return;
        try{guard.StandardInput.Close();}catch(System.IO.IOException){}
        guard.WaitForExit(1200);
        guard.Dispose();guard=null;guardedDevice=null;
    }
    void StartGuard(string device){
        if(guard!=null && !guard.HasExited && guardedDevice==device)return;
        StopGuard();
        var info=new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"--guard-bar "+device){
            UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true
        };
        guard=Process.Start(info);
        guardedDevice=device;
    }
    void RestoreWindows(){
        prefs["launcher"]="0";
        UpdateDesktop("launcher");
        SavePrefs();
        if(settings!=null)PaintSettings();
    }
    static int TaskbarTest(){
        var d=new Dock();
        var device=Forms.Screen.PrimaryScreen.DeviceName;
        var bar=TaskbarOn(device);
        if(!IsWindowVisible(bar)){Console.Error.WriteLine("No visible primary taskbar");return 2;}
        try{
            d.StartGuard(device);
            if(!SpinWait.SpinUntil(()=>!IsWindowVisible(bar),4000))return 3;
            Console.WriteLine("Windows taskbar hidden");
            d.StopGuard();
            if(!SpinWait.SpinUntil(()=>IsWindowVisible(bar),2500))return 4;
            Console.WriteLine("Windows taskbar restored");
            return 0;
        }finally{
            d.StopGuard();
            if(!IsWindowVisible(bar) && TaskbarOn(device)==bar)ShowWindowAsync(bar,8);
        }
    }
}

