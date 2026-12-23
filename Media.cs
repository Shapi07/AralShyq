using System;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Foundation;

partial class Dock {
    GlobalSystemMediaTransportControlsSessionManager manager;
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

    async void UpdateMedia(){
        if(loading || !Find<StackPanel>("Body").IsVisible) return;
        loading=true;
        try {
            if(manager==null) manager=await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            var session=manager.GetCurrentSession();
            if(testing) Console.WriteLine(session==null?"Media API OK, idle":"Session available");
            var cover=Find<ImageBrush>("Cover");
            if(session==null){
                lastTrack=null;
                cover.ImageSource=null;
                Find<TextBlock>("Track").Text="Сейчас тихо";
                Find<TextBlock>("Artist").Text="Запустите музыку или видео";
                Find<Button>("Play").Content="\uE768";
                Find<Border>("Progress").Width=0;
                return;
            }
            var playing=session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            Find<Button>("Play").Content=playing ? "\uE769" : "\uE768";
            var line=session.GetTimelineProperties();
            double length=(line.EndTime-line.StartTime).TotalSeconds;
            double position=(line.Position-line.StartTime).TotalSeconds;
            if(playing) position+=(DateTimeOffset.UtcNow-line.LastUpdatedTime).TotalSeconds;
            Find<Border>("Progress").Width=length>0 ? 326*Math.Max(0,Math.Min(1,position/length)) : 0;
            var data=await Read(session.TryGetMediaPropertiesAsync());
            Find<TextBlock>("Track").Text=string.IsNullOrWhiteSpace(data.Title) ? "Медиаплеер" : data.Title;
            Find<TextBlock>("Artist").Text=string.IsNullOrWhiteSpace(data.Artist) ? (playing?"Воспроизведение":"На паузе") : data.Artist;
            if(testing) Console.WriteLine("Metadata OK");
            string key=session.SourceAppUserModelId+"\n"+data.Title+"\n"+data.Artist;
            if(lastTrack==key) return;
            cover.ImageSource=null;
            if(data.Thumbnail==null) return;
            lastTrack=key;
            using(var stream=await Read(data.Thumbnail.OpenReadAsync())){
                if(stream.Size==0 || stream.Size>5242880) return;
                using(var reader=new Windows.Storage.Streams.DataReader(stream)){
                    var bytes=new byte[await Read(reader.LoadAsync((uint)stream.Size))];
                    reader.ReadBytes(bytes);
                    using(var input=new System.IO.MemoryStream(bytes)){
                        var image=new BitmapImage();
                        image.BeginInit();
                        image.CacheOption=BitmapCacheOption.OnLoad;
                        image.DecodePixelWidth=128;
                        image.StreamSource=input;
                        image.EndInit();
                        cover.ImageSource=image;
                        if(testing) Console.WriteLine("Cover decoded");
                    }
                }
            }
        } catch(Exception ex){
            if(testing){ Console.Error.WriteLine(ex); Environment.ExitCode=2; }
            System.Diagnostics.Debug.WriteLine(ex);
            if(manager==null) Find<TextBlock>("Artist").Text="Доступны системные медиакнопки";
        } finally { loading=false; }
    }
}



