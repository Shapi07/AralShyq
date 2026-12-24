using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Collections.Generic;

partial class Dock {
    static void PumpFor(int ms){
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static void ReportCpu(string label,Action run){
        using(var p=Process.GetCurrentProcess()){
            var t=p.TotalProcessorTime.TotalMilliseconds;
            var w=Stopwatch.StartNew();
            run();
            double c=p.TotalProcessorTime.TotalMilliseconds-t;
            Console.WriteLine("{0}: {1:0.0} ms CPU over {2:0.00} s ({3:0.00}% of one core)",label,c,w.Elapsed.TotalSeconds,c*100/w.Elapsed.TotalMilliseconds);
        }
    }
    internal void PlaybackBench(){
        win.ShowInTaskbar=false;
        win.Topmost=false;
        win.ShowActivated=false;
        win.Opacity=1;
        Console.WriteLine("Render tier "+(RenderCapability.Tier>>16));

        Find<CheckBox>("Notch").IsChecked=true;
        var cover=SampleArt(0x36B4FF,0x20237C);
        var wave=new double[48000];
        for(int i=0;i<wave.Length;i++){
            double time=i/48000d;
            wave[i]=.08*Math.Sin(2*Math.PI*90*time)*Math.Exp(-6*(time%.5))+
                .03*Math.Cos(2*Math.PI*820*time)*Math.Exp(-8*(time%.25))+
                .02*Math.Sin(2*Math.PI*7500*time)*Math.Exp(-15*(time%.125));
        }
        var bands=new Bands(48000);
        var sample=new double[5];
        ReportCpu("filters (120 s of PCM processed offline)",delegate{
            for(int k=0;k<120;k++){
                foreach(double v in wave)bands.Push(v);
                bands.TakeInto(sample);
            }
        });
        SpectrumRate(true);
        var update=playbackTimer;
        var elapsed=Stopwatch.StartNew();
        var gaps=new List<double>();
        double last=0;
        int n=0;
        bool drive=false;
        update.Tick+=delegate{
            if(!drive)return;
            double now=elapsed.Elapsed.TotalMilliseconds;
            int frames=(int)Math.Round(48*Math.Min(now-last,100));
            for(int j=0;j<frames;j++){bands.Push(wave[n++]);if(n==wave.Length)n=0;}
            bands.TakeInto(sample);
            ApplySpectrum(sample,now-last);
            if(last>0)gaps.Add(now-last);
            last=now;
        };
        var label=Find<StackPanel>("TitleStrip");
        foreach(string kind in new[]{"static","eq","scroll","both"}){
            bool moving=kind=="both"||kind=="scroll",eq=kind=="both"||kind=="eq";
            if(moving)Present(true,"Север","Арал",cover);
            Present(true,moving?"Полярное сияние — вечерняя версия":"Север","Арал",cover);
            drive=eq;
            n=0;last=elapsed.Elapsed.TotalMilliseconds;
            animated=eq;
            SetPlaybackRate();
            PumpFor(1600);
            double before=label.RenderTransform.Value.OffsetX;
            gaps.Clear();
            ReportCpu(kind,delegate{PumpFor(6000);});
            double after=label.RenderTransform.Value.OffsetX;
            if(eq && gaps.Count>0){
                gaps.Sort();
                Console.WriteLine("EQ ticks {0}, median {1:0.0} ms, p95 {2:0.0} ms",gaps.Count,gaps[gaps.Count/2],gaps[(int)(gaps.Count*.95)]);
            }
            if(moving)Console.WriteLine("Title: {0:F1} to {1:F1} DIP",before,after);
        }
        update.Stop();
    }
    internal static void Benchmark(){
        var d=new Dock();
        d.Run(true,false,d.PlaybackBench);
    }
}
class Bench {
    [STAThread] public static void Main(){Dock.Benchmark();}
}
