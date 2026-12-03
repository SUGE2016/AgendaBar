using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;
using Ical.Net;

interface ICalendarSource {
    Task<AgendaSnapshot> Read(SourceSettings settings,DateTimeOffset from,DateTimeOffset to);
}
static class CalendarSources {
    internal static ICalendarSource Get(string provider){
        switch(provider??"feishu"){
            case "feishu":return new FeishuCalendarSource();
            case "ics-url":case "ics-file":return new IcsCalendarSource();
            case "json-file":return new JsonCalendarSource();
            default:throw new InvalidOperationException("不支持的日历源类型，请打开日历源设置。");
        }
    }
    internal static async Task<Dictionary<string,object>> Doctor(){
        var settings=SourceSettings.Load();
        if(settings.Provider=="feishu")return await LarkConnection.Doctor();
        bool ready=settings.Provider=="ics-url"?IcsCalendarSource.ValidUrl(settings.Location):File.Exists(settings.Location);
        return new Dictionary<string,object>{{"provider",settings.Provider},{"state",ready?"ready":"needs_setup"},{"verified",false}};
    }
}
sealed class FeishuCalendarSource : ICalendarSource {
    public async Task<AgendaSnapshot> Read(SourceSettings settings,DateTimeOffset from,DateTimeOffset to){
        string args="calendar +agenda --as user --calendar-id "+LarkConnection.Quote(string.IsNullOrEmpty(settings.CalendarId)?"primary":settings.CalendarId)+" --start "+from.ToString("o")+" --end "+to.ToString("o")+" --format json";
        var result=await LarkConnection.Run(args,45000,settings);
        if(result.ExitCode!=0)throw new InvalidOperationException("飞书同步失败，请检查网络，或在日历源设置中重新授权只读日历权限。");
        return AgendaData.Parse(result.Output);
    }
}
sealed class IcsCalendarSource : ICalendarSource {
    const int MaxBytes=8*1024*1024;
    internal static string NormalizeUrl(string url){return (url??"").StartsWith("webcal://",StringComparison.OrdinalIgnoreCase)?"https://"+url.Substring(9):url;}
    internal static bool ValidUrl(string url){Uri parsed;return Uri.TryCreate(NormalizeUrl(url),UriKind.Absolute,out parsed) && parsed.Scheme=="https" && string.IsNullOrEmpty(parsed.UserInfo);}
    public async Task<AgendaSnapshot> Read(SourceSettings settings,DateTimeOffset from,DateTimeOffset to){
        string text;
        if(settings.Provider=="ics-file")text=ReadFile(settings.Location);
        else{
            if(!ValidUrl(settings.Location))throw new InvalidOperationException("请输入 HTTPS 或 webcal 的 ICS 订阅链接。");
            try{
                using(var handler=new HttpClientHandler {AllowAutoRedirect=false})using(var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=MaxBytes}){
                    var url=new Uri(NormalizeUrl(settings.Location));text=null;
                    for(int hop=0;hop<5;hop++)using(var response=await client.GetAsync(url)){
                        if((int)response.StatusCode>=300 && (int)response.StatusCode<400){
                            var next=response.Headers.Location;if(next==null)break;
                            url=next.IsAbsoluteUri?next:new Uri(url,next);
                            if(!ValidUrl(url.AbsoluteUri))throw new InvalidOperationException();continue;
                        }
                        response.EnsureSuccessStatusCode();text=await response.Content.ReadAsStringAsync();break;
                    }
                    if(text==null)throw new InvalidOperationException();
                }
            }catch{throw new InvalidOperationException("ICS 订阅读取失败，请检查网络、订阅链接及其访问权限。");}
        }
        return await Task.Run(()=>{try{return Parse(text,from,to);}catch{throw new FormatException("ICS 解析失败，请检查日历格式、时区和重复规则。");}});
    }
    internal static string ReadFile(string path){
        if(!File.Exists(path))throw new FileNotFoundException("日历文件不存在，请在日历源设置中重新选择。");
        if(new FileInfo(path).Length>MaxBytes)throw new InvalidOperationException("日历文件不能超过 8 MB。");
        return File.ReadAllText(path,Encoding.UTF8);
    }
    internal static DateTimeOffset ConvertTime(CalDateTime time){
        if(!time.HasTime || time.IsFloating)return new DateTimeOffset(time.Value,AgendaData.Zone.GetUtcOffset(time.Value));
        return TimeZoneInfo.ConvertTime(new DateTimeOffset(time.AsUtc),AgendaData.Zone);
    }
    internal static AgendaSnapshot Parse(string text,DateTimeOffset from,DateTimeOffset to){
        if(string.IsNullOrWhiteSpace(text) || !text.TrimStart('\uFEFF',' ','\r','\n').StartsWith("BEGIN:VCALENDAR",StringComparison.OrdinalIgnoreCase))throw new FormatException("文件内容不是有效的 ICS 日历。");
        var calendar=Ical.Net.Calendar.Load(text);if(calendar==null)throw new FormatException("ICS 日历为空。");
        double longest=calendar.Events.Where(e=>e.DtStart!=null && e.DtEnd!=null).Select(e=>Math.Max(0,(e.DtEnd.AsUtc-e.DtStart.AsUtc).TotalDays)).DefaultIfEmpty(0).Max();
        var occurrences=calendar.GetOccurrences(new CalDateTime(from.AddDays(-Math.Max(2,longest+1)).UtcDateTime),new EvaluationOptions {MaxUnmatchedIncrementsLimit=10000})
            .TakeWhileBefore(new CalDateTime(to.AddDays(2).UtcDateTime)).Take(10001).ToList();
        if(occurrences.Count>10000)throw new InvalidOperationException("日历重复次数过多，请缩小订阅范围。");
        var result=new List<CalendarEvent>();
        foreach(var occurrence in occurrences){
            var ev=occurrence.Source as Ical.Net.CalendarComponents.CalendarEvent;
            if(ev==null || string.Equals(ev.Status,"CANCELLED",StringComparison.OrdinalIgnoreCase))continue;
            var start=ConvertTime(occurrence.Period.StartTime);
            bool allDay=!occurrence.Period.StartTime.HasTime;
            var end=occurrence.Period.EffectiveEndTime==null?(allDay?start.AddDays(1):start):ConvertTime(occurrence.Period.EffectiveEndTime);
            if(end<=start)end=start.AddMinutes(1);
            if(end<=from || start>=to)continue;
            result.Add(new CalendarEvent {Id=ev.Uid??"",Title=string.IsNullOrEmpty(ev.Summary)?"未命名日程":ev.Summary,Start=start.ToString("o"),End=end.ToString("o"),AllDay=allDay,Location=ev.Location??""});
        }
        return new AgendaSnapshot {FetchedAt=AgendaData.Now.ToString("o"),Events=result.GroupBy(e=>e.Id+"|"+e.Start).Select(g=>g.First()).OrderBy(e=>e.Begins).ToList()};
    }
}
sealed class JsonCalendarSource : ICalendarSource {
    public Task<AgendaSnapshot> Read(SourceSettings settings,DateTimeOffset from,DateTimeOffset to){return Task.Run(()=>{string text=IcsCalendarSource.ReadFile(settings.Location);try{return Parse(text);}catch{throw new FormatException("JSON 日历格式无效，请检查必填字段及带时区的起止时间。");}});}
    internal static AgendaSnapshot Parse(string text){
        var data=AgendaData.Json().Deserialize<AgendaSnapshot>(text);
        if(data==null || data.Events==null)throw new FormatException("JSON 日历必须包含 Events 数组。");
        if(data.Events.Count>10000)throw new FormatException("JSON 日历最多包含 10000 项日程。");
        foreach(var ev in data.Events){
            if(ev==null || string.IsNullOrWhiteSpace(ev.Id) || string.IsNullOrWhiteSpace(ev.Title))throw new FormatException("日程必须提供 Id 和 Title。");
            if(!Regex.IsMatch(ev.Start??"",@"(Z|[+-]\d{2}:\d{2})$") || !Regex.IsMatch(ev.End??"",@"(Z|[+-]\d{2}:\d{2})$"))throw new FormatException("JSON 日程起止时间必须带时区。");
            var start=TimeZoneInfo.ConvertTime(ev.Begins,AgendaData.Zone);var end=TimeZoneInfo.ConvertTime(ev.Ends,AgendaData.Zone);
            if(end<=start)throw new FormatException("日程结束时间必须晚于开始时间。");
            ev.Start=start.ToString("o");ev.End=end.ToString("o");
        }
        data.FetchedAt=AgendaData.Now.ToString("o");data.Events=data.Events.GroupBy(e=>e.Id+"|"+e.Start).Select(g=>g.First()).OrderBy(e=>e.Begins).ToList();return data;
    }
}
