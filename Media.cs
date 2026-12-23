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
    static async Task<bool> SeekTo(GlobalSystemMediaTransportControlsSession target,double ratio){
        var timeline=target.GetTimelineProperties();
        long ticks=Logic.Seek(timeline.StartTime.Ticks,timeline.EndTime.Ticks,ratio);
        return await Read(target.TryChangePlaybackPositionAsync(ticks));
    }
    bool dragging;
    double duration;
    string dragTrack;
    GlobalSystemMediaTransportControlsSession dragSession;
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
            image.DecodePixelWidth=128;
            image.StreamSource=input;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
    async void UpdateMedia(){
        if(loading || DateTime.UtcNow<nextAttempt) return;
        loading=true;
        try {
            if(manager==null) manager=await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            var session=manager.GetCurrentSession();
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
            var status=session.GetPlaybackInfo().PlaybackStatus;
            bool playing=status==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            bool paused=status==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused;

            Find<Button>("Play").Content=playing ? "\uE769" : "\uE768";
            var line=session.GetTimelineProperties();
            double length=(line.EndTime-line.StartTime).TotalSeconds;
            duration=length;
            double position=(line.Position-line.StartTime).TotalSeconds;
            if(playing) position+=(DateTimeOffset.UtcNow-line.LastUpdatedTime).TotalSeconds*(session.GetPlaybackInfo().PlaybackRate??1);
            bar.Opacity=length>0?1:0;
            bar.Height=length>0?20:12;
            bar.IsHitTestVisible=length>0;
            Find<Border>("Thumb").Visibility=System.Windows.Visibility.Collapsed;
            if(length>0){
                if(session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled){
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
            if(testing) Console.WriteLine("Metadata OK: "+status+", title="+!string.IsNullOrWhiteSpace(data.Title));
            string title=data.Title??"", artist=data.Artist??"";
            if(paused && lastTrack!=null && lastTrack.StartsWith(session.SourceAppUserModelId+"\n",StringComparison.Ordinal)){
                if(string.IsNullOrWhiteSpace(title)) title=Find<TextBlock>("Track").Text;
                if(title==Find<TextBlock>("Track").Text && string.IsNullOrWhiteSpace(artist)) artist=Find<TextBlock>("MiniArtist").Text;
            }
            string key=session.SourceAppUserModelId+"\n"+title+"\n"+artist;
            bool changed=lastTrack!=key;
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
                    var current=manager.GetCurrentSession();
                    if(current==null || latest.Title!=data.Title || latest.Artist!=data.Artist ||
                       current.SourceAppUserModelId!=session.SourceAppUserModelId) return;
                }
            }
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
        } finally { loading=false; }
    }
}
