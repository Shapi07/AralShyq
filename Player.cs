using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

partial class Dock {
    Session manual,visibleSession;
    int selectionVersion,manualIndex;
    string manualId;
    string preferenceFile;
    void LoadPlayer(){
        if(preferenceFile==null) return;
        try{
            if(!System.IO.File.Exists(preferenceFile)) return;
            var lines=System.IO.File.ReadAllLines(preferenceFile);
            int index;
            if(lines.Length==2 && !string.IsNullOrWhiteSpace(lines[0]) && int.TryParse(lines[1],out index) && index>=0){
                manualId=lines[0];
                manualIndex=index;
            }
        }catch(System.IO.IOException){}
        catch(UnauthorizedAccessException){}
    }
    void SavePlayer(){
        if(preferenceFile==null) return;
        try{
            if(manualId==null){ System.IO.File.Delete(preferenceFile); return; }
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(preferenceFile));
            System.IO.File.WriteAllLines(preferenceFile,new[]{manualId,manualIndex.ToString()});
        }catch(System.IO.IOException){ Message("Не удалось сохранить плеер"); }
        catch(UnauthorizedAccessException){ Message("Нет доступа к настройкам"); }
    }
    static string PlayerLabel(Session s){
        if(s==null) return "Авто";
        string id=s.SourceAppUserModelId;
        string name=id.Split('!')[0].Split('_')[0];
        if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) name=name.Substring(0,name.Length-4);
        if(name.IndexOf("ZuneMusic",StringComparison.OrdinalIgnoreCase)>=0) return "Медиаплеер";
        if(name.IndexOf("Spotify",StringComparison.OrdinalIgnoreCase)>=0) return "Spotify";
        if(name.IndexOf("Chrome",StringComparison.OrdinalIgnoreCase)>=0) return "Chrome";
        if(name.IndexOf("msedge",StringComparison.OrdinalIgnoreCase)>=0) return "Edge";
        if(name.IndexOf("firefox",StringComparison.OrdinalIgnoreCase)>=0) return "Firefox";
        if(name.IndexOf("Yandex",StringComparison.OrdinalIgnoreCase)>=0) return "Яндекс";
        return string.IsNullOrWhiteSpace(name)?"Плеер":name.Substring(name.LastIndexOf('.')+1);
    }
    void ClosePicker(){
        Find<Border>("PlayerPicker").Visibility=Visibility.Collapsed;
        Find<StackPanel>("Players").Children.Clear();
    }
    void Choose(Session target,int index=0){
        manual=target;
        manualId=target==null?null:target.SourceAppUserModelId;
        manualIndex=index;
        SavePlayer();
        selectionVersion++;
        seekSession=visibleSession=null;
        lastTrack=seekApp=null;
        SongChanged();
        ClosePicker();
        nextAttempt=DateTime.MinValue;
        UpdateMedia();
    }
    async void AddPlayer(Session target,int index=0){
        var title=new TextBlock{Text=target==null?"Автоматически · Windows":PlayerLabel(target),FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
        var detail=new TextBlock{Foreground=Brushes.LightGray,FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis};
        var row=new StackPanel{Width=243};
        row.Children.Add(title);
        if(target!=null) row.Children.Add(detail);
        var button=new Button{Content=row,Height=target==null?33:45};
        if(target==null?manualId==null:manual!=null && target.SourceAppUserModelId==manualId && manualIndex==index){
            button.Background=new SolidColorBrush(RGB(0x234740));
            title.Text="✓  "+title.Text;
        }
        button.Click+=delegate {Choose(target,index);};
        Find<StackPanel>("Players").Children.Add(button);
        if(target==null) return;
        try{
            var data=await Read(target.TryGetMediaPropertiesAsync());
            detail.Text=string.IsNullOrWhiteSpace(data.Title)?"Без названия":data.Title;
            button.ToolTip=detail.Text;
        }catch(Exception){detail.Text="Недоступен";button.IsEnabled=false;}
    }
    void OpenPicker(){
        var popup=Find<Border>("PlayerPicker");
        if(popup.IsVisible){ ClosePicker(); return; }
        var items=Find<StackPanel>("Players");
        items.Children.Clear();
        AddPlayer(null);
        if(manualId!=null && manual==null) items.Children.Add(new TextBlock{Text="Авто до возвращения выбранного плеера",FontSize=11,Foreground=Brushes.LightGray,Margin=new Thickness(6,1,0,5)});
        try{
            var indices=new System.Collections.Generic.Dictionary<string,int>();
            if(manager!=null) foreach(var session in manager.GetSessions()){
                string id=session.SourceAppUserModelId;
                int index;
                indices.TryGetValue(id,out index);
                AddPlayer(session,index);
                indices[id]=index+1;
            }
        }catch(Exception){Message("Не удалось обновить список");}
        if(items.Children.Count==1) items.Children.Add(new TextBlock{Text="Откройте музыку в плеере",Margin=new Thickness(10),Foreground=Brushes.LightGray});
        popup.Visibility=Visibility.Visible;
        if(SystemParameters.ClientAreaAnimation)
            popup.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(170)));
    }
    async void Transport(byte command){
        var target=visibleSession;
        if(target==null){
            if(manual==null){
                keybd_event(command,0,1,UIntPtr.Zero);
                keybd_event(command,0,3,UIntPtr.Zero);
            }
            return;
        }
        try{
            bool ok=await Read(command==177?target.TrySkipPreviousAsync():command==176?target.TrySkipNextAsync():target.TryTogglePlayPauseAsync());
            if(!ok) Message("Плеер отклонил команду");
            UpdateMedia();
        }catch(Exception){Message("Плеер недоступен");}
    }

    bool readingVolume;
    void SyncVolume(double? requested=null,bool toggle=false){
        var slider=Find<Slider>("Volume");
        if(readingVolume || (!requested.HasValue && !toggle && slider.IsMouseCaptureWithin)) return;
        readingVolume=true;
        try{
            float amount;
            bool muted;
            if(testing){
                amount=(float)((requested??64)/100);
                muted=false;
            }else OutputMeter.Volume(requested,toggle,out amount,out muted);
            slider.IsEnabled=true;
            slider.Value=Math.Round(amount*100);
            Find<TextBlock>("Percent").Text=slider.Value+"%";
            Find<Button>("Mute").Content=muted || slider.Value==0?"\uE74F":slider.Value<40?"\uE993":"\uE995";
            slider.Opacity=muted?.52:1;
        }catch(Exception){
            slider.IsEnabled=false;
            Find<TextBlock>("Percent").Text="—";
            if(requested.HasValue || toggle) Message("Громкость Windows недоступна");
        }finally{ readingVolume=false; }
    }
    static double LevelAt(double x,double width){
        return Math.Round(Math.Max(0,Math.Min(100,100*(x-8)/Math.Max(1,width-16))));
    }
    void SetupPlayer(){
        if(!testing) preferenceFile=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AralShyq","player.txt");
        LoadPlayer();
        Find<Button>("ChoosePlayer").Click+=delegate { OpenPicker(); };
        Find<Button>("ClosePicker").Click+=delegate {ClosePicker();};
        Find<Button>("Mute").Click+=delegate {SyncVolume(null,true);};
        var slider=Find<Slider>("Volume");
        var flush=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(32)};
        flush.Tick+=delegate {flush.Stop();SyncVolume(slider.Value);};
        slider.ValueChanged+=(s,e)=>{
            if(readingVolume) return;
            if(!slider.IsMouseCaptured){SyncVolume(e.NewValue);return;}
            Find<TextBlock>("Percent").Text=Math.Round(e.NewValue)+"%";
            if(!flush.IsEnabled) flush.Start();
        };
        slider.LostMouseCapture+=delegate {if(flush.IsEnabled){flush.Stop();SyncVolume(slider.Value);}};
        slider.PreviewMouseWheel+=(s,e)=>{slider.Value+=e.Delta>0?2:-2;e.Handled=true;};
        slider.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(!slider.IsEnabled || e.GetPosition(slider).X<0) return;
            slider.Focus();
            slider.CaptureMouse();
            slider.Value=LevelAt(e.GetPosition(slider).X,slider.ActualWidth);
            e.Handled=true;
        };
        slider.PreviewMouseMove+=(s,e)=>{
            if(slider.IsMouseCaptured) slider.Value=LevelAt(e.GetPosition(slider).X,slider.ActualWidth);
        };
        slider.PreviewMouseLeftButtonUp+=(s,e)=>{if(slider.IsMouseCaptured) slider.ReleaseMouseCapture();};
    }
}
