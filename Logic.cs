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
    public static string Left(double seconds){
        int n=(int)Math.Max(0,Math.Ceiling(seconds));
        return string.Format("{0:00}:{1:00}",n/60,n%60);
    }
}
