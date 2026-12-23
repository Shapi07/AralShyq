using System;
class Checks {
    static int Main(){
        if(Logic.Left(60.1)!="01:01" || Logic.Left(-1)!="00:00") return 1;
        var l = new Logic();
        for(int i=0;i<12;i++) l.Add(i.ToString());
        l.Add("7");
        l.Add(" ");
        if(l.Items.Count!=10 || l.Items[0]!="7" || l.Items.Contains("1")) return 2;
        Console.WriteLine("Timer and history OK");
        return 0;
    }
}
