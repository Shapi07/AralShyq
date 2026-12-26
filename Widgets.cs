using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using System.Web.Script.Serialization;
using System.Globalization;
using Forms=System.Windows.Forms;

partial class Dock {
    bool Eco {get{return onBattery && Opt("eco",2)>0;}}
    bool Night(){return DateTime.Now.Hour>=20 || DateTime.Now.Hour<7;}
    bool night;
    string weather,downloads;
    bool requesting;
    DateTime weatherDue;
    readonly List<string> shelf=new List<string>();
    FileSystemWatcher files;
    string downloadFolder;
    volatile bool dirty;
    static readonly HttpClient http=new HttpClient{Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=1048576};
    static string WeatherText(string json,string name){
        var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
        var now=(Dictionary<string,object>)root["current"];
        int code=Convert.ToInt32(now["weather_code"]);
        return (code==0?"☀":code<=3?"☁":code<50?"≋":code>=71 && code<=77?"❄":"☂")+"  "+name+"   "+Math.Round(Convert.ToDouble(now["temperature_2m"]))+" °C";
    }
    async void Weather(){
        var city=ReadPref("city");
        if(testing || requesting || Opt("weather",2)==0 || city=="" || DateTime.UtcNow<weatherDue)return;
        requesting=true;
        weatherDue=DateTime.UtcNow.AddMinutes(Eco?60:30);
        try{
            string json=await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=1&language="+L("ru|kk|en")+"&name="+Uri.EscapeDataString(city));
            var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
            var place=(Dictionary<string,object>)((System.Collections.IList)root["results"])[0];
            if(city!=ReadPref("city") || Opt("weather",2)==0)return;
            var url=string.Format(CultureInfo.InvariantCulture,"https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code",place["latitude"],place["longitude"]);
            var data=await http.GetStringAsync(url);
            if(city==ReadPref("city") && Opt("weather",2)>0)weather=WeatherText(data,place["name"]+", "+place["country_code"]);
        }catch(Exception){
            if(city!=ReadPref("city") || Opt("weather",2)==0)return;
            weather=L("Нет погоды · повторить|Қайталау|Weather unavailable · retry");
            weatherDue=DateTime.UtcNow.AddMinutes(10);
        }finally{requesting=false;DrawWidgets();}
    }
    [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(ref Guid folder,uint flags,IntPtr token,out IntPtr path);
    static string DownloadsFolder(){
        var folder=new Guid("374DE290-123F-4565-9164-39C4925E467B");
        IntPtr ptr;
        if(SHGetKnownFolderPath(ref folder,0,IntPtr.Zero,out ptr)!=0)return null;
        try{return Marshal.PtrToStringUni(ptr);}finally{Marshal.FreeCoTaskMem(ptr);}
    }
    static bool PartialFile(string path){
        var ext=Path.GetExtension(path).ToLowerInvariant();
        return ext==".crdownload" || ext==".part" || ext==".download" || ext==".opdownload";
    }
    void WatchDownloads(string testFolder=null){
        if(files!=null){files.Dispose();files=null;}
        if(Opt("downloads",2)==0 || (testing && testFolder==null))return;
        downloadFolder=testFolder??DownloadsFolder();
        try{
            if(!Directory.Exists(downloadFolder))throw new DirectoryNotFoundException();
            files=new FileSystemWatcher(downloadFolder){NotifyFilter=NotifyFilters.FileName|NotifyFilters.Size};
            FileSystemEventHandler change=(s,e)=>{if(PartialFile(e.Name))dirty=true;};
            files.Created+=change;files.Changed+=change;files.Deleted+=change;
            files.Renamed+=(s,e)=>{if(PartialFile(e.OldName)||PartialFile(e.Name))dirty=true;};
            files.Error+=(s,e)=>dirty=true;
            files.EnableRaisingEvents=true;
            dirty=true;
        }catch(Exception){downloads=L("Папка недоступна|Қалта қолжетімсіз|Folder unavailable");}
    }
    bool counting;
    async void CountDownloads(){
        if(counting || !dirty || files==null)return;
        counting=true;dirty=false;
        var folder=downloadFolder;
        var previous=downloads;
        try{
            var result=await System.Threading.Tasks.Task.Run(()=>{
                long bytes=0;int count=0;
                foreach(string path in Directory.EnumerateFiles(folder)){
                    if(!PartialFile(path))continue;
                    try{bytes+=new FileInfo(path).Length;count++;}catch(IOException){}
                }
                return Tuple.Create(bytes,count);
            });
            downloads=result.Item2==0?L("Загрузки · нет активных|Жүктеулер жоқ|No active downloads"):
                L("Загрузки|Жүктеулер|Downloads")+"  "+result.Item2+"   ·   "+(result.Item1/1048576d).ToString("0.0")+" MiB";
        }catch(Exception){downloads=L("Папка недоступна|Қалта қолжетімсіз|Folder unavailable");}
        finally{counting=false;if(previous!=downloads)DrawWidgets();}
    }
    Button Widget(string text,Action click){
        var b=new Button{Content=new TextBlock{Text=text,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=293},
            Background=new SolidColorBrush(RGB(0x183235)),Foreground=Brushes.Aquamarine,Height=36};
        b.Click+=delegate{click();};return b;
    }
    void DrawWidgets(){
        var rows=Find<StackPanel>("WidgetRows");
        rows.Children.Clear();
        if(Opt("weather",2)==1){
            var b=Widget(weather??(ReadPref("city")==""?L("Указать город|Қаланы енгізу|Set city"):"Open-Meteo …"),delegate{
                if(ReadPref("city")==""){section=5;OpenSettings();PaintSettings();}
                else{weatherDue=DateTime.MinValue;Weather();}
            });
            b.ToolTip="Open-Meteo · "+L("Обновить|Жаңарту|Refresh");rows.Children.Add(b);
        }
        if(Opt("downloads",2)==1)rows.Children.Add(Widget("↓   "+(downloads??"…"),delegate{
            if(Directory.Exists(downloadFolder))Process.Start(downloadFolder);
        }));
        if(Opt("shelf",2)>0)rows.Children.Add(Widget(L("Файлы · перетащите на остров|Файлдарды аралға сүйреңіз|Drop files on the island")+"  "+shelf.Count+"/6",delegate{Message(L("Потяните файл мышью · ПКМ убрать|Оң жақ батырма — өшіру|Drag out · right-click to remove"));}));
        var trayRow=Find<StackPanel>("Shelf");trayRow.Children.Clear();
        foreach(var entry in shelf){
            string file=entry;
            var item=Widget(Path.GetFileName(file),delegate{});
            item.PreviewMouseMove+=(s,e)=>{
                if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed && File.Exists(file)){
                    var data=new DataObject(DataFormats.FileDrop,new[]{file});
                    DragDrop.DoDragDrop(item,data,DragDropEffects.Copy);
                }
            };
            item.MouseRightButtonUp+=delegate{shelf.Remove(file);DrawWidgets();};
            trayRow.Children.Add(item);
        }
        var month=Find<ContentControl>("Month");
        bool enabled=Opt("calendar",2)>0;
        if(enabled && month.Content==null)month.Content=new System.Windows.Controls.Calendar{Background=Brushes.White,Foreground=Brushes.Black};
        if(!enabled)month.Content=null;
        month.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
    }
    bool AddShelf(string[] paths){
        bool accepted=false;
        foreach(var file in paths){
            if(!File.Exists(file) || Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase))continue;
            accepted=true;
            if(shelf.Count<6 && !shelf.Contains(file))shelf.Add(file);
        }
        if(accepted){DrawWidgets();OpenFromTray(false);}
        return accepted;
    }
    void WidgetSettings(){
        Switch("weather","Погода|Ауа райы|Weather",false);
        if(Opt("weather",2)>0){
            var row=Card("Город|Қала|City",L("Название города и координаты отправляются в Open-Meteo|Қала атауы мен координаттары Open-Meteo сервисіне жіберіледі|City name and coordinates are sent to Open-Meteo"));
            var input=new TextBox{Text=ReadPref("city"),Width=174,Padding=new Thickness(8),MaxLength=90,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
            row.Children.Add(input);
            row.Children.Add(Chip("Применить|Қолдану|Apply",true,delegate{
                prefs["city"]=input.Text.Trim().Replace("\n","").Replace("\r","");
                SavePrefs();weather=null;weatherDue=DateTime.MinValue;Weather();DrawWidgets();
            }));
            row.Children.Add(Chip("Open-Meteo ↗",false,delegate{Process.Start("https://open-meteo.com/");}));
        }
        Switch("downloads","Загрузки браузера|Жүктеулер|Browser downloads",false);
        Switch("calendar","Календарь|Күнтізбе|Calendar",false);
        Switch("shelf","Полка для файлов|Файл сөресі|File shelf",false);
        Switch("eco","Экономия на батарее|Қуатты үнемдеу|Battery saver",false);
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    void SystemSettings(){
        if(testing)return;
        var row=Card("Запуск с Windows|Windows-пен іске қосу|Start with Windows");
        string path="\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\"";
        string current=Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"AralShyq","") as string;
        bool active=path==current;
        row.Children.Add(Chip(active?"Отключить|Өшіру|Disable":"Включить|Қосу|Enable",active,delegate{
            try{
                using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
                    if(active)key.DeleteValue("AralShyq",false);else key.SetValue("AralShyq",path);
                }
                PaintSettings();
            }catch(Exception ex){MessageBox.Show(ex.Message,"AralShyq");}
        }));
        Switch("checkUpdates","Проверять GitHub раз в день|Күн сайын GitHub тексеру|Check GitHub daily",false);
        var updates=Card("GitHub Releases");
        updates.Children.Add(Chip("Проверить|Тексеру|Check",false,delegate{CheckUpdates(true);}));
        updates.Children.Add(Link("Скачать ↗|Жүктеу ↗|Download ↗","/releases/latest"));
    }
    bool checking;
    async void CheckUpdates(bool manual){
        if(testing || checking)return;
        checking=true;
        try{
            var json=await http.GetStringAsync("https://api.github.com/repos/Shapi07/AralShyq/releases/latest");
            string tag=(string)new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json)["tag_name"];
            bool newer=new Version(tag.TrimStart('v'))>new Version(1,2,2);
            if(manual)MessageBox.Show(newer?L("Доступно обновление |Жаңарту бар |Update available ")+tag:L("Установлена актуальная версия|Соңғы нұсқа орнатылған|Up to date"),"AralShyq");
            else if(newer)tray.ShowBalloonTip(4500,"AralShyq "+tag,L("Обновление в GitHub Releases|GitHub Releases жаңартуы|New release on GitHub"),Forms.ToolTipIcon.Info);
        }catch(Exception){if(manual)MessageBox.Show("GitHub · "+L("Нет соединения|Байланыс жоқ|Offline"));}
        finally{checking=false;}
    }
    DateTime updateDue;
    void WidgetTick(){
        if(ticks%2==0 && dirty && Find<StackPanel>("ToolsPane").IsVisible)CountDownloads();
        if(ticks%10!=0)return;
        if(Opt("theme",4)==3 && night!=Night()){night=Night();if(settings!=null)PaintSettings();}
        if(Opt("weather",2)>0 && DateTime.UtcNow>=weatherDue)Weather();
        if(Opt("checkUpdates",2)>0 && DateTime.UtcNow>=updateDue){
            updateDue=DateTime.UtcNow.AddDays(1);CheckUpdates(false);
        }
    }
    void ApplyWidgets(string key){
        if(key=="" || key=="downloads")WatchDownloads();
        if(key=="weather"){weatherDue=DateTime.MinValue;if(Opt("weather",2)==0)weather=null;}
        if(key=="eco")SpectrumRate(onBattery);
        if(Opt("shelf",2)==0)shelf.Clear();
        DrawWidgets();
        Find<Button>("Lyrics").Content=L("Текст|Мәтін|Lyrics");
        Find<Button>("Lyrics").ToolTip=L("Найти в LRCLIB по названию и исполнителю · ПКМ — открыть LRC|LRCLIB іздеу · оң жақ батырма — LRC|Search LRCLIB by title and artist · right-click for LRC");
        Find<Button>("LyricEarlier").ToolTip=L("Текст раньше на 0,5 с|0,5 с ертерек|Lyrics 0.5 s earlier");
        Find<Button>("LyricLater").ToolTip=L("Текст позже на 0,5 с|0,5 с кейін|Lyrics 0.5 s later");
        Find<Button>("LyricReset").ToolTip=L("Сбросить сдвиг текста|Ығысуды қалпына келтіру|Reset lyric timing");
        Find<Button>("LyricFile").ToolTip=L("Открыть файл LRC|LRC файлын ашу|Open LRC file");
        Find<Button>("LyricRetry").ToolTip=L("Искать заново|Қайта іздеу|Search again");
        Find<UniformGrid>("MusicPlus").Visibility=Opt("musicPlus",2)>0?Visibility.Visible:Visibility.Collapsed;
        if(key=="" || key=="musicPlus" || key=="autoLyrics"){
            SongChanged();
            if(Opt("musicPlus",2)>0){
                bool automatic=Opt("autoLyrics",2)>0;
                Find<Grid>("LyricPane").Visibility=automatic?Visibility.Visible:Visibility.Collapsed;
                Find<Button>("Lyrics").Foreground=automatic?Brushes.Aquamarine:Brushes.White;
            }
        }
        UpdateVinyl();
        if(key=="previews" && launcher!=null)CreateLauncher();
    }
    void SetupWidgets(){
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        if(!testing && http.DefaultRequestHeaders.UserAgent.Count==0)http.DefaultRequestHeaders.UserAgent.ParseAdd("AralShyq/1.2.2");
        night=Night();SetupMusicPlus();
        win.Closed+=delegate{if(files!=null)files.Dispose();};
    }
    void Neighbors(StackPanel row,Button owner,double factor){
        if(Opt("neighbors",2)==0)return;
        int pos=row.Children.IndexOf(owner);
        foreach(int index in new[]{pos-1,pos+1}){
            if(index<0 || index>=row.Children.Count)continue;
            var b=row.Children[index] as Button;
            if(b!=null && b.Tag is Action<double>)((Action<double>)b.Tag)(factor);
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Thumbnail {
        public int flags;
        public Bounds dest,source;
        public byte opacity;
        public int visible,client;
    }
    [DllImport("dwmapi.dll")]static extern int DwmRegisterThumbnail(IntPtr window,IntPtr source,out IntPtr thumb);
    [DllImport("dwmapi.dll")]static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref Thumbnail props);
    [DllImport("dwmapi.dll")]static extern int DwmUnregisterThumbnail(IntPtr thumb);
    void AttachPreview(Button button,string key){
        if(Opt("previews",2)==0 || testing)return;
        var area=new Border{Width=235,Height=133,Background=Brushes.Black};
        var tip=new ToolTip{Background=Brushes.Black,Foreground=Brushes.White,Content=area};
        button.ToolTip=tip;
        IntPtr handle=IntPtr.Zero;
        tip.Opened+=delegate{
            var app=runningApps.Find(a=>ignoreCase.Equals(a.key,key));
            var target=PresentationSource.FromVisual(area) as HwndSource;
            if(target==null || app==null || app.windows.Count==0)return;
            var source=app.windows[0];
            area.Child=new TextBlock{Text=WindowLabel(source),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
            if(DwmRegisterThumbnail(target.Handle,source,out handle)!=0)return;
            var scale=target.CompositionTarget.TransformToDevice;
            var p=scale.Transform(area.TranslatePoint(new Point(),target.RootVisual as UIElement));
            var rect=new Bounds{left=(int)p.X,top=(int)p.Y,right=(int)(p.X+235*scale.M11),bottom=(int)(p.Y+133*scale.M22)};
            var props=new Thumbnail{flags=1|8,dest=rect,visible=1};
            DwmUpdateThumbnailProperties(handle,ref props);
        };
        tip.Closed+=delegate{if(handle!=IntPtr.Zero)DwmUnregisterThumbnail(handle);handle=IntPtr.Zero;};
    }
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
    [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr h,ref Bounds margins);
    void Frost(){
        if(testing || settings==null)return;
        var source=PresentationSource.FromVisual(settings) as HwndSource;
        if(source==null)return;
        bool enabled=Opt("frost",2)>0;
        int backdrop=enabled?3:1;
        if(DwmSetWindowAttribute(source.Handle,38,ref backdrop,4)!=0)return;
        var margins=new Bounds{left=enabled?-1:0};
        if(DwmExtendFrameIntoClientArea(source.Handle,ref margins)!=0 || !enabled)return;
        source.CompositionTarget.BackgroundColor=Colors.Transparent;
        var wash=settings.Background.Clone();
        wash.Opacity=.65;
        ((DockPanel)settings.Content).Background=wash;
        settings.Background=Brushes.Transparent;
    }
    void CheckV12(Action<int> pump){
        var lines=ReadVerses(new[]{"[00:01.20][00:03.10]A","[00:02]B"});
        if(lines.Count!=3 || lines[2]!="B" || !PartialFile("a.crdownload") || PartialFile("file.pdf"))throw new Exception("LRC / download");
        if(!WeatherText("{\"current\":{\"temperature_2m\":6,\"weather_code\":0}}","City").Contains("6 °C"))throw new Exception("Weather");
        prefs["musicPlus"]=prefs["calendar"]=prefs["vinyl"]=prefs["downloads"]=prefs["weather"]="1";
        ApplyWidgets("musicPlus");
        string dir=Path.Combine(Path.GetTempPath(),"AralCheck-"+Guid.NewGuid().ToString("N"));
        string sample=Path.Combine(dir,"file.part");
        Directory.CreateDirectory(dir);
        try{
            WatchDownloads(dir);
            dirty=false;
            File.WriteAllBytes(sample,new byte[4096]);
            for(int i=0;i<30 && !dirty;i++)pump(50);
            if(!dirty)throw new Exception("Download not detected");
            CountDownloads();
            for(int i=0;i<30 && counting;i++)pump(50);
            if(downloads==null || !downloads.Contains("MiB"))throw new Exception("Download size");
            File.Delete(sample);
            for(int i=0;i<30 && !dirty;i++)pump(50);
            if(!dirty)throw new Exception("End of download missed");
            CountDownloads();
            for(int i=0;i<30 && counting;i++)pump(50);
            if(downloads.Contains("MiB"))throw new Exception("Stale download");
            Console.WriteLine("Temporary download start, size and end OK");
        }finally{
            if(files!=null){files.Dispose();files=null;}
            File.Delete(sample);Directory.Delete(dir);
        }
        if(Find<UniformGrid>("MusicPlus").Visibility!=Visibility.Visible)throw new Exception("Music tools");
        ChangeFavorite("Demo");if(!Favorites().Contains("Demo"))throw new Exception("Favorites");
        ChangeFavorite("Demo");
        if(!Expanded)TogglePanel();
        ShowSection(true);
        Present(true,"Арал","AralShyq",SampleArt(0x20888A,0x102433));
        win.UpdateLayout();
        if(win.FindName("LyricPane")==null)throw new Exception("Missing synchronized lyrics panel");
        if(!Find<System.Windows.Shapes.Ellipse>("Vinyl").IsVisible)throw new Exception("Vinyl hidden");
        pump(550);Preview("preview-vinyl.png");
        CheckLyrics(pump);
        Present(false,"Арал","AralShyq",displayed,paused:true);
        if(rotating)throw new Exception("Paused vinyl");
        ShowSection(false);win.UpdateLayout();
        weather=WeatherText("{\"current\":{\"temperature_2m\":18,\"weather_code\":0}}","Алматы, KZ");
        downloads="Загрузки  2   ·   18,4 MiB";DrawWidgets();pump(550);Preview("preview-widgets.png");
        weather=downloads=null;
        if(!Find<ContentControl>("Month").IsVisible || Find<ContentControl>("Month").Content==null)throw new Exception("Calendar");
        ShowSection(true);
        prefs.Clear();ApplyWidgets("");
        if(Find<ContentControl>("Month").Content!=null)throw new Exception("Calendar retained");
        Console.WriteLine("LRC, favorites, weather parser and download filters OK");
    }
}
