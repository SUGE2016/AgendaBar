using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class ConnectionForm : Form {
    readonly ComboBox provider=new ComboBox {Left=22,Top=60,Width=426,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly Label status=new Label {Left=22,Top=101,Width=426,Height=65};
    readonly TextBox location=new TextBox {Left=22,Top=174,Width=338};
    readonly Button browse=new Button {Text="选择文件",Left=368,Top=171,Width=80,Height=28};
    readonly CheckBox show=new CheckBox {Text="显示链接",Left=368,Top=174,Width=85};
    readonly Button connect=new Button {Text="连接",Left=22,Top=218,Width=132,Height=34};
    readonly Button check=new Button {Text="检查连接",Left=169,Top=218,Width=132,Height=34};
    readonly Button done=new Button {Text="完成",Left=316,Top=218,Width=132,Height=34};
    readonly TextBox path=new TextBox {Left=105,Top=20,Width=290};
    readonly TextBox profile=new TextBox {Left=105,Top=57,Width=290};
    readonly TextBox calendar=new TextBox {Left=105,Top=94,Width=290};
    readonly GroupBox advanced=new GroupBox {Text="飞书高级设置",Left=22,Top=296,Width=426,Height=139,Visible=false};
    readonly CheckBox expand=new CheckBox {Text="飞书高级设置",Left=22,Top=268,Width=140};
    readonly LinkLabel reauthorize=new LinkLabel {Text="重新授权",Left=358,Top=270,Width=90};
    readonly string[] kinds={"ics-url","ics-file","feishu","json-file"};
    bool busy;
    string Kind {get {return kinds[Math.Max(0,provider.SelectedIndex)];}}
    public ConnectionForm(){
        Icon=AppIcon.Load();Text="AgendaBar · 日历源";ClientSize=new Size(470,300);FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;MinimizeBox=false;StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft YaHei UI",9);BackColor=Color.FromArgb(245,247,250);
        var title=new Label {Text="选择你的日历源",Font=new Font(Font.FontFamily,14,FontStyle.Bold),Left=22,Top=20,Width=426,Height=34};
        provider.Items.AddRange(new object[]{"ICS 订阅 · Google / Outlook / Apple 等","本地 ICS 文件","飞书日历","Agent / 自定义 JSON 文件"});
        expand.CheckedChanged+=(s,e)=>{advanced.Visible=expand.Checked && Kind=="feishu";ClientSize=new Size(470,advanced.Visible?457:300);};
        provider.SelectedIndexChanged+=(s,e)=>UpdateProvider();
        show.CheckedChanged+=(s,e)=>location.UseSystemPasswordChar=Kind=="ics-url" && !show.Checked;
        browse.Click+=(s,e)=>{using(var dialog=new OpenFileDialog {Filter=Kind=="json-file"?"JSON 日历|*.json":"ICS 日历|*.ics",CheckFileExists=true})if(dialog.ShowDialog(this)==DialogResult.OK)location.Text=dialog.FileName;};
        reauthorize.LinkClicked+=async(s,e)=>await Work(()=>Connect(true));
        advanced.Controls.AddRange(new Control[]{new Label {Text="组件路径",Left=12,Top=24,Width=85},path,new Label {Text="账户配置名",Left=12,Top=61,Width=85},profile,new Label {Text="日历 ID",Left=12,Top=98,Width=85},calendar});
        Controls.AddRange(new Control[]{title,provider,status,location,browse,show,connect,check,done,expand,reauthorize,advanced});
        try{var settings=SourceSettings.Load();path.Text=settings.CliPath;profile.Text=settings.Profile;calendar.Text=settings.CalendarId;location.Text=settings.Location;provider.SelectedIndex=Array.IndexOf(kinds,settings.Provider);}catch{calendar.Text="primary";provider.SelectedIndex=0;}
        if(provider.SelectedIndex<0 || (!File.Exists(Path.Combine(AgendaData.Folder,"settings.json")) && LarkConnection.FindCli()==null))provider.SelectedIndex=0;
        connect.Click+=async(s,e)=>await Work(()=>Connect(false));
        check.Click+=async(s,e)=>await Work(Check);
        done.Click+=(s,e)=>{try{Save();DialogResult=DialogResult.OK;Close();}catch(Exception error){status.Text=error.Message;}};
        FormClosing+=(s,e)=>{if(busy){e.Cancel=true;status.Text="请先完成或关闭授权窗口，等待当前连接结束。";}};
    }
    void UpdateProvider(){
        bool feishu=Kind=="feishu";location.Visible=!feishu;browse.Visible=Kind=="ics-file"||Kind=="json-file";show.Visible=Kind=="ics-url";
        location.UseSystemPasswordChar=Kind=="ics-url"&&!show.Checked;expand.Visible=reauthorize.Visible=feishu;advanced.Visible=feishu&&expand.Checked;
        ClientSize=new Size(470,advanced.Visible?457:300);
        status.Text=feishu?"默认显示“我的日历”。复用本机飞书登录；首次使用按官方授权窗口提示操作。":Kind=="ics-url"?"粘贴日历服务提供的 ICS 订阅链接。链接保存在本机，不用填写账号密码。":Kind=="ics-file"?"选择导出的 .ics 文件。每五分钟重新读取，文件更新后日程自动刷新。":"选择由 Agent 或同步脚本维护的 JSON 日历文件。格式见 docs/AGENT.md。";
    }
    void Save(){new SourceSettings {Provider=Kind,Location=location.Text.Trim(),CliPath=path.Text.Trim(),Profile=profile.Text.Trim(),CalendarId=calendar.Text.Trim()}.Save();}
    async Task Work(Func<Task> action){
        if(busy)return;busy=true;connect.Enabled=check.Enabled=done.Enabled=advanced.Enabled=provider.Enabled=location.Enabled=browse.Enabled=false;
        try{Save();await action();}catch(Exception error){status.Text=error.Message;}
        finally{busy=false;connect.Enabled=check.Enabled=done.Enabled=advanced.Enabled=provider.Enabled=location.Enabled=browse.Enabled=true;}
    }
    async Task Connect(bool force){
        if(Kind=="feishu"){
            if(LarkConnection.FindCli()==null){status.Text="正在下载飞书官方连接组件并校验…";await LarkConnection.Install();}
            var diagnosis=await LarkConnection.Doctor();string state=diagnosis["state"].ToString();
            if(state=="needs_setup"){
                status.Text="请在飞书官方窗口中配置应用，完成后继续日历授权。";
                await LarkConnection.Interactive("config init --new");
            }
            if(force || state!="ready"){
                status.Text="请在飞书官方窗口或浏览器中完成只读日历授权。";
                await LarkConnection.Interactive("auth login --scope "+LarkConnection.Quote(LarkConnection.ReadScopes));
            }
        }
        await Check();
    }
    async Task Check(){
        status.Text="正在读取日历，检查连接…";
        var snapshot=await AgendaData.Refresh();
        status.Text="已连接：共 "+snapshot.Events.Count+" 项日程。点击“完成”显示悬浮条。";
    }
}
