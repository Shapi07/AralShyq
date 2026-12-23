using System;
class Checks {
    static int Main(){
        if(Logic.Left(60.1)!="01:01" || Logic.Left(-1)!="00:00") return 1;
        if(Logic.Seek(10,110,0.25)!=35 || Logic.Seek(10,110,2)!=110 || Logic.Seek(10,110,-1)!=10) return 3;
        if(Logic.Duration(3661.9)!="1:01:01" || Logic.Duration(59.9)!="00:59") return 4;
        foreach(int rate in new[]{44100,48000}){
            int[] notes={90,270,820,2500,7500};
            for(int k=0;k<notes.Length;k++){
                var eq=new Bands(rate);
                for(int n=0;n<rate/5;n++) eq.Push(.15*Math.Sin(n*2*Math.PI*notes[k]/rate));
                var bars=eq.Take();
                if(Array.IndexOf(bars,System.Linq.Enumerable.Max(bars))!=k || bars[k]<.1) return 10+k;
                for(int n=0;n<rate;n++) eq.Push(0);
                eq.Take();
                for(int n=0;n<500;n++) eq.Push(0);
                if(System.Linq.Enumerable.Max(eq.Take())>.001) return 16;
            }
        }
        Console.WriteLine("Five audio bands and silence OK");
        if(Logic.PictureCount(0,0,0)!=3 || Logic.PictureCount(32000000,12000000,0)!=1 ||
            Logic.PictureCount(12000000,12000000,12000000)!=2) return 17;
        var sample=new Bands(48000);
        sample.Push(1);
        var buffer=new double[5];
        sample.TakeInto(buffer);
        if(buffer[0]==0 || sample.Take()[0]!=0)return 18;
        Console.WriteLine("Picture budget and reusable spectrum buffer OK");
        var shake=new Shake();
        for(int i=0;i<12;i++) if(shake.Move(i*100,i*50)) return 5;
        if(shake.Move(900,600) || shake.Move(1100,650) || shake.Move(900,700) || !shake.Move(1100,750)) return 6;
        if(shake.Move(900,800)) return 7;
        if(Logic.Kind("https://example.org")!="Links" || Logic.Kind("var x = 2;")!="Code" || Logic.Kind("обычная фраза")!="Text") return 8;
        var l = new Logic();
        for(int i=0;i<12;i++) l.Add(i.ToString());
        l.Add("7");
        l.Add(" ");
        if(l.Items.Count!=10 || l.Items[0]!="7" || l.Items.Contains("1")) return 2;
        Console.WriteLine("Timer and history OK");
        return 0;
    }
}
