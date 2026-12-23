using System;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Foundation;

partial class Dock {
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession seekSession;
    DateTimeOffset lastSeek;
    double seekSeconds;
    string seekApp;
    double CurrentPosition(GlobalSystemMediaTransportControlsSession target,GlobalSystemMediaTransportControlsSessionTimelineProperties line){
        var playback=target.GetPlaybackInfo();
        bool local=target.SourceAppUserModelId==seekApp && lastSeek>line.LastUpdatedTime;
        double seconds=local?seekSeconds:(line.Position-line.StartTime).TotalSeconds;
        if(playback.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            seconds+=Math.Max(0,(DateTimeOffset.UtcNow-(local?lastSeek:line.LastUpdatedTime)).TotalSeconds)*(playback.PlaybackRate??1);
        return seconds;
    }
    async Task<bool> SeekTo(GlobalSystemMediaTransportControlsSession target,double ratio){
        var timeline=target.GetTimelineProperties();
        long ticks=Logic.Seek(timeline.StartTime.Ticks,timeline.EndTime.Ticks,ratio);
        var when=DateTimeOffset.UtcNow;
        if(!await Read(target.TryChangePlaybackPositionAsync(ticks))) return false;
        lastSeek=when;
        seekApp=target.SourceAppUserModelId;
        seekSeconds=(TimeSpan.FromTicks(ticks)-timeline.StartTime).TotalSeconds;
        return true;
    }
    bool dragging;
    double duration;
    string dragTrack;
    GlobalSystemMediaTransportControlsSession dragSession;
    async Task<bool> Jump(GlobalSystemMediaTransportControlsSession target,int offset){
        var timeline=target.GetTimelineProperties();
        double length=(timeline.EndTime-timeline.StartTime).TotalSeconds;
        if(length<=0) return false;
        double position=CurrentPosition(target,timeline);
        return await SeekTo(target,(position+offset)/length);
    }
    async void SkipSeconds(int offset){
        var target=seekSession;
        if(target==null){ Message("Плеер не поддерживает перемотку"); return; }
        try{
            if(!await Jump(target,offset)) Message("Плеер отклонил перемотку");
            else UpdateMedia();
        } catch(Exception){ Message("Перемотка недоступна"); }
    }
    void SetupSeek(){
        var bar=Find<Grid>("SeekBar");
        bar.MouseLeftButtonDown+=(s,e)=>{
            if(seekSession==null) return;
            dragTrack=lastTrack;
            dragSession=seekSession;
            dragging=bar.CaptureMouse();
            PreviewSeek(e.GetPosition(bar).X);
        };
        bar.MouseMove+=(s,e)=>{ if(dragging) PreviewSeek(e.GetPosition(bar).X); };
        bar.LostMouseCapture+=delegate { dragging=false; };
        bar.MouseLeftButtonUp+=async (s,e)=>{
            if(!dragging) return;
            double ratio=e.GetPosition(bar).X/bar.ActualWidth;
            bar.ReleaseMouseCapture();
            var target=dragSession;
            if(target==null || dragTrack!=lastTrack || seekSession==null) return;
            try {
                if(!await SeekTo(target,ratio)) Message("Плеер отклонил перемотку");
            } catch(Exception){ Message("Перемотка недоступна"); }
        };
    }
    void PreviewSeek(double x){
        double width=Find<Grid>("SeekBar").ActualWidth;
        double current=Math.Min(width,Math.Max(0,x));
        Find<Border>("Progress").Width=current;
        Find<Border>("Thumb").Margin=new System.Windows.Thickness(Math.Max(0,current-5),0,0,0);
        if(dragging && width>0) Find<TextBlock>("Elapsed").Text=Logic.Duration(duration*current/width);
    }
    DateTime nextAttempt;
    DateTime retryCover;
    bool loading;
    string lastTrack;

    static async Task<T> Read<T>(IAsyncOperation<T> op){
        // The Framework compiler uses separate WinMD files on machines without the SDK.
        for(int i=0;op.Status==AsyncStatus.Started;i++){
            if(i>=100){ op.Cancel(); throw new TimeoutException(); }
            await Task.Delay(40);
        }
        return op.GetResults();
    }

    static BitmapImage DecodeCover(byte[] bytes){
        using(var input=new System.IO.MemoryStream(bytes)){
            var image=new BitmapImage();
            image.BeginInit();
            image.CacheOption=BitmapCacheOption.OnLoad;
            image.DecodePixelWidth=224;
            image.StreamSource=input;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
    GlobalSystemMediaTransportControlsSession SelectedSession(){
        if(manualId!=null){
            int index=0;
            foreach(var item in manager.GetSessions()){
                if(item.SourceAppUserModelId!=manualId) continue;
                if(index++==manualIndex) return manual=item;
            }
            if(manual!=null) Message("Плеер закрыт · временно включён авто");
            manual=null;
        }
        return manager.GetCurrentSession();
    }
    async void UpdateMedia(){
        if(loading || DateTime.UtcNow<nextAttempt) return;
        loading=true;
        int version=selectionVersion;
        try {
            if(manager==null) manager=await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            if(version!=selectionVersion) return;
            var session=SelectedSession();
            visibleSession=session;
            Find<TextBlock>("PlayerName").Text=manual==null?(session==null?"Авто":"Авто · "+PlayerLabel(session)):PlayerLabel(session);
            var bar=Find<Grid>("SeekBar");

            seekSession=null;
            bar.Cursor=null;
            Find<Grid>("Times").Visibility=System.Windows.Visibility.Collapsed;
            if(testing) Console.WriteLine(session==null?"Media API OK, idle":"Session available");

            if(session==null){
                Present(false,"Сейчас тихо","Запустите музыку или видео",null);
                bar.Opacity=0;
                bar.IsHitTestVisible=false;
                bar.Height=12;
                lastTrack=null;

                Find<TextBlock>("Track").ToolTip=null;

                Find<Button>("Play").Content="\uE768";
                Find<Border>("Progress").Width=0;
                return;
            }
            var playback=session.GetPlaybackInfo();
            var status=playback.PlaybackStatus;
            bool playing=status==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            bool paused=status==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused;

            Find<Button>("Play").Content=playing ? "\uE769" : "\uE768";
            var line=session.GetTimelineProperties();
            double length=(line.EndTime-line.StartTime).TotalSeconds;
            duration=length;
            if(!playing) seekApp=null;
            double position=CurrentPosition(session,line);
            bar.Opacity=length>0?1:0;
            bar.Height=length>0?20:12;
            bar.IsHitTestVisible=length>0;
            Find<Border>("Thumb").Visibility=System.Windows.Visibility.Collapsed;
            if(length>0){
                if(playback.Controls.IsPlaybackPositionEnabled){
                    seekSession=session;
                    Find<Border>("Thumb").Visibility=System.Windows.Visibility.Visible;
                    bar.Cursor=System.Windows.Input.Cursors.Hand;
                }
                Find<Grid>("Times").Visibility=System.Windows.Visibility.Visible;
                if(!dragging) Find<TextBlock>("Elapsed").Text=Logic.Duration(Math.Min(length,position));
                Find<TextBlock>("Length").Text=Logic.Duration(length);
            }
            if(!dragging) PreviewSeek(length>0 ? bar.ActualWidth*position/length : 0);
            var data=await Read(session.TryGetMediaPropertiesAsync());
            if(version!=selectionVersion) return;
            if(testing) Console.WriteLine("Metadata OK: "+status+", title="+!string.IsNullOrWhiteSpace(data.Title));
            string title=data.Title??"", artist=data.Artist??"";
            if(paused && lastTrack!=null && lastTrack.StartsWith(session.SourceAppUserModelId+"\n",StringComparison.Ordinal)){
                if(string.IsNullOrWhiteSpace(title)) title=Find<TextBlock>("Track").Text;
                if(title==Find<TextBlock>("Track").Text && string.IsNullOrWhiteSpace(artist)) artist=Find<TextBlock>("MiniArtist").Text;
            }
            string key=session.SourceAppUserModelId+"\n"+title+"\n"+artist;
            bool changed=lastTrack!=key;
            if(changed) seekApp=null;
            var image=changed?null:displayed;
            Color? color=changed?null:swatch;
            if(changed || (image==null && DateTime.UtcNow>=retryCover)){
                retryCover=DateTime.UtcNow.AddSeconds(3);
                try {
                    if(data.Thumbnail!=null){
                        using(var stream=await Read(data.Thumbnail.OpenReadAsync())){
                            if(stream.Size>0 && stream.Size<=5242880){
                                using(var reader=new Windows.Storage.Streams.DataReader(stream)){
                                    var bytes=new byte[await Read(reader.LoadAsync((uint)stream.Size))];
                                    reader.ReadBytes(bytes);
                                    var result=await Task.Run(()=>{
                                        var decoded=DecodeCover(bytes);
                                        return Tuple.Create(decoded,Swatch(decoded));
                                    });
                                    image=result.Item1;
                                    color=result.Item2;
                                    if(testing) Console.WriteLine("Cover decoded");
                                }
                            }
                        }
                    }
                }catch(Exception artError){
                    System.Diagnostics.Debug.WriteLine(artError);
                    if(testing) Console.Error.WriteLine(artError.Message);
                }
                // Skip a late thumbnail when the player already advanced.
                if(image!=null){
                    var latest=await Read(session.TryGetMediaPropertiesAsync());
                    var current=SelectedSession();
                    if(current==null || latest.Title!=data.Title || latest.Artist!=data.Artist ||
                       current.SourceAppUserModelId!=session.SourceAppUserModelId) return;
                }
            }
            if(version!=selectionVersion) return;
            lastTrack=key;
            Present(playing,string.IsNullOrWhiteSpace(title)?"Медиаплеер":title,artist,image,color,paused);
        } catch(Exception ex){
            nextAttempt=DateTime.UtcNow.AddSeconds(3);
            if(manager==null || ex is System.Runtime.InteropServices.COMException){
                Present(false,"Сейчас тихо","Запустите музыку или видео",null);
                lastTrack=null;
                manager=null;
            }
            if(testing){ Console.Error.WriteLine(ex); Environment.ExitCode=2; }
            System.Diagnostics.Debug.WriteLine(ex);
            if(manager==null) Find<TextBlock>("Artist").Text="Доступны системные медиакнопки";
        } finally { loading=false; if(version!=selectionVersion) UpdateMedia(); }
    }
}
