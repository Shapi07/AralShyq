using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Automation;
using Forms=System.Windows.Forms;

partial class Dock {
    readonly Dictionary<string,string> prefs=new Dictionary<string,string>();
    string prefFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AralShyq","settings.ini");
    string ReadPref(string key){
        string value;
        return prefs.TryGetValue(key,out value)?value:"";
    }
    int Opt(string key,int count){
        int n;
        return int.TryParse(ReadPref(key),out n) && n>=0 && n<count?n:0;
    }
    void LoadPrefs(){
        prefs.Clear();
        if(!File.Exists(prefFile)) return;
        try{
            foreach(string line in File.ReadAllLines(prefFile)){
                int i=line.IndexOf('=');
                if(i>0) prefs[line.Substring(0,i)]=line.Substring(i+1);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void SavePrefs(){
        if(testing && !checkingPrefs) return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(prefFile));
            var lines=new List<string>();
            foreach(var pair in prefs) lines.Add(pair.Key+"="+pair.Value);
            string tmp=prefFile+".tmp";
            File.WriteAllLines(tmp,lines);
            if(File.Exists(prefFile)) File.Replace(tmp,prefFile,null);
            else File.Move(tmp,prefFile);
        }catch(Exception ex){
            MessageBox.Show("AralShyq · "+ex.Message);
        }
    }
    void SaveLocation(){
        prefs["monitor"]=monitor??"";
        prefs["edge"]=edge=="West"?"1":edge=="East"?"2":"0";
        prefs["x"]=centerX.HasValue?Math.Round(centerX.Value).ToString():"";
        prefs["y"]=top.HasValue?Math.Round(top.Value).ToString():"";
        SavePrefs();
    }
    double Zoom {get{return new[]{1,.9,1.1,1.2}[Opt("zoom",4)];}}
    double Motion {get{return new[]{1,.72,1.35,0}[Opt("motion",4)];}}
    string L(string s){
        string[] parts=s.Split('|');
        return parts.Length==3?parts[Opt("lang",3)]:s;
    }
    void ApplyPrefs(string key){
        bool init=key=="";
        if(init || key=="edge" || key=="monitor" || key=="notch"){
            monitor=ReadPref("monitor");
            Find<CheckBox>("Notch").IsChecked=Opt("notch",2)==0;
            HandleAction(new[]{"North","West","East"}[Opt("edge",3)]);
            int x,y;
            if(init && int.TryParse(ReadPref("x"),out x) && int.TryParse(ReadPref("y"),out y)){
                centerX=x;top=y;
            }else if(!init){prefs.Remove("x");prefs.Remove("y");}
            Center();
        }
        Find<CheckBox>("Hover").IsChecked=Opt("hover",2)==0;
        Find<CheckBox>("Shake").IsChecked=Opt("shake",2)>0;
        Find<CheckBox>("History").IsChecked=Opt("history",2)>0;
        win.Topmost=Opt("top",2)==0;
        win.ShowInTaskbar=Opt("task",2)>0;
        if(init || key=="zoom"){
            Find<Grid>("Stage").LayoutTransform=new ScaleTransform(Zoom,Zoom);
            Find<ScrollViewer>("Viewport").MaxHeight=Math.Max(150,WorkArea().Height/Zoom-65);
        }
        if(init || key=="font" || key=="scroll"){
            int size=new[]{17,15,19}[Opt("font",3)];
            foreach(string n in new[]{"Track","FullRepeat"}) Find<TextBlock>(n).FontSize=size;
            Find<TextBlock>("Clock").FontSize=size-1;
            ScrollTitle();ScrollTitle(false);
        }
        if(init || key=="tab") ShowSection(Opt("tab",2)==0);
        Find<Grid>("Shortcuts").Visibility=Opt("apps",2)==0?Visibility.Visible:Visibility.Collapsed;
        Find<TextBlock>("Power").Visibility=Opt("battery",2)==0?Visibility.Visible:Visibility.Collapsed;
        UpdateDesktop(key);
        ApplyFeatures();
        ApplyWidgets(key);
        AnimatePulse(playingNow);
        Theme(hasTrack || Expanded?swatch:null,true);
        Find<Button>("MusicTab").Content=L("Музыка|Музыка|Music");
        Find<Button>("ToolsTab").Content=L("Инструменты|Құралдар|Tools");
        Find<Button>("Quit").Content=L("Выход|Шығу|Exit");
        Find<Button>("TimerTab").Content=L("Таймер|Таймер|Timer");
        Find<Button>("WatchTab").Content=L("Секундомер|Секундомер|Stopwatch");
        Find<CheckBox>("History").Content=L("История буфера|Буфер тарихы|Clipboard history");
        var menu=tray.ContextMenuStrip.Items;
        menu[0].Text=Find<Button>("MusicTab").Content.ToString();
        menu[1].Text=Find<Button>("ToolsTab").Content.ToString();
        menu[2].Text=L("Настройки|Баптаулар|Settings");
        menu[5].Text=Find<Button>("Quit").Content.ToString();
    }
    Window settings;
    StackPanel page;
    Brush inkBrush,muted,paper,selected,highlight;
    int section=3;
    string[] sections={
        "Положение|Орналасу|Position & docking","Мониторы|Экрандар|Displays",
        "Взаимодействие|Әрекеттесу|Interaction","Оформление|Безендіру|Appearance",
        "Вкладки острова|Арал қойындылары|Island tabs","Виджеты и приложения|Виджеттер мен қолданбалар|Widgets & apps",
        "Буфер обмена|Алмасу буфері|Clipboard","Панель задач|Тапсырмалар тақтасы|Taskbar",
        "Текст и размер|Мәтін және өлшем|Text & size","Язык|Тіл|Language",
        "О приложении|Қолданба туралы|About","Поддержка|Қолдау|Support"};
    void OpenSettings(){
        if(settings!=null){
            if(settings.WindowState==WindowState.Minimized)settings.WindowState=WindowState.Normal;
            settings.Activate();return;
        }
        settings=new Window{UseLayoutRounding=true,SnapsToDevicePixels=true,Title="AralShyq",Icon=win.Icon,Width=930,Height=710,MinWidth=660,MinHeight=430,
            MaxHeight=SystemParameters.WorkArea.Height,MaxWidth=SystemParameters.WorkArea.Width,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Segoe UI"),FontSize=14};
        settings.Closed+=delegate{settings=null;page=null;contentScroll=null;sectionSearch=null;sidebar=null;};
        settings.PreviewKeyDown+=(s,e)=>e.Handled=SettingsKey(e.Key,Keyboard.Modifiers);
        PaintSettings();
        if(testing) settings.Opacity=0;
        else if(Expanded && temporary) TogglePanel();
        settings.Show();
        Frost();
    }
    TextBlock Label(string s,double size,Brush color){
        return new TextBlock{Text=L(s),Foreground=color,FontSize=size,FontWeight=size>=15?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    }
    static readonly ControlTemplate pill=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
        <Border Name='bg' CornerRadius='11' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
        <ContentPresenter VerticalAlignment='Center'/></Border>
        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='Opacity' Value='0.72'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='bg' Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    Button Chip(string text,bool active,Action click){
        var b=new Button{Content=L(text),Foreground=active?highlight:inkBrush,Background=active?selected:settings.Background,
            Template=pill,Padding=new Thickness(14,8,14,8),Margin=new Thickness(0,4,6,2),Cursor=System.Windows.Input.Cursors.Hand,
            FontWeight=active?FontWeights.SemiBold:FontWeights.Normal};
        b.Click+=delegate{click();};
        return b;
    }
    ScrollViewer contentScroll,sidebar;
    TextBox sectionSearch;
    bool SettingsKey(Key key,ModifierKeys modifiers){
        if(key==Key.F && modifiers==ModifierKeys.Control){
            sectionSearch.Focus();sectionSearch.SelectAll();return true;
        }
        if(modifiers!=ModifierKeys.None)return false;
        if(key==Key.Escape){
            if(sectionSearch.Text.Length>0){sectionSearch.Clear();sectionSearch.Focus();}
            else settings.Close();
            return true;
        }
        if(key!=Key.Enter || !sectionSearch.IsKeyboardFocused)return false;
        int match=Array.FindIndex(sections,item=>MatchesSection(item));
        if(match>=0)Navigate(match);
        return true;
    }
    bool MatchesSection(string item){
        return L(item).IndexOf(sectionSearch.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0;
    }
    void Navigate(int index){
        section=index;
        sectionSearch.Clear();
        PaintSettings(true);
        var nav=(StackPanel)sidebar.Content;
        var target=(Button)nav.Children[index+2];
        target.Focus();target.BringIntoView();
    }
    void PaintSettings(bool animate=false){
        double navOffset=sidebar==null?0:sidebar.VerticalOffset;
        double offset=animate || contentScroll==null?0:contentScroll.VerticalOffset;
        int theme=Opt("theme",4);
        bool dark=(theme==3 && Night()) || theme==1 || (theme==0 && object.Equals(Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0));
        Func<int,int,Brush> color=(a,b)=>new SolidColorBrush(RGB(dark?a:b));
        settings.Background=color(0x101618,0xF1F5F5);
        paper=color(0x1B2427,0xFFFFFF);inkBrush=color(0xF0F6F6,0x17262B);
        muted=color(0xAEC1C4,0x53666E);selected=color(0x214C48,0xD2F6EB);highlight=color(0x8AF3D5,0x00634F);
        var root=new DockPanel{Background=settings.Background};
        var nav=new StackPanel{Margin=new Thickness(15,24,9,12)};
        var brand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(10,0,0,20)};
        brand.Children.Add(new Image{Source=win.Icon,Width=36,Height=36,Margin=new Thickness(0,0,11,0)});
        brand.Children.Add(Label("AralShyq",21,inkBrush));nav.Children.Add(brand);
        var search=sectionSearch=new TextBox{Background=Brushes.Transparent,Foreground=inkBrush,CaretBrush=inkBrush,BorderThickness=new Thickness(0),Padding=new Thickness(10,6,10,6),
            ToolTip=L("Поиск разделов|Бөлімдерді іздеу|Search sections")};
        AutomationProperties.SetName(search,search.ToolTip.ToString());
        var hint=Label("Поиск   ·   Ctrl+F|Іздеу   ·   Ctrl+F|Search   ·   Ctrl+F",14,muted);
        hint.Margin=new Thickness(10,0,0,0);hint.IsHitTestVisible=false;
        var box=new Grid{Margin=new Thickness(0,0,6,10)};
        box.Children.Add(search);box.Children.Add(hint);
        var searchFrame=new Border{Child=box,CornerRadius=new CornerRadius(10),Background=settings.Background,
            BorderThickness=new Thickness(1),BorderBrush=Brushes.Transparent,Margin=box.Margin};
        box.Margin=new Thickness(0);
        search.GotKeyboardFocus+=delegate{searchFrame.BorderBrush=highlight;};
        search.LostKeyboardFocus+=delegate{searchFrame.BorderBrush=Brushes.Transparent;};
        nav.Children.Add(searchFrame);
        var side=sidebar=new ScrollViewer{Focusable=false,Content=nav,Width=255,Background=paper,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        root.Children.Add(side);
        string icons="\uE81E\uE7F4\uE962\uE790\uE8A9\uE71D\uE77F\uE7F8\uE8D2\uE774\uE946\uE897";
        for(int i=0;i<sections.Length;i++){
            int index=i;
            var b=Chip("",i==section,delegate{Navigate(index);});
            AutomationProperties.SetName(b,L(sections[i]));
            if(i!=section)b.Background=paper;
            var row=new DockPanel();
            var icon=Label(icons[i].ToString(),16,highlight);
            icon.FontFamily=new FontFamily("Segoe MDL2 Assets");icon.Margin=new Thickness(0,0,12,0);
            row.Children.Add(icon); row.Children.Add(Label(sections[i],14,i==section?highlight:inkBrush));
            b.Content=row;nav.Children.Add(b);
        }
        var empty=Label("Раздел не найден|Бөлім табылмады|No matching section",14,muted);
        empty.Margin=new Thickness(10,8,0,0);empty.Visibility=Visibility.Collapsed;
        nav.Children.Add(empty);
        search.TextChanged+=delegate{
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            bool found=false;
            for(int i=0;i<sections.Length;i++){
                bool match=MatchesSection(sections[i]);
                nav.Children[i+2].Visibility=match?Visibility.Visible:Visibility.Collapsed;
                found|=match;
            }
            empty.Visibility=found?Visibility.Collapsed:Visibility.Visible;
            side.ScrollToTop();
        };
        side.ScrollToVerticalOffset(navOffset);
        page=new StackPanel{Margin=new Thickness(26,18,26,16)};
        page.Children.Add(Label(sections[section],28,inkBrush));
        var sub=Label("Изменения сохраняются автоматически|Өзгерістер автоматты түрде сақталады|Changes save automatically",14,muted);
        sub.Margin=new Thickness(0,5,0,12);page.Children.Add(sub);
        selectedChoice=null;
        BuildPage();
        contentScroll=new ScrollViewer{Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        root.Children.Add(contentScroll);settings.Content=root;
        Frost();
        contentScroll.ScrollToVerticalOffset(offset);
        if(animate && Motion>0 && SystemParameters.ClientAreaAnimation){
            var t=TimeSpan.FromMilliseconds(200*Motion);
            page.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.45,1,t));
            var move=new TranslateTransform();page.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(9,0,t){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        }
    }
    WrapPanel Card(string title,string description=""){
        var group=new StackPanel();
        group.Children.Add(Label(title,16,inkBrush));
        if(description!="")group.Children.Add(Label(description,14,muted));
        var row=new WrapPanel{Margin=new Thickness(0,6,0,0)};
        group.Children.Add(row);
        page.Children.Add(new Border{Background=paper,CornerRadius=new CornerRadius(17),Padding=new Thickness(18,12,16,10),Margin=new Thickness(0,10,0,0),Child=group});
        return row;
    }
    string focusChoice;
    Button selectedChoice;
    void Choice(string key,string title,params string[] choices){
        var row=Card(title);
        int value=Opt(key,choices.Length);
        for(int i=0;i<choices.Length;i++){
            int n=i;
            bool active=key=="monitor"?ReadPref(key)==choices[i] || (ReadPref(key)=="" && choices[i]==Forms.Screen.PrimaryScreen.DeviceName):value==i;
            var option=Chip((active?"✓  ":"")+L(choices[i]),active,delegate{
                prefs[key]=key=="monitor"?choices[n]:n.ToString();
                bool restore=row.IsKeyboardFocusWithin;
                focusChoice=restore?key:null;
                ApplyPrefs(key);SavePrefs();PaintSettings();
                if(restore && selectedChoice!=null)selectedChoice.Focus();
                focusChoice=null;selectedChoice=null;
            });
            AutomationProperties.SetName(option,L(title)+" · "+option.Content);
            if(active && focusChoice==key)selectedChoice=option;
            int[] palette=key=="surface"?new[]{0x121619,0x80C8D9,0x9BA7B8,0xDE7594,0xAC94EE,0xFFA670,0xFFB2CE,0x66DFE4}:
                key=="base"?new[]{0x33373F,0,0x182858,0x145346}:
                key=="accent"?new[]{0,0x36CAA0,0x54BAFF,0xE4AE36,0xBE93FF}:null;
            if(palette!=null && !(key=="accent" && i==0)){
                var line=new StackPanel{Orientation=Orientation.Horizontal};
                line.Children.Add(new Border{Width=12,Height=12,CornerRadius=new CornerRadius(6),Background=new SolidColorBrush(RGB(palette[i])),Margin=new Thickness(0,0,7,0)});
                line.Children.Add(Label(option.Content.ToString(),14,option.Foreground));
                option.Content=line;
            }
            row.Children.Add(option);
        }
    }
    static readonly ControlTemplate switchTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='CheckBox'>
        <Border Background='Transparent' Padding='18,11'>
          <DockPanel>
            <Border DockPanel.Dock='Right' Name='track' CornerRadius='12' Width='44' Height='24' Margin='16,0,0,0' Background='#66777B'>
              <Ellipse Name='thumb' Width='18' Height='18' Margin='3' HorizontalAlignment='Left' Fill='White'/>
            </Border>
            <ContentPresenter VerticalAlignment='Center'/>
          </DockPanel>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='track' Property='Background' Value='#007F70'/>
            <Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
          </Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='track' Property='Opacity' Value='0.84'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='thumb' Property='Width' Value='21'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>");
    void Switch(string key,string title,bool on){
        var toggle=new CheckBox{Content=Label(title,15,inkBrush),Template=switchTemplate,
            IsChecked=Opt(key,2)==0?on:!on,Cursor=Cursors.Hand};
        AutomationProperties.SetName(toggle,L(title));
        toggle.Click+=delegate{
            bool enabled=toggle.IsChecked==true;
            prefs[key]=enabled==on?"0":"1";
            ApplyPrefs(key);SavePrefs();
            if(key=="weather" || key=="frost"){
                int index=page.Children.IndexOf((Border)toggle.Parent);
                PaintSettings();
                ((CheckBox)((Border)page.Children[index]).Child).Focus();
            }else if(Motion>0 && SystemParameters.ClientAreaAnimation){
                var thumb=(FrameworkElement)switchTemplate.FindName("thumb",toggle);
                thumb.RenderTransform=new TranslateTransform();
                thumb.RenderTransform.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(enabled?-20:20,0,TimeSpan.FromMilliseconds(145*Motion)){
                        FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            }
        };
        page.Children.Add(new Border{Background=paper,CornerRadius=new CornerRadius(15),Margin=new Thickness(0,10,0,0),Child=toggle});
    }
    void BuildPage(){
        switch(section){
        case 0:
            Choice("edge","Привязка|Орны|Dock","Сверху|Жоғары|Top","Слева|Сол жақ|Left","Справа|Оң жақ|Right");
            Switch("notch","Вырез MacBook сверху|Жоғарғы MacBook ойығы|MacBook notch at top",true);
            Card("Shift + 🖱","Перетащите остров для точного размещения|Аралды қажетті орынға сүйреңіз|Drag the island to position it freely");
            break;
        case 1:
            Choice("monitor","Экран острова|Арал экраны|Island display",Array.ConvertAll(Forms.Screen.AllScreens,s=>s.DeviceName));
            Switch("top","Поверх окон|Терезелер үстінде|Always on top",true);break;
        case 2:
            Switch("hover","Раскрывать при наведении|Меңзегенде ашу|Expand on hover",true);
            Switch("smartHide","Скрывать остров и Dock в полноэкранном режиме|Толық экранда арал мен Dock тақтасын жасыру|Hide island and Dock in full screen",false);
            Switch("quick","Мини-плеер при наведении во время музыки|Меңзегенде шағын ойнатқыш · басып ашыңыз|Mini player on hover · click to expand",false);
            Switch("notices","Уведомления · питание, звук, Bluetooth|Хабарлар · қуат, дыбыс, Bluetooth|Alerts · power, volume, Bluetooth",false);
            Switch("spring","Пружинное раскрытие|Серпімді ашылу|Spring animation",false);
            Choice("delay","Задержка|Кідіріс|Hover delay","95 ms","200 ms","400 ms");
            Choice("motion","Раскрытие острова|Аралдың ашылуы|Expansion","Плавно|Бірқалыпты|Smooth","Быстро|Жылдам|Fast","Медленно|Баяу|Slow","Мгновенно|Бірден|Instant");
            Switch("shake","Встряхивание мыши|Тінтуірді сілку|Mouse shake",false);break;
        case 3:
            Choice("theme","Тема настроек|Баптау тақырыбы|Settings theme","Windows","Тёмная|Қараңғы|Dark","Светлая|Жарық|Light","День / ночь|Күн / түн|Day / night");
            Choice("surface","Поверхность острова|Арал беті|Island surface","Solid","Glass","Acrylic","Rosé","Lavender","Peach","Sakura","Candy glass");
            Choice("base","Основа|Негіз|Base","Graphite","OLED Black","Midnight","Pine");
            Choice("accent","Цвет подсветки|Жарық түсі|Accent","Обложка|Мұқаба|Album art","Mint","Sky","Gold","Lilac");
            Switch("frost","Матовое стекло настроек · Windows 11|Күңгірт шыны · Windows 11|Settings acrylic · Windows 11",false);
            Switch("eq","Эквалайзер в такт музыке|Музыка ырғағы|Audio visualizer",true);break;
        case 4:
            Switch("vinyl","Виниловая пластинка|Винил|Spinning vinyl",false);
            Switch("musicPlus","Избранное, текст песни и режимы плеера|Таңдаулылар, ән мәтіні және ойнату режимдері|Favorites, lyrics and playback modes",false);
            Switch("autoLyrics","Открывать текст с плеером · LRCLIB|Ойнатқышпен мәтінді ашу · LRCLIB|Open lyrics with player · LRCLIB",false);
            Card("LRCLIB","Включите текст песни выше. Когда панель видна, название и исполнитель передаются LRCLIB для поиска.|Жоғарыда ән мәтінін қосыңыз. Мәтін көрінгенде ән атауы мен орындаушы LRCLIB қызметіне жіберіледі.|Enable lyrics above. While the panel is visible, title and artist are sent to LRCLIB.");
            Choice("tab","При запуске|Іске қосқанда|Startup tab","Музыка|Музыка|Music","Инструменты|Құралдар|Tools");
            Switch("scroll","Прокрутка названий|Атауларды айналдыру|Scroll track titles",true);break;
        case 5:
            WidgetSettings();
            Switch("clockWidget","Часы на рабочем столе|Жұмыс үстеліндегі сағат|Desktop clock",false);
            Choice("face","Стиль часов|Сағат стилі|Clock style","Minimal","Retro Flip","Mono","Mond","Aurora","Noir","Sunset");
            Card("↔   70 – 160%","Перетащите часы мышью. Масштаб меняется колёсиком.|Сағатты сүйреңіз. Дөңгелекпен өлшемін өзгертіңіз.|Drag to move. Scroll to resize.");
            Switch("battery","Заряд батареи|Батарея заряды|Battery",true);
            Switch("apps","Ярлыки приложений|Қолданба белгішелері|App shortcuts",true);
            Card("Стартовые ярлыки|Таңбашалар|Pinned apps","Перетащите папку или .exe на остров. Правый клик удаляет ярлык.|Қалтаны не .exe файлын аралға сүйреңіз. Оң жақ батырмамен өшіріңіз.|Drop folders or .exe files on the island. Right-click to remove.");
            break;
        case 6:
            Switch("history","История буфера|Буфер тарихы|Clipboard history",false);
            Card("10 + 3","До 10 текстов и 3 изображений в памяти, включая секреты. Отключение очищает историю.|Жадта 10 мәтін мен 3 сурет, оның ішінде құпия деректер болуы мүмкін. Өшіргенде тазаланады.|Up to 10 texts and 3 images in memory, including secrets. Turning off clears them.")
                .Children.Add(Chip("Очистить|Тазалау|Clear",false,delegate{ClearHistory();}));break;
        case 7:
            Switch("launcher","Панель AralShyq Dock|AralShyq Dock тақтасы|AralShyq Dock",false);
            Card("Windows","Dock скрывает панель Windows на этом экране. Чтобы вернуть её, выключите Dock или нажмите последнюю кнопку на нём.|Dock осы экрандағы Windows тақтасын жасырады. Қайтару үшін Dock-ты өшіріңіз немесе соңғы батырманы басыңыз.|Dock hides the Windows taskbar on this display. Turn Dock off or click its last button to restore it.");
            Switch("neighbors","Увеличение соседних значков|Көрші белгішелерді үлкейту|Magnify neighboring icons",false);
            Switch("previews","Окна при наведении|Терезелерді алдын ала көру|Window previews",false);
            Choice("dockStyle","Форма|Пішін|Style","Island","Notch");
            Choice("side","Положение Dock|Dock орны|Dock position","Снизу|Төменде|Bottom","Слева|Сол жақ|Left","Справа|Оң жақ|Right");
            Choice("dockSize","Размер Dock|Dock өлшемі|Dock size","100%","85%","115%","130%");
            Switch("task","Значок на панели задач|Тапсырмалар тақтасының белгішесі|Show taskbar icon",false);
            Card("AralShyq","Правый клик по приложению — окна и закрепление. Мятная точка означает, что приложение открыто.|Оң жақ батырма — терезелер және бекіту. Жасыл нүкте ашық қолданбаны көрсетеді.|Right-click an app for windows and pinning. A mint dot marks running apps.");break;
        case 8:
            Choice("zoom","Масштаб острова|Арал өлшемі|Island scale","100%","90%","110%","120%");
            Choice("font","Название трека и часы|Ән атауы мен сағат|Track title & clock","M","S","L");break;
        case 9:Choice("lang","Настройки и навигация|Баптаулар мен мәзір|Settings & navigation","Русский","Қазақша","English");break;
        case 10:SystemSettings();Card("AralShyq  1.2.1","Windows  ·  MIT  ·  Shapi07").Children.Add(Link("GitHub",""));break;
        case 11:
            Card("Ctrl + Alt + D","Показать или свернуть остров|Аралды ашу немесе жабу|Toggle the island");
            Card("GitHub Issues").Children.Add(Link("Сообщить об ошибке|Қате туралы хабарлау|Report a bug","/issues/new"));break;
        }
    }
    Button Link(string title,string suffix){
        return Chip(title,false,delegate{System.Diagnostics.Process.Start("https://github.com/Shapi07/AralShyq"+suffix);});
    }
    bool checkingPrefs;
    void CheckPreferences(Action<int> pump){
        prefFile=Path.GetTempFileName();
        checkingPrefs=true;
        try{
            bool handled=false;
            var viewport=Find<ScrollViewer>("Viewport");
            viewport.MaxHeight=99;
            KeyMessage(IntPtr.Zero,0x007E,IntPtr.Zero,IntPtr.Zero,ref handled);
            KeyMessage(IntPtr.Zero,0x02E0,IntPtr.Zero,IntPtr.Zero,ref handled);
            pump(90);
            if(layoutPending || handled || viewport.MaxHeight<150)throw new Exception("Display relayout");
            Console.WriteLine("Display and DPI relayout OK");
            OpenSettings();
            section=2;PaintSettings();settings.UpdateLayout();pump(60);
            SettingsKey(Key.F,ModifierKeys.Control);
            sectionSearch.Text="__missing__";
            if(!SettingsKey(Key.Escape,ModifierKeys.None) || settings==null || sectionSearch.Text!="")
                throw new Exception("Search escape");
            sectionSearch.Text=L(sections[5]);
            if(!SettingsKey(Key.Enter,ModifierKeys.None) || section!=5)throw new Exception("Keyboard section search");
            settings.UpdateLayout();
            int count=page.Children.Count;
            foreach(bool state in new[]{true,false}){
                var weatherSwitch=(CheckBox)((Border)page.Children[2]).Child;
                weatherSwitch.IsChecked=state;
                weatherSwitch.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                settings.UpdateLayout();
                if(page.Children.Count!=count+(state?1:0))throw new Exception("Weather toggle");
            }
            section=2;PaintSettings();settings.UpdateLayout();pump(60);
            var toggle=((Border)page.Children[2]).Child as CheckBox;
            if(toggle==null || toggle.IsChecked!=true)throw new Exception("Missing default-on hover switch");
            toggle.IsChecked=false;
            toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            if(Opt("hover",2)!=1 || Find<CheckBox>("Hover").IsChecked!=false || toggle!=((Border)page.Children[2]).Child)
                throw new Exception("Hover switch detached or failed");
            toggle.IsChecked=true;
            toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            if(Opt("hover",2)!=0)throw new Exception("Hover restore");
            Console.WriteLine("Settings keyboard search, Escape and both switch defaults OK");
            prefs["theme"]="1";prefs["lang"]="0";
            PaintSettings();settings.UpdateLayout();pump(180);
            Preview("preview-interaction.png",settings);
            prefs["theme"]="2";
            for(int lang=0;lang<3;lang++){
                prefs["lang"]=lang.ToString();
                for(section=0;section<sections.Length;section++){
                    PaintSettings();settings.UpdateLayout();
                    if(page.Children.Count<3)throw new Exception("Missing settings");
                }
            }
            section=3;PaintSettings();
            var row=(StackPanel)((Border)page.Children[3]).Child;
            ((Button)((WrapPanel)row.Children[1]).Children[4]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            prefs["zoom"]="2";SavePrefs();LoadPrefs();ApplyPrefs("");
            if(Opt("surface",8)!=4 || Zoom!=1.1 || L("а|б|c")!="c")throw new Exception("Settings restore");
            string[] options={"smartHide","quick","notices","spring"};
            foreach(string key in options){
                if(Opt(key,2)!=0)throw new Exception("Feature enabled by default");
                prefs[key]="1";
            }
            SavePrefs();
            var restored=new Dock{prefFile=prefFile};
            restored.LoadPrefs();
            foreach(string key in options){
                if(restored.Opt(key,2)!=1)throw new Exception("Feature preference lost");
                prefs.Remove(key);
            }
            Console.WriteLine("Four opt-in settings persisted OK");
            if(restored.Zoom!=1.1 || restored.Opt("surface",8)!=4)throw new Exception("Fresh settings");
            prefs["lang"]="0";
            PaintSettings();settings.UpdateLayout();
            var frame=new System.Windows.Media.Imaging.RenderTargetBitmap((int)settings.ActualWidth,(int)settings.ActualHeight,96,96,PixelFormats.Pbgra32);
            frame.Render((Visual)settings.Content);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
            using(var file=File.Create("preview-settings.png"))encoder.Save(file);
            TestDesktop(pump);
            settings.Close();
            Console.WriteLine("12 settings pages x 3 languages, save and restore OK");
        }finally{checkingPrefs=false;File.Delete(prefFile);}
    }
}

