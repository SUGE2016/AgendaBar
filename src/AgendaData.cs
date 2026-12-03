using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class CalendarEvent {
    public string Id {get;set;}
    public string Title {get;set;}
    public string Start {get;set;}
    public string End {get;set;}
    public string Location {get;set;}
    public string Link {get;set;}
    public bool AllDay {get;set;}
    [ScriptIgnore] public DateTimeOffset Begins {get {return DateTimeOffset.Parse(Start,CultureInfo.InvariantCulture);}}
    [ScriptIgnore] public DateTimeOffset Ends {get {return DateTimeOffset.Parse(End,CultureInfo.InvariantCulture);}}
}
sealed class AgendaSnapshot {
    public string FetchedAt {get;set;}
    public List<CalendarEvent> Events {get;set;}
}
sealed class PlacedEvent {
    public CalendarEvent Event;
    public int Lane;
    public double Left,Right;
}
static class AgendaData {
    public static readonly TimeZoneInfo Zone=TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
    public static DateTimeOffset Now {get {return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,Zone);}}
    public static readonly string Folder=Environment.GetEnvironmentVariable("AGENDABAR_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgendaBar");
    static string Cache {get {return Path.Combine(Folder,"calendar"+SourceSettings.Load().CacheSuffix+".json");}}
    public static JavaScriptSerializer Json() {return new JavaScriptSerializer {MaxJsonLength=8*1024*1024};}
    static Dictionary<string,object> Map(object value) {return value as Dictionary<string,object> ?? new Dictionary<string,object>();}
    static string Text(Dictionary<string,object> value,string key) {object item;return value.TryGetValue(key,out item) && item!=null ? Convert.ToString(item,CultureInfo.InvariantCulture) : "";}
    static object Value(Dictionary<string,object> value,string key) {object item;return value.TryGetValue(key,out item)?item:null;}
    static DateTimeOffset Time(Dictionary<string,object> value,bool end,out bool allDay) {
        allDay=false; string date=Text(value,"date"),iso=Text(value,"datetime"),stamp=Text(value,"timestamp");
        if(date.Length>0) {
            allDay=true; var parsed=DateTime.ParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            // +agenda dates use an inclusive all-day end date.
            return new DateTimeOffset(end ? parsed.AddDays(1) : parsed,TimeSpan.FromHours(8));
        }
        if(iso.Length>0) return TimeZoneInfo.ConvertTime(DateTimeOffset.Parse(iso,CultureInfo.InvariantCulture),Zone);
        long seconds; if(long.TryParse(stamp,out seconds)) return TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(seconds),Zone);
        throw new FormatException("日程缺少有效的起止时间。");
    }
    public static AgendaSnapshot Parse(string raw) {
        var root=Json().Deserialize<Dictionary<string,object>>(raw);
        if(root==null || !(Value(root,"ok") is bool) || !(bool)root["ok"])
            throw new InvalidOperationException("飞书日程读取失败，请检查 lark-cli 登录状态。");
        var rows=Value(root,"data") as IEnumerable;
        if(rows==null || Value(root,"data") is string || Value(root,"data") is IDictionary)
            throw new FormatException("飞书返回了无法识别的日程格式。");
        var events=new List<CalendarEvent>();
        foreach(var item in rows) {
            var row=Map(item);
            if(Text(row,"status")=="cancelled" || Text(row,"self_rsvp_status")=="decline" || Text(row,"self_rsvp_status")=="declined") continue;
            bool allDay,unused;
            var start=Time(Map(Value(row,"start_time")),false,out allDay);
            var end=Time(Map(Value(row,"end_time")),true,out unused);
            if(end<=start) end=start.AddMinutes(5);
            events.Add(new CalendarEvent {
                Id=Text(row,"event_id"),Title=Text(row,"summary"),Start=start.ToString("o"),End=end.ToString("o"),AllDay=allDay,
                Link=Text(row,"app_link"),Location=Text(Map(Value(row,"location")),"name")
            });
        }
        return new AgendaSnapshot {FetchedAt=Now.ToString("o"),Events=events.GroupBy(e=>e.Id+"|"+e.Start).Select(g=>g.First()).OrderBy(e=>e.Begins).ThenBy(e=>e.Ends).ToList()};
    }
    public static List<PlacedEvent> Place(IEnumerable<CalendarEvent> events,DateTimeOffset start,DateTimeOffset end) {
        var placed=new List<PlacedEvent>(); var laneEnds=new List<DateTimeOffset>();
        foreach(var item in events.Where(e=>!e.AllDay && e.Ends>start && e.Begins<end).OrderBy(e=>e.Begins).ThenBy(e=>e.Ends)) {
            int lane=laneEnds.FindIndex(t=>t<=item.Begins);
            if(lane<0) {lane=laneEnds.Count;laneEnds.Add(item.Ends);} else laneEnds[lane]=item.Ends;
            placed.Add(new PlacedEvent {Event=item,Lane=lane,Left=Math.Max(0,(item.Begins-start).TotalSeconds/(end-start).TotalSeconds),Right=Math.Min(1,(item.Ends-start).TotalSeconds/(end-start).TotalSeconds)});
        }
        return placed;
    }
    public static AgendaSnapshot ReadCache() {
        try {return File.Exists(Cache)?Json().Deserialize<AgendaSnapshot>(File.ReadAllText(Cache)):null;} catch {return null;}
    }
    public static void Save(AgendaSnapshot snapshot) {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Cache+".tmp",Json().Serialize(snapshot),new UTF8Encoding(false));
        if(File.Exists(Cache)) File.Replace(Cache+".tmp",Cache,null); else File.Move(Cache+".tmp",Cache);
    }
    public static async Task<AgendaSnapshot> Refresh() {
        var settings=SourceSettings.Load();var now=Now;
        var from=new DateTimeOffset(now.Date,now.Offset);
        var snapshot=await CalendarSources.Get(settings.Provider).Read(settings,from,from.AddDays(8));
        // A settings change while a request is running must not write into another source's cache.
        if(SourceSettings.Load().CacheSuffix!=settings.CacheSuffix)throw new InvalidOperationException("日历源已切换，请重新刷新。");
        Save(snapshot);return snapshot;
    }
}
