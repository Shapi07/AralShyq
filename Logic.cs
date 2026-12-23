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
