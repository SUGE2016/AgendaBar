using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

sealed class SourceSettings {
    public string Provider {get;set;}
    public string Location {get;set;}
    public string CliPath {get;set;}
    public string Profile {get;set;}
    public string CalendarId {get;set;}
    public SourceSettings(){Provider="feishu";Location="";CliPath="";Profile="";CalendarId="primary";}
    static string FileName {get {return Path.Combine(AgendaData.Folder,"settings.json");}}
    public static SourceSettings Load(){
        if(!File.Exists(FileName))return new SourceSettings();
        try{return AgendaData.Json().Deserialize<SourceSettings>(File.ReadAllText(FileName)) ?? new SourceSettings();}
        catch{throw new InvalidOperationException("日历配置无法读取，请在连接设置中重新保存。");}
    }
    public void Save(){
        if(Provider!="feishu" && Provider!="ics-url" && Provider!="ics-file" && Provider!="json-file")throw new InvalidOperationException("请选择支持的日历源。");
        if(Provider=="ics-url" && !IcsCalendarSource.ValidUrl(Location))throw new InvalidOperationException("请输入 HTTPS 或 webcal 订阅链接。");
        if((Provider=="ics-file" || Provider=="json-file") && !File.Exists(Location))throw new InvalidOperationException("请选择存在的日历文件。");
        if(string.IsNullOrWhiteSpace(CalendarId))CalendarId="primary";
        if(Provider=="feishu" && !string.IsNullOrWhiteSpace(CliPath) && (!File.Exists(CliPath) || Path.GetExtension(CliPath).ToLowerInvariant()!=".exe"))throw new InvalidOperationException("请选择有效的 lark-cli.exe。");
        Directory.CreateDirectory(AgendaData.Folder);
        File.WriteAllText(FileName+".tmp",AgendaData.Json().Serialize(this),new UTF8Encoding(false));
        if(File.Exists(FileName))File.Replace(FileName+".tmp",FileName,null);else File.Move(FileName+".tmp",FileName);
    }
    public string CacheSuffix {
        get {
            if(Provider=="feishu" && string.IsNullOrEmpty(Profile) && (string.IsNullOrEmpty(CalendarId)||CalendarId=="primary") && string.IsNullOrEmpty(CliPath))return "";
            using(var hash=SHA256.Create())return "-"+BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes((Provider??"feishu")+"|"+(Location??"")+"|"+(Profile??"")+"|"+(CalendarId??"primary")+"|"+(CliPath??"")))).Replace("-","").Substring(0,16);
        }
    }
}
sealed class CliResult {public int ExitCode;public string Output,Error;}
static class LarkConnection {
    internal const string Version="1.0.95";
    internal const string ArchiveHash="f2d5c3d6316b19ceec0996871ca4cff89541b82ed0d90220b3643ee0e84890a8";
    internal const string ReadScopes="calendar:calendar:readonly calendar:calendar.event:read";
    internal static string FindCli(SourceSettings settings=null){
        settings=settings??SourceSettings.Load();
        if(!string.IsNullOrEmpty(settings.CliPath))return File.Exists(settings.CliPath)?settings.CliPath:null;
        var candidates=new[]{Environment.GetEnvironmentVariable("LARK_CLI_PATH"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","lark-cli.exe"),
            Path.Combine(AgendaData.Folder,"tools","lark-cli.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm","node_modules","@larksuite","cli","bin","lark-cli.exe")};
        return candidates.FirstOrDefault(path=>!string.IsNullOrEmpty(path) && File.Exists(path));
    }
    internal static string Quote(string value){
        var b=new StringBuilder("\"");int slashes=0;
        foreach(char c in value??""){
            if(c=='\\'){slashes++;continue;}
            if(c=='"'){b.Append('\\',slashes*2+1);b.Append(c);}else{b.Append('\\',slashes);b.Append(c);}slashes=0;
        }
        b.Append('\\',slashes*2);return b.Append('"').ToString();
    }
    static string Arguments(string args,SourceSettings settings){return string.IsNullOrEmpty(settings.Profile)?args:"--profile "+Quote(settings.Profile)+" "+args;}
    internal static async Task<CliResult> Run(string args,int timeout=45000,SourceSettings settings=null){
        settings=settings??SourceSettings.Load();string cli=FindCli(settings);
        if(cli==null)throw new FileNotFoundException("请先点击“连接飞书”，安装连接组件。");
        Directory.CreateDirectory(AgendaData.Folder);
        var info=new ProcessStartInfo(cli,Arguments(args,settings)){WorkingDirectory=AgendaData.Folder,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        info.EnvironmentVariables["LARKSUITE_CLI_NO_UPDATE_NOTIFIER"]="1";info.EnvironmentVariables["LARKSUITE_CLI_NO_SKILLS_NOTIFIER"]="1";
        using(var process=Process.Start(info)){
            var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();var wait=Task.Run(()=>process.WaitForExit());
            if(await Task.WhenAny(wait,Task.Delay(timeout))!=wait){try{process.Kill();}catch{}await Task.WhenAll(output,error);throw new TimeoutException("飞书连接超时，请检查网络后重试。");}
            return new CliResult {ExitCode=process.ExitCode,Output=await output,Error=await error};
        }
    }
    internal static async Task Interactive(string args){
        var settings=SourceSettings.Load();var cli=FindCli(settings);if(cli==null)throw new FileNotFoundException("未找到飞书连接组件。");
        Directory.CreateDirectory(AgendaData.Folder);
        using(var process=Process.Start(new ProcessStartInfo(cli,Arguments(args,settings)){UseShellExecute=true,WorkingDirectory=AgendaData.Folder})){
            await Task.Run(()=>process.WaitForExit());
            if(process.ExitCode!=0)throw new InvalidOperationException("飞书配置或授权未完成，可重新点击连接。");
        }
    }
    static Dictionary<string,object> Map(object value){return value as Dictionary<string,object> ?? new Dictionary<string,object>();}
    static object Get(Dictionary<string,object> data,string key){object value;return data.TryGetValue(key,out value)?value:null;}
    internal static async Task<Dictionary<string,object>> Doctor(){
        var settings=SourceSettings.Load();string cli=FindCli(settings);
        var report=new Dictionary<string,object>{{"provider","feishu"},{"state","component_missing"},{"cliPath",cli},{"profile",settings.Profile??""},{"calendarId",settings.CalendarId??"primary"},{"verified",false}};
        if(cli==null)return report;
        var result=await Run("auth status --json",15000,settings);
        if(result.ExitCode!=0){report["state"]="needs_setup";return report;}
        var root=AgendaData.Json().Deserialize<Dictionary<string,object>>(result.Output);
        var user=Map(Get(Map(Get(root,"identities")),"user"));
        string status=Convert.ToString(Get(user,"status")),token=Convert.ToString(Get(user,"tokenStatus"));
        report["userStatus"]=status;report["tokenStatus"]=token;
        report["state"]=string.IsNullOrEmpty(Convert.ToString(Get(root,"appId")))?"needs_setup":(status=="logged_in" || status=="authenticated" || token=="valid" || token=="needs_refresh")?"ready":"needs_login";
        return report;
    }
    internal static async Task Install(){
        Directory.CreateDirectory(AgendaData.Folder);
        string temp=Path.Combine(AgendaData.Folder,"lark-"+Guid.NewGuid().ToString("N")+".zip");
        string target=Path.Combine(AgendaData.Folder,"tools");Directory.CreateDirectory(target);
        try{
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            using(var client=new WebClient())await client.DownloadFileTaskAsync(new Uri("https://github.com/larksuite/cli/releases/download/v"+Version+"/lark-cli-"+Version+"-windows-amd64.zip"),temp);
            using(var stream=File.OpenRead(temp))using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!=ArchiveHash)throw new InvalidOperationException("连接组件校验失败，请重试。");
            using(var archive=ZipFile.OpenRead(temp)){
                var executable=archive.Entries.Single(e=>e.Name=="lark-cli.exe");
                executable.ExtractToFile(Path.Combine(target,"lark-cli.exe"),true);
                foreach(var entry in archive.Entries.Where(e=>e.Name.StartsWith("LICENSE",StringComparison.OrdinalIgnoreCase)))entry.ExtractToFile(Path.Combine(target,entry.Name),true);
            }
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
