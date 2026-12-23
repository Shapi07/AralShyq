using System;
class Checks {
    static int Main(){
        if(Logic.Left(60.1)!="01:01" || Logic.Left(-1)!="00:00") return 1;
        if(Logic.Seek(10,110,0.25)!=35 || Logic.Seek(10,110,2)!=110 || Logic.Seek(10,110,-1)!=10) return 3;
        if(Logic.Duration(3661.9)!="1:01:01" || Logic.Duration(59.9)!="00:59") return 4;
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
