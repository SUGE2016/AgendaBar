using System;
using System.Linq;

static class SourceTests {
    internal static void Run(){
        string ics=string.Join("\r\n",new[]{"BEGIN:VCALENDAR","VERSION:2.0","PRODID:-//AgendaBar Tests//EN",
            "BEGIN:VEVENT","UID:repeat","DTSTART;TZID=Asia/Shanghai:20261203T090000","DTEND;TZID=Asia/Shanghai:20261203T100000","RRULE:FREQ=DAILY;COUNT=3","EXDATE;TZID=Asia/Shanghai:20261204T090000","SUMMARY:重复日程","END:VEVENT",
            "BEGIN:VEVENT","UID:repeat","RECURRENCE-ID;TZID=Asia/Shanghai:20261205T090000","DTSTART;TZID=Asia/Shanghai:20261205T110000","DTEND;TZID=Asia/Shanghai:20261205T120000","SUMMARY:改期日程","END:VEVENT",
            "BEGIN:VEVENT","UID:all-day","DTSTART;VALUE=DATE:20261203","DTEND;VALUE=DATE:20261205","SUMMARY:两天活动","END:VEVENT",
            "BEGIN:VEVENT","UID:ny","DTSTART;TZID=America/New_York:20261203T090000","DTEND;TZID=America/New_York:20261203T100000","SUMMARY:纽约日程","END:VEVENT",
            "BEGIN:VEVENT","UID:floating","DTSTART:20261203T090000","DTEND:20261203T100000","SUMMARY:浮动时区","END:VEVENT",
            "BEGIN:VEVENT","UID:cancelled","DTSTART:20261203T090000Z","DTEND:20261203T100000Z","SUMMARY:已取消","STATUS:CANCELLED","END:VEVENT","END:VCALENDAR",""});
        var start=new DateTimeOffset(2026,12,3,0,0,0,TimeSpan.FromHours(8));
        var data=IcsCalendarSource.Parse(ics,start,start.AddDays(7));
        if(data.Events.Count!=5)throw new Exception("ICS recurrence, exception or cancellation count is wrong: "+data.Events.Count);
        if(data.Events.Single(e=>e.Title=="改期日程").Begins.Hour!=11)throw new Exception("Recurrence override failed.");
        if(data.Events.Single(e=>e.Id=="all-day").Ends-data.Events.Single(e=>e.Id=="all-day").Begins!=TimeSpan.FromDays(2))throw new Exception("ICS exclusive all-day end failed.");
        if(data.Events.Single(e=>e.Id=="ny").Begins.Hour!=22)throw new Exception("ICS time zone conversion failed.");
        if(data.Events.Single(e=>e.Id=="floating").Begins.Hour!=9)throw new Exception("Floating time must use the display time zone.");
        var overlap=IcsCalendarSource.Parse(ics,start.AddDays(1),start.AddDays(2));
        if(!overlap.Events.Any(e=>e.Id=="all-day"))throw new Exception("Spanning all-day event disappeared.");
        var sourceA=new SourceSettings {Provider="ics-url",Location="https://example.com/a.ics"};
        var sourceB=new SourceSettings {Provider="ics-url",Location="https://example.com/b.ics"};
        if(sourceA.CacheSuffix==sourceB.CacheSuffix)throw new Exception("Source caches must be isolated.");
        if(!IcsCalendarSource.ValidUrl("webcal://example.com/calendar.ics") || IcsCalendarSource.ValidUrl("http://example.com/calendar.ics") || IcsCalendarSource.ValidUrl("file:///secret.ics"))throw new Exception("Subscription transport validation failed.");
        var json=AgendaData.Json().Serialize(new AgendaSnapshot {Events=data.Events});
        if(JsonCalendarSource.Parse(json).Events.Count!=5)throw new Exception("Agent JSON roundtrip failed.");
        bool rejected=false;try{JsonCalendarSource.Parse("{\"Events\":[{\"Id\":\"a\",\"Title\":\"test\",\"Start\":\"2026-12-03T09:00:00\",\"End\":\"2026-12-03T10:00:00\"}]}");}catch(FormatException){rejected=true;}
        if(!rejected)throw new Exception("Agent JSON must require explicit time zones.");
    }
}
