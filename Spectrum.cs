using System;
using System.Runtime.InteropServices;
using System.Threading;

// Constant-peak band-pass filters. Only five peak values leave the audio thread.
sealed class Bands {
    readonly double[] gain=new double[5], a=new double[5], b=new double[5];
    readonly double[] z1=new double[5], z2=new double[5], peaks=new double[5];
    public Bands(int rate){
        int[] hz={90,270,820,2500,7500};
        for(int i=0;i<5;i++){
            double w=2*Math.PI*Math.Min(rate*.44,hz[i])/rate;
            double alpha=Math.Sin(w)/1.8;
            gain[i]=alpha/(1+alpha);
            a[i]=2*Math.Cos(w)/(1+alpha);
            b[i]=(1-alpha)/(1+alpha);
        }
    }
    public void Push(double x){
        for(int i=0;i<5;i++){
            double input=gain[i]*x;
            double output=input+z1[i];
            z1[i]=a[i]*output+z2[i];
            z2[i]=-input-b[i]*output;
            peaks[i]=Math.Max(peaks[i],Math.Abs(output));
        }
    }
    public double[] Take(){
        var snapshot=new double[5];
        TakeInto(snapshot);
        return snapshot;
    }
    public void TakeInto(double[] snapshot){
        Array.Copy(peaks,snapshot,5);
        Array.Clear(peaks,0,5);
    }
}

sealed class OutputMeter {
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Devices {
        void EnumAudioEndpoints();
        void GetDefaultAudioEndpoint(int flow,int role,out Device endpoint);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        void Activate(ref Guid iid,int ctx,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)] out object value);
        void OpenPropertyStore();
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Client {
        void Initialize(int mode,uint flags,long duration,long period,IntPtr format,IntPtr session);
        void GetBufferSize();
        void GetStreamLatency();
        void GetCurrentPadding();
        void IsFormatSupported();
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod();
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle();
        void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object value);
    }
    [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Reader {
        void GetBuffer(out IntPtr data,out int frames,out int flags,IntPtr device,IntPtr stamp);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface EndpointVolume {
        void RegisterControlChangeNotify();
        void UnregisterControlChangeNotify();
        void GetChannelCount();
        void SetMasterVolumeLevel();
        void SetMasterVolumeLevelScalar(float value,ref Guid context);
        void GetMasterVolumeLevel();
        void GetMasterVolumeLevelScalar(out float value);
        void SetChannelVolumeLevel();
        void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();
        void GetChannelVolumeLevelScalar();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute,ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    public static void Volume(double? percent,bool toggle,out float value,out bool mute){
        var devices=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        Device device=null;
        object obj=null;
        try{
            devices.GetDefaultAudioEndpoint(0,1,out device);
            Guid iid=typeof(EndpointVolume).GUID,context=Guid.Empty;
            device.Activate(ref iid,23,IntPtr.Zero,out obj);
            var endpoint=(EndpointVolume)obj;
            endpoint.GetMute(out mute);
            if(toggle){mute=!mute;endpoint.SetMute(mute,ref context);}
            if(percent.HasValue) endpoint.SetMasterVolumeLevelScalar((float)(Math.Max(0,Math.Min(100,percent.Value))/100),ref context);
            endpoint.GetMasterVolumeLevelScalar(out value);
        }finally{Release(obj);Release(device);Release(devices);}
    }
    volatile bool stopped;
    readonly double[] snapshot=new double[5];
    public volatile int Interval=30;
    public void ReadLevels(double[] values){
        lock(snapshot)Array.Copy(snapshot,values,5);
    }
    public volatile string Status="Starting";
    public volatile int Packets;
    public void Start(){
        var worker=new Thread(Run){IsBackground=true,Name="AralShyq spectrum"};
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }
    public void Stop(){ stopped=true; }
    void Run(){
        while(!stopped){
            try{ Listen(); }
            catch(Exception ex){
                Status=ex.Message;
                lock(snapshot)Array.Clear(snapshot,0,5);
                for(int i=0;i<30 && !stopped;i++) Thread.Sleep(100);
            }
        }
    }
    static void Release(object obj){ if(obj!=null) Marshal.ReleaseComObject(obj); }
    void Listen(){
        var devices=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        Device device=null;
        object audio=null,capture=null;
        IntPtr format=IntPtr.Zero;
        try {
            devices.GetDefaultAudioEndpoint(0,1,out device);
            string id;
            device.GetId(out id);
            Guid iid=typeof(Client).GUID;
            device.Activate(ref iid,23,IntPtr.Zero,out audio);
            var client=(Client)audio;
            client.GetMixFormat(out format);
            int tag=(ushort)Marshal.ReadInt16(format);
            int channels=Marshal.ReadInt16(format,2),rate=Marshal.ReadInt32(format,4),bits=Marshal.ReadInt16(format,14);
            if(tag==65534) tag=Marshal.ReadInt32(format,24);
            bool floating=tag==3 && bits==32;
            if(!floating && !(tag==1 && bits==16)) throw new NotSupportedException("Unsupported playback format");
            client.Initialize(0,0x20000,1000000,0,format,IntPtr.Zero);
            iid=typeof(Reader).GUID;
            client.GetService(ref iid,out capture);
            var reader=(Reader)capture;
            var bands=new Bands(rate);
            var floats=new float[rate*channels/10];
            var shorts=floating?null:new short[floats.Length];
            int count=0;
            client.Start();
            Status="Output "+rate+" Hz, "+channels+" channels";
            while(!stopped){
                int size;
                reader.GetNextPacketSize(out size);
                while(size>0 && !stopped){
                    int n,flags;
                    IntPtr ptr;
                    reader.GetBuffer(out ptr,out n,out flags,IntPtr.Zero,IntPtr.Zero);
                    try{
                        int total=n*channels;
                        if((flags&2)==0 && total<=floats.Length){
                            if(floating) Marshal.Copy(ptr,floats,0,total);
                            else Marshal.Copy(ptr,shorts,0,total);
                            for(int j=0;j<total;j+=channels){
                                double sample=floating?floats[j]:shorts[j]/32768.0;
                                if(channels>1) sample=(sample+(floating?floats[j+1]:shorts[j+1]/32768.0))*.5;
                                bands.Push(sample);
                            }
                        }else for(int j=0;j<n;j++) bands.Push(0);
                        Packets++;
                    } finally {reader.ReleaseBuffer(n);}
                    reader.GetNextPacketSize(out size);
                }
                lock(snapshot)bands.TakeInto(snapshot);
                if(++count%65==0){
                    Device current;
                    devices.GetDefaultAudioEndpoint(0,1,out current);
                    try{string next; current.GetId(out next); if(next!=id) break;}
                    finally{Release(current);}
                }
                Thread.Sleep(Interval);
            }
            client.Stop();
        } finally {
            if(format!=IntPtr.Zero) Marshal.FreeCoTaskMem(format);
            Release(capture); Release(audio); Release(device); Release(devices);
        }
    }
}
