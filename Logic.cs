using System;
using System.Collections.Generic;
class Logic {
    public List<string> Items = new List<string>();
    public void Add(string s){
        if(string.IsNullOrWhiteSpace(s) || s.Length>50000) return;
        Items.Remove(s);
        Items.Insert(0,s);
        if(Items.Count>10) Items.RemoveAt(10);
    }
    public static long Seek(long start,long end,double ratio){
        return start+(long)((end-start)*Math.Max(0,Math.Min(1,ratio)));
    }
    public static string Duration(double seconds){
        var t=TimeSpan.FromSeconds(Math.Max(0,Math.Floor(seconds)));
        return (t.TotalHours>=1 ? (int)t.TotalHours+":" : "")+t.ToString(@"mm\:ss");
    }
    public static string Left(double seconds){
        int n=(int)Math.Max(0,Math.Ceiling(seconds));
        return string.Format("{0:00}:{1:00}",n/60,n%60);
    }
}
class Shake {
    int anchor, direction, turns;
    long start, cooldown;
    public bool Move(int x,long now){
        if(now<cooldown || now-start>550){
            anchor=x; direction=turns=0; start=now;
            return false;
        }
        int delta=x-anchor;
        if(direction*delta>0){ if(turns==0) start=now; anchor=x; return false; }
        if(Math.Abs(delta)<85) return false;
        if(direction!=0) turns++;
        direction=Math.Sign(delta);
        anchor=x;
        if(turns<4) return false;
        cooldown=now+1200;
        turns=0;
        return true;
    }
}
