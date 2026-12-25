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

    static string testPreference;
    static void VerifyMini(string expected,Action change){
        Exception failure=null;
        var ui=new System.Threading.Thread(()=>{
            try{
                var dock=new Dock{preferenceFile=testPreference};
                dock.Run(true,true,delegate {
                    var title=dock.Find<System.Windows.Controls.TextBlock>("MiniTitle");
                    if(change==null){
                        if(dock.manual==null) throw new Exception("Manual paused player lost");
                        if(dock.playingNow || !dock.miniVisible || title.Text!=expected+"B" || dock.ShellColor().G<=dock.ShellColor().B)
                            throw new Exception("Paused track or tint missing");
                        Console.WriteLine("Paused session at startup: title and tint OK");
                    }else if(title.Text==expected){
                        title.Text="Ночной рейс";
                        dock.win.UpdateLayout();
                        dock.Preview("preview-cover.png");
                        title.Text=expected;
                        dock.OpenPicker();
                        var rows=dock.Find<System.Windows.Controls.StackPanel>("Players").Children;
                        Console.WriteLine("Picker session count: "+(rows.Count-1));
                        if(rows.Count<2) throw new Exception("Missing player");
                        dock.Choose(dock.visibleSession);
                        var previous=dock.ShellColor();
                        change();
                        var frame=new System.Windows.Threading.DispatcherFrame();
                        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                        int count=0;
                        timer.Tick+=delegate {
                            if(++count>16){ frame.Continue=false; return; }
                            if(title.Text==expected+"B" && !dock.loading){
                                if(dock.ShellColor().G>dock.ShellColor().B && dock.ShellColor()!=previous)
                                    frame.Continue=false;
                            }else if(!dock.loading) dock.UpdateMedia();
                        };
                        timer.Start();
                        System.Windows.Threading.Dispatcher.PushFrame(frame);
                        timer.Stop();
                        if(count>16) throw new Exception("Track change timeout");
                        if(dock.manual==null) throw new Exception("Lost selection on refresh");
                        Console.WriteLine("Live session changed title, cover and tint");
                        if(dock.seekSession==null || dock.duration<59)throw new Exception("Test timeline unavailable");
                        dock.SetLyrics(ReadVerses(new[]{"[00:00]A","[00:22]B"}),null,"Test");
                        var lyric=(System.Windows.Controls.Button)dock.Find<System.Windows.Controls.StackPanel>("LyricRows").Children[1];
                        lyric.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        var waitSeek=new System.Windows.Threading.DispatcherFrame();
                        var timeout=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
                        int tries=0;
                        timeout.Tick+=delegate{if(++tries>30 || (dock.seekSeconds>21 && !dock.loading))waitSeek.Continue=false;};
                        timeout.Start();System.Windows.Threading.Dispatcher.PushFrame(waitSeek);timeout.Stop();
                        if(Math.Abs(dock.seekSeconds-22)>.2)throw new Exception("Lyric jump failed");
                    }
                });
                if(dock.playingNow!=(change!=null) || !dock.miniVisible || dock.Find<System.Windows.Controls.TextBlock>("MiniTitle").Text!=expected+"B")
                    throw new Exception("Unexpected mini title");
                if(dock.Find<System.Windows.Media.ImageBrush>("MiniCover").ImageSource==null)
                    throw new Exception("No mini artwork");
                Console.WriteLine("Collapsed media session: title and artwork OK");
            }catch(Exception ex){failure=ex;}
        });
        ui.SetApartmentState(System.Threading.ApartmentState.STA);
        ui.Start();
        ui.Join();
        if(failure!=null) throw failure;
    }
    static async Task ProbePlayback(){
        string name="PulseTest"+Guid.NewGuid().ToString("N");
        string file=Path.Combine(Path.GetTempPath(),name+".wav");
        testPreference=Path.ChangeExtension(file,".txt");
        string art=Path.ChangeExtension(file,".png");
        string second=Path.ChangeExtension(file,".green.png");
        try {
            using(var bitmap=new System.Drawing.Bitmap(128,128))
            using(var g=System.Drawing.Graphics.FromImage(bitmap)){
                g.Clear(System.Drawing.Color.MidnightBlue);
                g.FillEllipse(System.Drawing.Brushes.Coral,20,12,88,88);
                bitmap.Save(art,System.Drawing.Imaging.ImageFormat.Png);
                g.Clear(System.Drawing.Color.SeaGreen);
                g.FillEllipse(System.Drawing.Brushes.LightGreen,30,30,68,68);
                bitmap.Save(second,System.Drawing.Imaging.ImageFormat.Png);
            }
            using(var w=new BinaryWriter(File.Create(file))){
                w.Write("RIFF".ToCharArray()); w.Write(960036);
                w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write(0x10001);
                w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(960000); w.Write(new byte[960000]);
            }
            float level,verified;
            bool mute,check;
            OutputMeter.Volume(null,false,out level,out mute);
            OutputMeter.Volume(level*100.0,false,out verified,out check);
            if(Math.Abs(verified-level)>.001 || check!=mute) throw new Exception("Volume state");
            Console.WriteLine("Windows endpoint read/write OK, volume and mute unchanged");
            var mgr=await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            using(var player=new MediaPlayer())
            using(var source=MediaSource.CreateFromUri(new Uri(file))){
                player.IsMuted=true;
                var item=new MediaPlaybackItem(source);
                var props=item.GetDisplayProperties();
                props.Type=Windows.Media.MediaPlaybackType.Music;
                props.MusicProperties.Title=name;
                props.MusicProperties.Artist="AralShyq";
                var artwork=await Read(Windows.Storage.StorageFile.GetFileFromPathAsync(art));
                props.Thumbnail=Windows.Storage.Streams.RandomAccessStreamReference.CreateFromFile(artwork);
                item.ApplyDisplayProperties(props);
                player.Source=item;
                var meter=new OutputMeter();
                meter.Start();
                player.Play();
                for(int i=0;i<35;i++){
                    await Task.Delay(300);
                    var s=mgr.GetCurrentSession();
                    if(s==null || (await Read(s.TryGetMediaPropertiesAsync())).Title!=name) continue;
                    var line=s.GetTimelineProperties();
                    if(line.EndTime.TotalSeconds<59) continue;
                    var next=await Read(Windows.Storage.StorageFile.GetFileFromPathAsync(second));
                    VerifyMini(name,delegate {
                        props.MusicProperties.Title=name+"B";
                        props.Thumbnail=Windows.Storage.Streams.RandomAccessStreamReference.CreateFromFile(next);
                        item.ApplyDisplayProperties(props);
                    });
                    double verseAt=player.PlaybackSession.Position.TotalSeconds;
                    if(Math.Abs(verseAt-22)>3)throw new Exception("Lyric position mismatch");
                    Console.WriteLine("Clicked lyric at 22s, actual {0:0.00}s",verseAt);
                    Console.WriteLine("Seek enabled: "+s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled);
                    var controls=new Dock();
                    foreach(double ratio in new[]{.75,.25}){
                        if(!await controls.SeekTo(s,ratio)) throw new Exception("Rejected");
                        await Task.Delay(800);
                        double actual=player.PlaybackSession.Position.TotalSeconds;
                        Console.WriteLine("Expected {0}s, actual {1:0.00}s",ratio*60,actual);
                        if(Math.Abs(actual-ratio*60)>2) throw new Exception("Position mismatch");
                    }
                    foreach(int offset in new[]{10,-10}){
                        double start=player.PlaybackSession.Position.TotalSeconds;
                        var snapshot=s.GetTimelineProperties();
                        Console.WriteLine("Actual={0}, reported={1}, age={2}, speed={3}",start,snapshot.Position.TotalSeconds,(DateTimeOffset.UtcNow-snapshot.LastUpdatedTime).TotalSeconds,s.GetPlaybackInfo().PlaybackRate);
                        if(!await controls.Jump(s,offset)) throw new Exception("Jump rejected");
                        await Task.Delay(650);
                        double delta=player.PlaybackSession.Position.TotalSeconds-start;
                        Console.WriteLine("Jump {0}s, actual delta {1:0.00}s",offset,delta);
                        if(Math.Abs(delta-offset)>2) throw new Exception("Jump mismatch");
                    }
                    meter.Stop();
                    player.Pause();
                    for(int n=0;n<35 && s.GetPlaybackInfo().PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused;n++) await Task.Delay(150);
                    if(s.GetPlaybackInfo().PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused) throw new Exception("Player did not pause");
                    var focused=mgr.GetCurrentSession();
                    Console.WriteLine("Paused test still current: "+(focused!=null && (await Read(focused.TryGetMediaPropertiesAsync())).Title==name+"B"));
                    VerifyMini(name,null);
                    Console.WriteLine("Restored saved player in a new instance");
                    Console.WriteLine("Meter: "+meter.Status+" packets="+meter.Packets);
                    if(!meter.Status.StartsWith("Output") || meter.Packets==0) throw new Exception("Audio meter");
                    return;
                }
                throw new Exception("No matching test session: "+player.PlaybackSession.PlaybackState);
            }
        } finally { File.Delete(testPreference); File.Delete(file); File.Delete(art); File.Delete(second); }
    }
}
class SeekRunner { [STAThread] static int Main(){ return Dock.SeekTest(); } }
