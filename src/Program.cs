using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Windows.Forms;

static class Program {
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        try {
            if(args.Length>0){
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
                Console.SetError(new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true});
            }
            if(args.Length==1 && args[0]=="--self-test") return SelfTest();
            if(args.Length==2 && args[0]=="--configure") {var settings=AgendaData.Json().Deserialize<SourceSettings>(File.ReadAllText(args[1]));if(settings==null)throw new FormatException("配置为空。");settings.Save();Console.WriteLine("{\"ok\":true}");return 0;}
            if(args.Length==1 && args[0]=="--setup") {using(var dialog=new ConnectionForm())Application.Run(dialog);return 0;}
            if(args.Length==1 && args[0]=="--doctor") {var report=CalendarSources.Doctor().GetAwaiter().GetResult();Console.WriteLine(AgendaData.Json().Serialize(report));return report["state"].ToString()=="ready"?0:2;}
            if(args.Length==1 && args[0]=="--sync") {
                var data=AgendaData.Refresh().GetAwaiter().GetResult();Console.WriteLine(AgendaData.Json().Serialize(new {ok=true,eventCount=data.Events.Count,fetchedAt=data.FetchedAt}));return 0;
            }
            if(args.Length==2 && (args[0]=="--render" || args[0]=="--render-expanded" || args[0]=="--render-demo" || args[0]=="--render-demo-expanded")) {
                using(var form=new TimelineForm(args[0].StartsWith("--render-demo")?DemoData():AgendaData.ReadCache(),true)) {
                if(args[0].StartsWith("--render-demo"))form.PreviewScale(2);
                if(args[0]=="--render-expanded" || args[0]=="--render-demo-expanded")form.ActivateAt(new PointF(100,12),false);
                using(var bitmap=form.RenderFrame()) {
                    bitmap.Save(Path.GetFullPath(args[1]),System.Drawing.Imaging.ImageFormat.Png);
                }} return 0;
            }
            if(args.Length==1 && args[0]=="--help"){Console.WriteLine("AgendaBar [--setup | --configure FILE | --doctor | --sync | --demo | --self-test | --render FILE | --render-expanded FILE | --render-demo FILE]");return 0;}
            if(args.Length==1 && args[0]=="--demo"){Application.Run(new TimelineForm(DemoData(),true));return 0;}
            if(args.Length!=0)return 2;
            using(var mutex=new Mutex(false,@"Local\AgendaBar")) {
                bool owned;try{owned=mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                if(!owned){MessageBox.Show("日程悬浮条已在运行。","AgendaBar");return 2;}
                try{Application.Run(new TimelineForm());}finally{mutex.ReleaseMutex();}
            }
            return 0;
        } catch(Exception e){if(args.Length>0)Console.Error.WriteLine(args[0]=="--self-test"?e.ToString():AgendaData.Json().Serialize(new {ok=false,error=e.Message}));else MessageBox.Show(e.Message,"AgendaBar");return 1;}
    }
    internal static AgendaSnapshot DemoData(){
        var now=AgendaData.Now;
        return new AgendaSnapshot {FetchedAt=now.ToString("o"),Events=new System.Collections.Generic.List<CalendarEvent>{
            new CalendarEvent {Id="demo-1",Title="项目讨论",Start=now.AddMinutes(20).ToString("o"),End=now.AddMinutes(80).ToString("o"),Location="会议室 A"},
            new CalendarEvent {Id="demo-2",Title="设计评审",Start=now.AddMinutes(45).ToString("o"),End=now.AddMinutes(100).ToString("o"),Location="线上会议"},
            new CalendarEvent {Id="demo-3",Title="专注时间",Start=now.AddHours(3).ToString("o"),End=now.AddHours(4).ToString("o")}
        }};
    }
    static int SelfTest() {
        SourceTests.Run();
        var quoted=LarkConnection.Quote("a\"b\\");
        if(quoted!="\"a\\\"b\\\\\"")throw new Exception("Windows argument escaping failed.");
        const string input="{\"ok\":true,\"data\":[{\"event_id\":\"a\",\"summary\":\"one\",\"start_time\":{\"datetime\":\"2026-12-03T13:00:00+08:00\"},\"end_time\":{\"datetime\":\"2026-12-03T15:00:00+08:00\"}},{\"event_id\":\"b\",\"summary\":\"two\",\"start_time\":{\"datetime\":\"2026-12-03T14:00:00+08:00\"},\"end_time\":{\"datetime\":\"2026-12-03T16:00:00+08:00\"}},{\"event_id\":\"c\",\"summary\":\"three\",\"start_time\":{\"datetime\":\"2026-12-03T14:00:00+08:00\"},\"end_time\":{\"datetime\":\"2026-12-03T15:00:00+08:00\"}},{\"event_id\":\"day\",\"summary\":\"day\",\"start_time\":{\"date\":\"2026-12-03\"},\"end_time\":{\"date\":\"2026-12-03\"}}]}";
        var data=AgendaData.Parse(input);
        var begin=new DateTimeOffset(2026,12,3,12,0,0,TimeSpan.FromHours(8));
        var placed=AgendaData.Place(data.Events,begin,begin.AddHours(6));
        if(placed.Count!=3 || placed.Select(p=>p.Lane).Distinct().Count()!=3)throw new Exception("Overlapping events must occupy three lanes.");
        if(data.Events.Single(e=>e.AllDay).Ends-data.Events.Single(e=>e.AllDay).Begins!=TimeSpan.FromDays(1))throw new Exception("All-day conversion failed.");
        placed=AgendaData.Place(data.Events,begin.AddHours(2.5),begin.AddHours(3));
        if(placed.Any(p=>p.Left<0 || p.Right>1) || placed.Count!=3)throw new Exception("Clipping failed.");
        bool rejected=false;try{AgendaData.Parse("{\"ok\":false}");}catch(InvalidOperationException){rejected=true;}
        if(!rejected)throw new Exception("Failed sync must not be treated as an empty calendar.");
        // Interaction fixture uses relative dates so the test remains valid after today.
        var live=new AgendaSnapshot {FetchedAt=AgendaData.Now.ToString("o"),Events=data.Events.Where(ev=>!ev.AllDay).ToList()};
        foreach(var ev in live.Events){ev.Start=AgendaData.Now.AddMinutes(10).ToString("o");ev.End=AgendaData.Now.AddHours(1).ToString("o");}
        using(var form=new TimelineForm(live,true)){
            form.ActivateAt(new PointF(100,12),false);
            if(!form.DetailsOpen || form.Height<=58 || form.Width!=320)throw new Exception("Click must expand inline details.");
            using(var bitmap=form.RenderFrame()){
                if(bitmap.GetPixel(0,0).A!=0)throw new Exception("Window corners must be fully transparent.");
                int partial=0;
                for(int y=0;y<12;y++)for(int x=0;x<12;x++){int alpha=bitmap.GetPixel(x,y).A;if(alpha>0 && alpha<150)partial++;}
                if(partial<5)throw new Exception("Rounded edges require smooth alpha coverage.");
                int background=bitmap.GetPixel(160,60).A;
                if(background<225 || background>235)throw new Exception("Glass opacity must remain approximately 90 percent.");
            }
            form.ActivateAt(new PointF(100,12),false);
            if(form.DetailsOpen || form.Height!=58)throw new Exception("Repeated click must collapse details.");
            form.ActivateAt(new PointF(100,12),false);
            form.ActivateAt(new PointF(300,74),false);
            if(form.DetailsOpen)throw new Exception("Curtain close button failed.");
            form.ActivateAt(new PointF(303,13),false);
            if(form.DetailsOpen)throw new Exception("Navigation must not open details.");
        }
        Console.WriteLine("SelfTest=PASS (ICS recurrence, time zones, all-day, JSON, source isolation, overlap, all-day, clipping, failed response, inline details, collapse, navigation, alpha edges, 90 percent glass opacity, rendering)");return 0;
    }
}
