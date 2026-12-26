using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Dock {
    readonly DispatcherTimer lyricClock=new DispatcherTimer();
    CancellationTokenSource lyricQuery;
    bool lyricResolved;
    int lyricIndex=-2;
    double lyricPosition,lyricRate;
    readonly System.Diagnostics.Stopwatch lyricElapsed=new System.Diagnostics.Stopwatch();
    double LyricTime {get{return lyricPosition+lyricElapsed.Elapsed.TotalSeconds*lyricRate;}}
    double lyricDelay;
    string TimingKey(){
        var parts=(lastTrack??"").Split('\n');
        if(parts.Length!=3 || string.IsNullOrWhiteSpace(parts[1]))return null;
        string identity=(parts[1].Trim()+"\n"+parts[2].Trim()).Normalize().ToUpperInvariant();
        using(var hash=System.Security.Cryptography.SHA256.Create())
            return "lyric."+BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity))).Replace("-","");
    }
    void AdjustLyrics(double delta){
        lyricDelay=delta==0?0:Math.Max(-10,Math.Min(10,lyricDelay+delta));
        var key=TimingKey();
        if(key!=null){
            if(lyricDelay==0)prefs.Remove(key);
            else prefs[key]=((int)(lyricDelay*2)).ToString();
            SavePrefs();
        }
        DisplayDelay();
    }
    void DisplayDelay(){
        Find<Button>("LyricReset").Content=lyricDelay.ToString("+0.0;-0.0;0.0")+L(" с| с| s");
        ShowVerse();
    }
    void SetupLyrics(){
        Find<Button>("LyricEarlier").Click+=delegate{AdjustLyrics(-.5);};
        Find<Button>("LyricLater").Click+=delegate{AdjustLyrics(.5);};
        Find<Button>("LyricReset").Click+=delegate{AdjustLyrics(0);};
        var pane=Find<Grid>("LyricPane");
        var button=Find<Button>("Lyrics");
        button.Click+=delegate{
            pane.Visibility=pane.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            if(pane.Visibility==Visibility.Collapsed)button.Foreground=Brushes.White;
        };
        button.MouseRightButtonUp+=(s,e)=>{e.Handled=true;LoadLyrics();};
        Find<Button>("LyricFile").Click+=delegate{LoadLyrics();};
        Find<Button>("LyricRetry").Click+=delegate{verses.Clear();ResetLyrics();};
        lyricClock.Tick+=delegate{ShowVerse();};
        pane.IsVisibleChanged+=delegate{
            if(!pane.IsVisible){lyricClock.Stop();CancelLyrics();return;}
            button.Foreground=Brushes.Aquamarine;
            SetLyricArt();
            ShowVerse();
            SearchLyrics();
            if(!testing)UpdateMedia(true);
        };
        win.Closed+=delegate{lyricClock.Stop();CancelLyrics();};
    }
    void SetLyricArt(){
        var art=Find<Border>("LyricArt");
        art.Background=null;
        if(displayed==null)return;
        // Downsample once. WPF interpolates the small texture without a live blur effect.
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawImage(displayed,new Rect(0,0,8,8));
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        var bitmap=new RenderTargetBitmap(8,8,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();
        art.Background=new ImageBrush(bitmap){Opacity=.6};
    }
    void CancelLyrics(){
        var old=lyricQuery;lyricQuery=null;
        if(old!=null)old.Cancel();
    }
    void ResetLyrics(){
        CancelLyrics();lyricClock.Stop();lyricIndex=-2;lyricResolved=false;
        lyricDelay=0;
        Find<StackPanel>("LyricTiming").Visibility=Visibility.Collapsed;
        Find<StackPanel>("LyricRows").Children.Clear();
        Find<TextBlock>("LyricSource").Text="";
        Find<TextBlock>("LyricHint").Text="";
        var pane=Find<Grid>("LyricPane");
        if(Opt("musicPlus",2)==0)pane.Visibility=Visibility.Collapsed;
        if(pane.IsVisible)SearchLyrics();
    }
    public class LyricResult {
        public string trackName {get;set;}
        public string artistName {get;set;}
        public string plainLyrics {get;set;}
        public string syncedLyrics {get;set;}
        public double? duration {get;set;}
    }
    static LyricResult MatchLyrics(string json,string title,string artist,double length){
        var records=new JavaScriptSerializer().Deserialize<LyricResult[]>(json);
        LyricResult best=null;
        double score=double.MaxValue;
        foreach(var item in records){
            if(item==null || !string.Equals(title,item.trackName,StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(artist,item.artistName,StringComparison.OrdinalIgnoreCase))continue;
            double gap=length>0 && item.duration.HasValue?Math.Abs(length-item.duration.Value):0;
            if(gap>4)continue;
            bool timed=!string.IsNullOrWhiteSpace(item.syncedLyrics);
            if(!timed && string.IsNullOrWhiteSpace(item.plainLyrics))continue;
            double rank=gap+(timed?0:10);
            if(rank<score){best=item;score=rank;}
        }
        return best;
    }
    static async Task<LyricResult> RequestLyrics(string title,string artist,double length,CancellationToken token){
        var url="https://lrclib.net/api/search?track_name="+Uri.EscapeDataString(title)+"&artist_name="+Uri.EscapeDataString(artist);
        using(var request=new HttpRequestMessage(HttpMethod.Get,url)){
            request.Headers.UserAgent.ParseAdd("AralShyq/1.2.2 (+https://github.com/Shapi07/AralShyq)");
            using(var response=await http.SendAsync(request,token).ConfigureAwait(false)){
                response.EnsureSuccessStatusCode();
                string json=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return MatchLyrics(json,title,artist,length);
            }
        }
    }
    async void SearchLyrics(){
        if(testing || lyricResolved || lyricQuery!=null || !Find<Grid>("LyricPane").IsVisible)return;
        var hint=Find<TextBlock>("LyricHint");
        var track=lastTrack;
        var parts=(track??"").Split('\n');
        if(parts.Length!=3 || string.IsNullOrWhiteSpace(parts[1]) || string.IsNullOrWhiteSpace(parts[2])){
            hint.Text=L("Нужны название и исполнитель. Можно открыть LRC.|Ән атауы мен орындаушы қажет. LRC ашыңыз.|Title and artist required. You can open an LRC file.");
            return;
        }
        hint.Text=L("Ищем текст…|Мәтін ізделуде…|Looking for lyrics…");
        Find<TextBlock>("LyricSource").Text="LRCLIB";
        using(var query=new CancellationTokenSource()){
            lyricQuery=query;
            try{
                await Task.Delay(400,query.Token);
                var item=await RequestLyrics(parts[1].Trim(),parts[2].Trim(),duration,query.Token);
                if(lyricQuery!=query || lastTrack!=track)return;
                lyricResolved=true;
                var lines=ReadVerses(((item==null?null:item.syncedLyrics)??"").Split('\n'));
                if(lines.Count==0 && (item==null || string.IsNullOrWhiteSpace(item.plainLyrics))){
                    hint.Text=L("Текст не найден. Откройте свой LRC.|Мәтін табылмады. LRC ашыңыз.|No match. Open your LRC file.");
                    return;
                }
                SetLyrics(lines,item.plainLyrics,"LRCLIB");
            }catch(Exception){
                if(lyricQuery==query)hint.Text=L("Нет связи с LRCLIB. Нажмите ↻ или выберите LRC.|LRCLIB қолжетімсіз. ↻ немесе LRC таңдаңыз.|LRCLIB unavailable. Retry or open LRC.");
            }finally{if(lyricQuery==query)lyricQuery=null;}
        }
    }
    void SetLyrics(SortedList<double,string> lines,string plain,string source){
        lyricClock.Stop();lyricIndex=-2;verses.Clear();lyricResolved=true;
        var rows=Find<StackPanel>("LyricRows");
        rows.Children.Clear();
        var view=Find<ScrollViewer>("LyricView");
        view.ScrollToTop();
        Find<TextBlock>("LyricHint").Text="";
        bool timed=lines.Count>0 && lines.Count<=600;
        Find<StackPanel>("LyricTiming").Visibility=timed?Visibility.Visible:Visibility.Collapsed;
        Find<TextBlock>("LyricSource").Text=timed?source:source+L("  ·  Без тайминга|  ·  Уақытсыз|  ·  Plain text");
        rows.Margin=new Thickness(5,timed?60:6,5,timed?60:6);
        if(!timed){
            rows.Children.Add(new TextBlock{Text=plain??string.Join("\n",lines.Values),TextWrapping=TextWrapping.Wrap,FontSize=16,LineHeight=24,Margin=new Thickness(6)});
            return;
        }
        foreach(var pair in lines){
            verses.Add(pair.Key,pair.Value);
            double at=pair.Key;
            var label=new TextBlock{Text=pair.Value==""?"•  •  •":pair.Value,TextWrapping=TextWrapping.Wrap,
                FontWeight=FontWeights.Bold,FontSize=19,Width=258,Margin=new Thickness(0,6,0,6),RenderTransformOrigin=new Point(0,.5),RenderTransform=new ScaleTransform(.89,.89)};
            var row=new Button{Content=label,Background=Brushes.Transparent,Height=double.NaN,MinHeight=34,
                Opacity=.54,Margin=new Thickness(0),Focusable=false};
            row.Click+=delegate{SeekVerse(at);};
            rows.Children.Add(row);
        }
        int steps;
        string key=TimingKey();
        lyricDelay=key!=null && int.TryParse(ReadPref(key),out steps) && steps>=-20 && steps<=20?steps*.5:0;
        DisplayDelay();
    }
    async void SeekVerse(double seconds){
        seconds=Math.Max(0,Math.Min(duration,seconds+lyricDelay));
        var target=seekSession;
        var track=lastTrack;
        try{
            if(target!=null && duration>0 && await SeekTo(target,seconds/duration)){
                if(track==lastTrack){SyncLyrics(seconds,lyricRate);UpdateMedia(true);}
                return;
            }
        }catch(Exception){}
        Message(L("Перемотка недоступна|Айналдыру қолжетімсіз|Seeking unavailable"));
    }
    void SyncLyrics(double position,double rate){
        bool scheduled=lyricClock.IsEnabled && rate==lyricRate && Math.Abs(LyricTime-position)<.025;
        lyricPosition=position;lyricRate=rate;lyricElapsed.Restart();
        if(scheduled)return;
        if(verses.Count>0)ShowVerse();
    }
    void CheckLyrics(Action<int> pump){
        string sample="[{\"trackName\":\"Test\",\"artistName\":\"Demo\",\"duration\":151,\"syncedLyrics\":\"[00:00]A\"}]";
        if(MatchLyrics(sample,"TEST","Demo",150)==null || MatchLyrics(sample,"Test","Demo",180)!=null ||
            MatchLyrics(sample,"Test","Other",151)!=null)throw new Exception("Lyrics matching");
        var button=Find<Button>("Lyrics");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        win.UpdateLayout();
        SyncLyrics(.95,1);
        SetLyrics(ReadVerses(new[]{"[00:00]На стекле мерцает город","[00:01.10]Небо светится над нами","[00:02]И до самого рассвета","[00:04]Слышен тихий шум волны","[00:06]• • •"}),null,"LRC");
        pump(420);
        if(lyricIndex!=1)throw new Exception("Timed line");
        SyncLyrics(2.2,0);pump(550);
        if(Find<Border>("LyricArt").Background==null)throw new Exception("Lyrics art");
        if(lyricClock.IsEnabled || lyricIndex!=2 || Find<ScrollViewer>("LyricView").VerticalOffset<=0)throw new Exception("Lyrics pause");
        var delay=Find<Button>("LyricLater");
        if(delay==null)throw new Exception("Missing lyric timing controls");
        delay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(lyricIndex!=1 || lyricClock.IsEnabled)throw new Exception("Paused lyric delay");
        pump(550);Preview("preview-delay.png");
        Find<Button>("LyricReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(lyricIndex!=2)throw new Exception("Timing reset");
        pump(550);Preview("preview-lyrics.png");
        SyncLyrics(.1,1);
        if(lyricIndex!=0)throw new Exception("Lyrics rewind");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(lyricClock.IsEnabled)throw new Exception("Hidden lyric clock");
        SetLyrics(new SortedList<double,string>(),"A\nB","LRCLIB");
        if(verses.Count!=0 || Find<StackPanel>("LyricRows").Children.Count!=1)throw new Exception("Plain text");
        SongChanged();
        if(lyricResolved || Find<StackPanel>("LyricRows").Children.Count!=0)throw new Exception("Stale lyrics");
        Console.WriteLine("Lyrics match, time, pause, rewind, hidden idle, plain text and reset OK");
    }
    void FocusVerse(Button row,bool current,bool animate){
        var scale=(ScaleTransform)((TextBlock)row.Content).RenderTransform;
        double size=current?1:.89;
        double alpha=current?1:.54;
        double from=scale.ScaleX,opacity=row.Opacity;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        row.BeginAnimation(UIElement.OpacityProperty,null);
        scale.ScaleX=scale.ScaleY=size;
        row.Opacity=alpha;
        if(!animate)return;
        var time=TimeSpan.FromMilliseconds(310*Motion);
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        var zoom=new DoubleAnimation(from,size,time){FillBehavior=FillBehavior.Stop,EasingFunction=ease};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,zoom);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,zoom);
        row.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(opacity,alpha,time){FillBehavior=FillBehavior.Stop,EasingFunction=ease});
    }
    void ShowVerse(){
        lyricClock.Stop();
        var view=Find<ScrollViewer>("LyricView");
        if(!view.IsVisible || verses.Count==0)return;
        double seconds=LyricTime-lyricDelay;
        int lo=0,hi=verses.Count;
        while(lo<hi){int mid=(hi+lo)/2;if(verses.Keys[mid]<=seconds)lo=mid+1;else hi=mid;}
        if(lyricRate>0 && lo<verses.Count){
            lyricClock.Interval=TimeSpan.FromMilliseconds(Math.Max(15,Math.Min(60000,1000*(verses.Keys[lo]-seconds)/lyricRate)));
            lyricClock.Start();
        }
        int index=lo-1;
        if(index==lyricIndex)return;
        var rows=Find<StackPanel>("LyricRows");
        bool animate=SystemParameters.ClientAreaAnimation && Motion>0 && lyricIndex>=0 && Math.Abs(lyricIndex-index)==1;
        if(lyricIndex>=0)FocusVerse((Button)rows.Children[lyricIndex],false,animate);
        lyricIndex=index;
        if(index<0){rows.RenderTransform=Transform.Identity;view.ScrollToTop();return;}
        var active=(Button)rows.Children[index];
        FocusVerse(active,true,animate);
        view.UpdateLayout();
        double y=active.TranslatePoint(new Point(),rows).Y+rows.Margin.Top+(active.ActualHeight-view.ViewportHeight)/2;
        y=Math.Max(0,Math.Min(y,view.ScrollableHeight));
        double shift=y-view.VerticalOffset+rows.RenderTransform.Value.OffsetY;
        var move=new TranslateTransform();
        rows.RenderTransform=move;
        view.ScrollToVerticalOffset(y);
        if(animate && Math.Abs(shift)<130){
            var t=TimeSpan.FromMilliseconds(360*Motion);
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(shift,0,t){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});

        }
    }
}
