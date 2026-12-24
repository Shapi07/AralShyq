using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Windows.Media.Control;

partial class Dock {
    readonly SortedList<double,string> verses=new SortedList<double,string>();
    bool rotating;
    void UpdateVinyl(){
        var art=Find<System.Windows.Shapes.Rectangle>("FullArt");
        bool vinyl=Opt("vinyl",2)>0 && displayed!=null;
        var disc=Find<System.Windows.Shapes.Ellipse>("Vinyl");
        disc.Visibility=vinyl?Visibility.Visible:Visibility.Collapsed;
        art.Width=art.Height=vinyl?68:double.NaN;
        art.RadiusX=art.RadiusY=vinyl?34:16;
        bool spin=vinyl && playingNow && art.IsVisible && SystemParameters.ClientAreaAnimation && Motion>0 && !Eco;
        if(spin==rotating){if(!vinyl)art.RenderTransform=Transform.Identity;return;}
        rotating=spin;
        var rotate=art.RenderTransform as RotateTransform;
        if(rotate==null){
            art.RenderTransformOrigin=new Point(.5,.5);
            art.RenderTransform=rotate=new RotateTransform();
        }
        double angle=rotate.Angle;
        rotate.BeginAnimation(RotateTransform.AngleProperty,null);
        rotate.Angle=vinyl?angle:0;
        if(!spin)return;
        var a=new DoubleAnimation(angle,angle+360,TimeSpan.FromSeconds(14)){RepeatBehavior=RepeatBehavior.Forever};
        Timeline.SetDesiredFrameRate(a,30);
        rotate.BeginAnimation(RotateTransform.AngleProperty,a);
    }
    string SongName(){
        if(string.IsNullOrEmpty(lastTrack))return "";
        return lastTrack.Substring(lastTrack.IndexOf('\n')+1).Replace('\r',' ').Replace("\n"," · ").Trim(' ','·');
    }
    List<string> Favorites(){
        try{
            string data=Encoding.UTF8.GetString(Convert.FromBase64String(ReadPref("favorites")));
            return new List<string>(data.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries));
        }catch(FormatException){return new List<string>();}
    }
    void ChangeFavorite(string name){
        if(name=="")return;
        var list=Favorites();
        if(!list.Remove(name))list.Insert(0,name);
        prefs["favorites"]=Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n",list)));
        SavePrefs();FavoriteState();
    }
    void FavoriteState(){
        var b=Find<Button>("Favorite");
        var list=Favorites();
        b.Content=list.Contains(SongName())?"♥":"♡";
        var menu=new ContextMenu();
        menu.Items.Add(new MenuItem{Header=L("Избранное|Таңдаулылар|Favorites")+" · "+list.Count,IsEnabled=false});
        foreach(var entry in list){
            string name=entry;
            var item=new MenuItem{Header=new TextBlock{Text=name,MaxWidth=310,TextTrimming=TextTrimming.CharacterEllipsis}};
            var remove=new MenuItem{Header=L("Удалить|Өшіру|Remove")};
            remove.Click+=delegate{ChangeFavorite(name);};
            item.Items.Add(remove);menu.Items.Add(item);
        }
        b.ContextMenu=menu;
    }
    void SongChanged(){
        verses.Clear();
        Find<TextBlock>("Line").Visibility=Visibility.Collapsed;
        if(Opt("musicPlus",2)>0)FavoriteState();
    }
    static SortedList<double,string> ReadVerses(string[] lines){
        var result=new SortedList<double,string>();
        var pattern=new Regex(@"\[(\d{1,3}):([0-5]\d(?:\.\d{1,3})?)\]");
        foreach(var line in lines){
            var matches=pattern.Matches(line);
            if(matches.Count==0)continue;
            var text=line.Substring(line.LastIndexOf(']')+1).Trim();
            foreach(Match match in matches){
                double time=60*int.Parse(match.Groups[1].Value)+double.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture);
                result[time]=text;
            }
        }
        return result;
    }
    void LoadLyrics(){
        if(lastTrack==null){Message(L("Выберите трек|Әнді таңдаңыз|Select a track"));return;}
        var key=lastTrack;
        var dialog=new Microsoft.Win32.OpenFileDialog{Filter="LRC|*.lrc"};
        if(temporary)HeaderClick();
        if(dialog.ShowDialog(win)!=true || lastTrack!=key)return;
        try{
            if(new FileInfo(dialog.FileName).Length>524288)throw new InvalidDataException();
            var lines=ReadVerses(File.ReadAllLines(dialog.FileName));
            if(lines.Count==0)throw new InvalidDataException();
            verses.Clear();
            foreach(var line in lines)verses.Add(line.Key,line.Value);
            UpdateMedia();
        }catch(Exception){Message(L("Проверьте файл LRC|LRC файлын тексеріңіз|Check LRC file"));}
    }
    void PlaybackDetails(GlobalSystemMediaTransportControlsSessionPlaybackInfo info,double seconds){
        if(Opt("musicPlus",2)==0)return;
        var shuffle=Find<Button>("Shuffle");
        var repeat=Find<Button>("RepeatMode");
        shuffle.IsEnabled=info.Controls.IsShuffleEnabled;
        repeat.IsEnabled=info.Controls.IsRepeatEnabled;
        shuffle.Foreground=info.IsShuffleActive==true?Brushes.Aquamarine:Brushes.White;
        repeat.Foreground=info.AutoRepeatMode.GetValueOrDefault()!=Windows.Media.MediaPlaybackAutoRepeatMode.None?Brushes.Aquamarine:Brushes.White;
        repeat.Content=info.AutoRepeatMode==Windows.Media.MediaPlaybackAutoRepeatMode.Track?"\uE8ED":"\uE8EE";
        if(verses.Count==0)return;
        int lo=0,hi=verses.Count;
        while(lo<hi){int mid=(hi+lo)/2;if(verses.Keys[mid]<=seconds)lo=mid+1;else hi=mid;}
        var line=Find<TextBlock>("Line");
        string text=lo==0?"":verses.Values[lo-1];
        line.Visibility=text==""?Visibility.Collapsed:Visibility.Visible;
        if(line.Text==text)return;
        line.Text=text;
        if(SystemParameters.ClientAreaAnimation && Motion>0)line.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.3,1,TimeSpan.FromMilliseconds(170)));
    }
    async void ChangeMode(bool shuffle){
        var s=visibleSession;
        if(s==null)return;
        try{
            var info=s.GetPlaybackInfo();
            var mode=info.AutoRepeatMode.GetValueOrDefault();
            var next=mode==Windows.Media.MediaPlaybackAutoRepeatMode.None?Windows.Media.MediaPlaybackAutoRepeatMode.List:
                mode==Windows.Media.MediaPlaybackAutoRepeatMode.List?Windows.Media.MediaPlaybackAutoRepeatMode.Track:Windows.Media.MediaPlaybackAutoRepeatMode.None;
            bool ok=shuffle?await Read(s.TryChangeShuffleActiveAsync(info.IsShuffleActive!=true)):await Read(s.TryChangeAutoRepeatModeAsync(next));
            if(!ok)Message(L("Плеер отклонил команду|Қолдау жоқ|Unsupported"));
            UpdateMedia();
        }catch(Exception){Message(L("Режим недоступен|Қолдау жоқ|Unavailable"));}
    }
    void SetupMusicPlus(){
        Find<Button>("Favorite").Click+=delegate{
            var button=Find<Button>("Favorite");
            if(SongName()==""){button.ContextMenu.IsOpen=true;return;}
            ChangeFavorite(SongName());
        };
        Find<Button>("Lyrics").Click+=delegate{LoadLyrics();};
        Find<Button>("Shuffle").Click+=delegate{ChangeMode(true);};
        Find<Button>("RepeatMode").Click+=delegate{ChangeMode(false);};
        Find<FrameworkElement>("FullArt").IsVisibleChanged+=delegate{UpdateVinyl();};
    }
}
