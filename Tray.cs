using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

partial class Dock {
    Forms.NotifyIcon tray;
    void OpenFromTray(bool music){
        smartHidden=false;
        if(!win.IsVisible) win.Show();
        hoverDelay.Stop();
        if(temporary) HeaderClick();
        ShowSection(music);
        if(!Expanded) TogglePanel();
        win.Activate();
    }
    void ToggleVisibility(){
        smartHidden=false;
        Quick(false,true);
        DismissNotice();
        if(!win.IsVisible){win.Show();Center();return;}
        hoverDelay.Stop();
        temporary=false;
        if(Expanded) TogglePanel();
        win.Hide();
    }
    void SetupTray(){
        var menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
        menu.Items.Add("Музыка",null,delegate {OpenFromTray(true);});
        menu.Items.Add("Инструменты",null,delegate {OpenFromTray(false);});
        menu.Items.Add("Настройки",null,delegate {OpenSettings();});
        var visibility=menu.Items.Add("Скрыть остров",null,delegate {ToggleVisibility();});
        menu.Opening+=delegate {visibility.Text=win.IsVisible?L("Скрыть остров|Аралды жасыру|Hide island"):L("Показать остров|Аралды көрсету|Show island");};
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Выход",null,delegate {win.Close();});
        using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("Brand.ico"))
        using(var icon=new System.Drawing.Icon(data,Forms.SystemInformation.SmallIconSize)){
            tray=new Forms.NotifyIcon{Text="AralShyq",Icon=(System.Drawing.Icon)icon.Clone(),ContextMenuStrip=menu};
        }
        tray.MouseClick+=(s,e)=>{
            if(e.Button!=Forms.MouseButtons.Left) return;
            if(win.IsVisible && Expanded && !temporary) TogglePanel();
            else OpenFromTray(true);
        };
        win.Closed+=delegate {
            tray.Visible=false;
            var icon=tray.Icon;
            tray.Dispose();
            icon.Dispose();
            menu.Dispose();
        };
        if(!testing){
            tray.Visible=true;
            win.ShowInTaskbar=false;
        }
    }
}
