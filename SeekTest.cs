using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Media.Playback;
using Windows.Media.Core;
using Windows.Media.Control;

partial class Dock {
    [STAThread] public static int SeekTest(){
        try { ProbePlayback().GetAwaiter().GetResult(); return 0; }
        catch(Exception ex){Console.Error.WriteLine(ex); return 1;}
    }
    static async Task ProbePlayback(){
        string name="PulseTest"+Guid.NewGuid().ToString("N");
        string file=Path.Combine(Path.GetTempPath(),name+".wav");
        try {
            using(var w=new BinaryWriter(File.Create(file))){
                w.Write("RIFF".ToCharArray()); w.Write(960036);
                w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write(0x10001);
                w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(960000); w.Write(new byte[960000]);
            }
            var mgr=await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            using(var player=new MediaPlayer())
            using(var source=MediaSource.CreateFromUri(new Uri(file))){
                player.IsMuted=true;
                var item=new MediaPlaybackItem(source);
                var props=item.GetDisplayProperties();
                props.Type=Windows.Media.MediaPlaybackType.Music;
                props.MusicProperties.Title=name;
                item.ApplyDisplayProperties(props);
                player.Source=item;
                player.Play();
                for(int i=0;i<35;i++){
                    await Task.Delay(300);
                    var s=mgr.GetCurrentSession();
                    if(s==null || (await Read(s.TryGetMediaPropertiesAsync())).Title!=name) continue;
                    var line=s.GetTimelineProperties();
                    if(line.EndTime.TotalSeconds<59) continue;
                    Console.WriteLine("Seek enabled: "+s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled);
                    foreach(double ratio in new[]{.75,.25}){
                        if(!await SeekTo(s,ratio)) throw new Exception("Rejected");
                        await Task.Delay(800);
                        double actual=player.PlaybackSession.Position.TotalSeconds;
                        Console.WriteLine("Expected {0}s, actual {1:0.00}s",ratio*60,actual);
                        if(Math.Abs(actual-ratio*60)>2) throw new Exception("Position mismatch");
                    }
                    return;
                }
                throw new Exception("No matching test session: "+player.PlaybackSession.PlaybackState);
            }
        } finally { File.Delete(file); }
    }
}
class SeekRunner { [STAThread] static int Main(){ return Dock.SeekTest(); } }
