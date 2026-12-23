using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Rectangle=System.Windows.Shapes.Rectangle;

partial class Dock {
    static Color RGB(int hex){
        return Color.FromRgb((byte)(hex>>16),(byte)(hex>>8),(byte)hex);
    }
    static Color Blend(Color a,Color b,double t){
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*t),(byte)(a.G+(b.G-a.G)*t),(byte)(a.B+(b.B-a.B)*t));
    }
    // Weight broad bands of saturated colour more than black bars and lettering.
    static Color Swatch(BitmapSource cover){
        var src=new FormatConvertedBitmap(cover,PixelFormats.Bgra32,null,0);
        int w=src.PixelWidth,h=src.PixelHeight;
        var row=new byte[w*4];
        var weights=new double[512];
        int best=0;
        for(int y=0;y<h;y+=Math.Max(1,h/32)){
            src.CopyPixels(new Int32Rect(0,y,w,1),row,w*4,0);
            for(int x=0;x<w;x+=Math.Max(1,w/32)){
                int p=x*4;
                if(row[p+3]<128) continue;
                int r=row[p+2],g=row[p+1],b=row[p];
                int hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b));
                int bin=(r>>5)*64+(g>>5)*8+(b>>5);
                weights[bin]+=(hi+20.0)*(hi-lo+8);
                if(weights[bin]>weights[best]) best=bin;
            }
        }
        return Color.FromRgb((byte)((best>>6)*32+16),(byte)(((best>>3)&7)*32+16),(byte)((best&7)*32+16));
    }
    static readonly TimeSpan TintTime=TimeSpan.FromMilliseconds(540);
    static void Tint(Animatable brush,DependencyProperty property,Color to){
        var from=(Color)brush.GetValue(property);
        brush.BeginAnimation(property,null);
        brush.SetValue(property,to);
        if(!SystemParameters.ClientAreaAnimation || from==to) return;
        brush.BeginAnimation(property,new ColorAnimation(from,to,TintTime){
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop
        });
    }
    static SolidColorBrush Solid(Brush current,Color to){
        var brush=current as SolidColorBrush;
        if(brush==null) return new SolidColorBrush(to);
        if(brush.IsFrozen) brush=brush.Clone();
        Tint(brush,SolidColorBrush.ColorProperty,to);
        return brush;
    }
    static LinearGradientBrush Shade(Brush current,Color left,Color right){
        var brush=current as LinearGradientBrush;
        if(brush==null || brush.GradientStops.Count!=2){
            var solid=current as SolidColorBrush;
            Color start=solid==null?RGB(0x203937):solid.Color;
            brush=new LinearGradientBrush(start,solid==null?RGB(0x202431):start,12);
        }
        if(brush.IsFrozen) brush=brush.Clone();
        Tint(brush.GradientStops[0],GradientStop.ColorProperty,left);
        Tint(brush.GradientStops[1],GradientStop.ColorProperty,right);
        return brush;
    }
    Color ShellColor(){
        return ((LinearGradientBrush)Find<Border>("Shell").Background).GradientStops[0].Color;
    }
    Color? currentTone;
    void Theme(Color? tone,bool force=false){
        int accentIndex=Opt("accent",5);
        if(accentIndex>0) tone=RGB(new[]{0,0x4AE6BF,0x54BAFF,0xFFC259,0xBE93FF}[accentIndex]);
        if(!force && tone==currentTone) return;
        currentTone=tone;
        var c=tone??RGB(0x71F1CA);
        var accent=tone.HasValue?Blend(c,Colors.White,.53):c;
        var shell=Find<Border>("Shell");
        var card=Find<Border>("MusicCard");
        var ink=RGB(new[]{0x090C11,0,0x091531,0x062421}[Opt("base",4)]);
        int surface=Opt("surface",8);
        if(surface>=3) ink=Blend(ink,RGB(new[]{0xE15A82,0x9672FF,0xFFA05C,0xFFAACC,0x62CCFF}[surface-3]),.31);
        shell.Background=Shade(shell.Background,Blend(ink,c,tone.HasValue?.28:0),Blend(ink,c,tone.HasValue?.075:0));
        shell.Background.Opacity=surface==1?.74:surface==2?.89:surface==7?.82:1;
        shell.BorderBrush=Solid(shell.BorderBrush,tone.HasValue?Blend(ink,c,.52):RGB(0x344047));
        card.Background=Shade(card.Background,tone.HasValue?Blend(ink,c,.33):RGB(0x203937),tone.HasValue?Blend(ink,c,.10):RGB(0x202431));
        card.BorderBrush=Solid(card.BorderBrush,tone.HasValue?Blend(ink,c,.46):RGB(0x324447));
        var tab=Find<Button>(card.Visibility==Visibility.Visible?"MusicTab":"ToolsTab");
        tab.Background=Solid(tab.Background,tone.HasValue?Blend(RGB(0x11161D),c,.35):RGB(0x294844));
        tab.Foreground=Solid(tab.Foreground,tone.HasValue?Blend(c,Colors.White,.67):RGB(0x98F6D8));
        var play=Find<Button>("Play");
        play.Background=Solid(play.Background,accent);
        var progress=Find<Border>("Progress");
        progress.Background=Solid(progress.Background,accent);
        var power=Find<TextBlock>("Power");
        power.Foreground=Solid(power.Foreground,accent);
        foreach(Border bar in Find<StackPanel>("Pulse").Children)
            bar.Background=Solid(bar.Background,accent);
    }

    static BitmapSource SampleArt(int sky,int land){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(new LinearGradientBrush(RGB(sky),RGB(land),90),null,new Rect(0,0,128,128));
            dc.DrawEllipse(Brushes.Ivory,null,new Point(80,48),24,24);
            dc.DrawEllipse(new SolidColorBrush(RGB(land)),null,new Point(24,135),112,65);
            dc.DrawEllipse(new SolidColorBrush(Blend(RGB(land),Colors.Black,.42)),null,new Point(120,155),115,68);
        }
        var bitmap=new RenderTargetBitmap(384,384,288,288,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
    static void Slide(StackPanel labels,double from,double to,int ms){
        var move=new TranslateTransform();
        labels.RenderTransform=move;
        var span=TimeSpan.FromMilliseconds(ms);
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(from,to,span){EasingFunction=ease});
        if(from!=0) labels.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,span));
    }
    void Labels(bool mini,string title,string artist){
        var labels=Find<StackPanel>(mini?"MiniLabels":"FullLabels");
        var name=Find<TextBlock>(mini?"MiniTitle":"Track");
        var by=(TextBlock)labels.Children[1];
        if(name.Text==title && by.Text==artist) return;
        if(SystemParameters.ClientAreaAnimation && labels.IsVisible && (!mini || miniVisible)){
            var parent=(Grid)labels.Parent;
            var old=new StackPanel{Margin=labels.Margin,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
            foreach(TextBlock line in new[]{name,by}){
                old.Children.Add(new TextBlock{Text=line.Text,FontSize=line.FontSize,FontWeight=line.FontWeight,
                    Foreground=line.Foreground,TextAlignment=line.TextAlignment,Margin=line.Margin,Visibility=line.Visibility,LineHeight=line.LineHeight,
                    LineStackingStrategy=line.LineStackingStrategy,TextTrimming=TextTrimming.CharacterEllipsis});
            }
            parent.Children.Add(old);
            Slide(old,0,-9,155);
            var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(155));
            fade.Completed+=delegate {parent.Children.Remove(old);};
            old.BeginAnimation(UIElement.OpacityProperty,fade);
            Slide(labels,10,0,320);
        }
        name.Text=title;
        ScrollTitle(mini);
        by.Text=artist;
        by.Visibility=artist.Length==0?Visibility.Collapsed:Visibility.Visible;
        name.ToolTip=artist.Length==0?title:title+" · "+artist;
    }
    void Art(bool mini,BitmapSource source){
        var brush=Find<ImageBrush>(mini?"MiniCover":"Cover");
        if(brush.ImageSource==source) return;
        var tile=Find<Rectangle>(mini?"MiniArt":"FullArt");
        var prior=brush.ImageSource;
        brush.ImageSource=source;
        Find<FrameworkElement>(mini?"MiniNote":"FullNote").Visibility=source==null?Visibility.Visible:Visibility.Hidden;
        if(!SystemParameters.ClientAreaAnimation || !tile.IsVisible) return;
        var span=TimeSpan.FromMilliseconds(365);
        tile.BeginAnimation(UIElement.OpacityProperty,null);
        if(prior==null){
            tile.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,span));
            return;
        }
        var host=(Grid)tile.Parent;
        var old=new Rectangle{Width=tile.Width,Height=tile.Height,HorizontalAlignment=tile.HorizontalAlignment,
            RadiusX=tile.RadiusX,RadiusY=tile.RadiusY,Fill=new ImageBrush(prior){Stretch=Stretch.UniformToFill},IsHitTestVisible=false};
        host.Children.Add(old);
        var fade=new DoubleAnimation(1,0,span){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        fade.Completed+=delegate {host.Children.Remove(old);};
        old.BeginAnimation(UIElement.OpacityProperty,fade);
    }
    BitmapSource displayed;
    Color? swatch;
    void Present(bool playing,string title,string artist,BitmapSource image,Color? color=null,bool paused=false){

        if(displayed!=image){
            displayed=image;
            swatch=image==null?(Color?)null:color??Swatch(image);
        }
        Theme(playing || paused || Expanded ? swatch:null);
        Labels(false,title,artist.Length==0?(playing?"Воспроизведение":"На паузе"):artist);
        Art(false,image);
        ShowMini(playing,title,artist,image,paused);
    }
}
