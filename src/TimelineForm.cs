using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class Hit {
    public RectangleF Bounds;
    public CalendarEvent Event;
}
sealed class TimelineForm : Form {
    readonly Timer curtain=new Timer {Interval=15};
    readonly Timer clock=new Timer {Interval=1000};
    readonly Timer sync=new Timer {Interval=300000};
    readonly ToolTip tip=new ToolTip {InitialDelay=220,AutoPopDelay=12000,ReshowDelay=100};
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly List<Hit> hits=new List<Hit>();
    readonly Color muted=Color.FromArgb(140,151,168),ink=Color.FromArgb(230,235,243),cyan=Color.FromArgb(102,214,224);
    readonly Color[] colors={Color.FromArgb(90,191,211),Color.FromArgb(154,140,228),Color.FromArgb(220,169,102),Color.FromArgb(116,197,163)};
    AgendaSnapshot snapshot;
    string error="",hoverKey="";
    bool refreshing,pressed,dragging,frameQueued;
    int shiftHours,spanHours=8;
    float scale=1;
    Point dragScreen,dragWindow;
    PointF glassPointer=new PointF(-1,-1);

    const float WidthUnits=320, BarHeight=58;
    float heightUnits=BarHeight,targetHeight=BarHeight,detailScroll,detailContentHeight;
    CalendarEvent[] details=new CalendarEvent[0];
    string detailKey="";
    readonly RectangleF previous=new RectangleF(254,3,19,20),current=new RectangleF(274,3,19,20),next=new RectangleF(294,3,19,20);
    internal void PreviewScale(float value){scale=value;UpdateLayout();}
    internal bool DetailsOpen {get {return details.Length>0;}}
    const float DetailTop=91, DetailBottom=12;
    float DetailViewport {get {return Math.Max(1,targetHeight-DetailTop-DetailBottom);}}
    public TimelineForm(AgendaSnapshot initial=null,bool preview=false) {
        snapshot=initial ?? AgendaData.ReadCache();
        Icon=AppIcon.Load();Text="日程 · AgendaBar"; AccessibleName="横向日程时间轴";
        FormBorderStyle=FormBorderStyle.None; AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(320,58); BackColor=Color.FromArgb(20,25,35); DoubleBuffered=true;
        ShowInTaskbar=false; TopMost=true; StartPosition=FormStartPosition.Manual;
        var connection=new ToolStripMenuItem("日历源设置…");connection.Click+=async(s,e)=>{
            using(var dialog=new ConnectionForm())dialog.ShowDialog(this);
            snapshot=AgendaData.ReadCache();await RefreshAgenda();
        };
        var refresh=new ToolStripMenuItem("刷新日程"); refresh.Click+=async(s,e)=>await RefreshAgenda();
        var currentMenu=new ToolStripMenuItem("回到现在");currentMenu.Click+=(s,e)=>{CloseDetails();shiftHours=0;UpdateLayout();Invalidate();};
        var duration=new ToolStripMenuItem("时间范围");
        foreach(int hours in new[]{6,8,12}) {int selected=hours;var item=new ToolStripMenuItem(hours+" 小时");item.Click+=(s,e)=>{CloseDetails();spanHours=selected;UpdateLayout();Invalidate();};duration.DropDownItems.Add(item);}
        var top=new ToolStripMenuItem("始终置顶") {Checked=true,CheckOnClick=true};top.CheckedChanged+=(s,e)=>TopMost=top.Checked;
        var exit=new ToolStripMenuItem("退出");exit.Click+=(s,e)=>Close();
        var earlier=new ToolStripMenuItem("上一时段");earlier.Click+=(s,e)=>Browse(-spanHours/2);
        var later=new ToolStripMenuItem("下一时段");later.Click+=(s,e)=>Browse(spanHours/2);
        menu.Items.AddRange(new ToolStripItem[]{connection,refresh,currentMenu,earlier,later,duration,top,new ToolStripSeparator(),exit});ContextMenuStrip=menu;
        clock.Tick+=(s,e)=>{UpdateLayout();Invalidate();};
        curtain.Tick+=(s,e)=>{
            float gap=targetHeight-heightUnits;
            heightUnits=Math.Abs(gap)<1?targetHeight:heightUnits+gap*.3f;
            UpdateLayout();Invalidate();
            if(heightUnits==targetHeight)curtain.Stop();
        };
        sync.Tick+=async(s,e)=>await RefreshAgenda();
        Shown+=async(s,e)=>{
            using(var graphics=CreateGraphics()) scale=graphics.DpiX/96f;
            UpdateLayout();
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(int)(312*scale));
            RestorePosition();clock.Start();
            if(!preview) {
                sync.Start();await RefreshAgenda();
                if(snapshot==null && error.Length>0)using(var dialog=new ConnectionForm()){
                    if(dialog.ShowDialog(this)==DialogResult.OK)await RefreshAgenda();
                }
            }
        };
        FormClosed+=(s,e)=>{if(!preview) SavePosition();};
        UpdateLayout();
    }
    IEnumerable<CalendarEvent> CalendarEvents {get {return snapshot==null || snapshot.Events==null ? Enumerable.Empty<CalendarEvent>() : snapshot.Events;}}
    DateTimeOffset Begin {
        get {var now=AgendaData.Now;return new DateTimeOffset(now.Year,now.Month,now.Day,now.Hour,0,0,now.Offset).AddHours(shiftHours);}
    }
    async Task RefreshAgenda() {
        if(refreshing) return;refreshing=true;Invalidate();
        try {var received=await AgendaData.Refresh();if(IsDisposed)return;snapshot=received;error="";}
        catch(Exception e) {if(IsDisposed)return;error=e.Message;}
        finally {refreshing=false;if(!IsDisposed){UpdateLayout();Invalidate();}}
    }
    void UpdateLayout() {
        var size=new Size((int)Math.Round(WidthUnits*scale),(int)Math.Round(heightUnits*scale));
        if(ClientSize!=size) ClientSize=size;
    }
    static GraphicsPath Round(RectangleF r,float radius) {
        var path=new GraphicsPath();float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    // TOOLWINDOW keeps the widget out of the taskbar and Alt+Tab; retain per-pixel alpha.
    protected override CreateParams CreateParams {get {var cp=base.CreateParams;cp.ExStyle=(cp.ExStyle|0x80000|0x80)&~0x40000;return cp;}}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);QueueFrame();}
    protected override void OnShown(EventArgs e){base.OnShown(e);QueueFrame();}
    protected override void OnInvalidated(InvalidateEventArgs e){base.OnInvalidated(e);QueueFrame();}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){QueueFrame();}
    void QueueFrame(){
        if(frameQueued || !Visible || !IsHandleCreated || IsDisposed)return;
        frameQueued=true;
        BeginInvoke((Action)(()=>{
            frameQueued=false;if(IsDisposed || !Visible)return;
            using(var frame=RenderFrame())LayeredSurface.Present(Handle,Location,frame);
        }));
    }
    internal Bitmap RenderFrame(){
        int width=Math.Max(1,ClientSize.Width),height=Math.Max(1,ClientSize.Height);
        var frame=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
        // Supersample only the glass outline; text remains sharp at native resolution.
        using(var glass=new Bitmap(width*2,height*2,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(glass)){
                g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(width/WidthUnits*2,width/WidthUnits*2);DrawGlass(g);
            }
            using(var g=Graphics.FromImage(frame))using(var attributes=new ImageAttributes()){
                g.Clear(Color.Transparent);g.CompositingMode=CompositingMode.SourceCopy;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                var opacity=new ColorMatrix();opacity.Matrix33=.90f;attributes.SetColorMatrix(opacity);
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(glass,new Rectangle(0,0,width,height),0,0,glass.Width,glass.Height,GraphicsUnit.Pixel,attributes);
            }
        }
        using(var g=Graphics.FromImage(frame)){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(width/WidthUnits,width/WidthUnits);DrawContent(g);
        }
        return frame;
    }
    static void TextAt(Graphics g,string text,float size,Color color,RectangleF bounds,bool bold=false,StringAlignment alignment=StringAlignment.Near) {
        using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))
        using(var format=new StringFormat {Alignment=alignment,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(text,font,brush,bounds,format);
    }
    void DrawContent(Graphics g) {
        var now=AgendaData.Now;var begin=Begin;var end=begin.AddHours(spanHours);
        var upcoming=CalendarEvents.Where(ev=>!ev.AllDay && ev.Ends>now).OrderBy(ev=>ev.Begins).FirstOrDefault();
        string date=begin.Date==now.Date?"今天":begin.ToString("MM/dd");
        string heading=date;
        if(upcoming!=null) {
            var delta=upcoming.Begins-now;
            string remaining=delta.TotalSeconds<=0?"进行中":delta.TotalMinutes<60?Math.Ceiling(delta.TotalMinutes)+"分钟后":delta.TotalHours<24?((int)delta.TotalHours)+"小时"+delta.Minutes+"分后":upcoming.Begins.ToString("MM/dd HH:mm");
            heading=shiftHours==0?upcoming.Title+" · "+remaining:date+" · "+begin.ToString("HH:mm")+"–"+end.ToString("HH:mm");
        } else heading=date+" · "+(snapshot==null?(error.Length>0?"右键选择日历源":"读取日程中"):"近期暂无日程");
        var allDay=CalendarEvents.Where(ev=>ev.AllDay && ev.Begins<end && ev.Ends>begin).ToArray();
        if(allDay.Length>0)heading+="  ·  全天："+string.Join(" / ",allDay.Select(ev=>ev.Title));
        TextAt(g,heading,12,Color.FromArgb(247,250,255),new RectangleF(12,3,237,20),true);
        using(var statusBrush=new SolidBrush(error.Length>0?Color.FromArgb(227,181,107):refreshing?muted:cyan))g.FillEllipse(statusBrush,5,12,3,3);
        DrawNavigation(g);
        const float left=20,width=280,top=35,band=18;
        for(int hour=0;hour<=spanHours;hour+=2) {
            float x=left+hour*width/spanHours;
            using(var line=new Pen(Color.FromArgb(48,59,76)))g.DrawLine(line,x,34,x,53);
            TextAt(g,begin.AddHours(hour).ToString("HH:mm"),8.5f,muted,new RectangleF(x-20,21,40,12),false,StringAlignment.Center);
        }
        hits.Clear();var placed=AgendaData.Place(CalendarEvents,begin,end);
        int lanes=placed.Count==0?1:placed.Max(p=>p.Lane)+1;
        float row=band/lanes;
        foreach(var p in placed) {
            var bounds=new RectangleF(left+(float)p.Left*width,top+p.Lane*row,Math.Max(2,(float)(p.Right-p.Left)*width-1),Math.Max(.5f,row-1));
            int hash=17;foreach(char c in p.Event.Id ?? p.Event.Title) hash=unchecked(hash*31+c);
            var color=colors[(hash&int.MaxValue)%colors.Length];
            bool active=p.Event.Begins<=now && p.Event.Ends>now;
            using(var shape=Round(bounds,Math.Min(3,bounds.Height/2)))
            using(var fill=new SolidBrush(Color.FromArgb(active?245:220,color)))g.FillPath(fill,shape);
            hits.Add(new Hit {Bounds=bounds,Event=p.Event});
        }
        if(placed.Count==0)TextAt(g,snapshot==null?"选择日历源…":"这段时间空闲",9,muted,new RectangleF(20,35,280,18),false,StringAlignment.Center);
        if(now>=begin && now<end) {
            float currentX=left+(float)((now-begin).TotalHours/spanHours)*width;
            using(var pen=new Pen(Color.FromArgb(245,126,121),1.2f))g.DrawLine(pen,currentX,34,currentX,54);
            using(var brush=new SolidBrush(Color.FromArgb(245,126,121)))g.FillEllipse(brush,currentX-2,32,4,4);
        }
        DrawDetails(g);
    }
    void DrawGlass(Graphics g){
        var full=new RectangleF(0,0,WidthUnits,heightUnits);
        using(var shape=Round(new RectangleF(.5f,.5f,WidthUnits-1,heightUnits-1),12)) {
            using(var surface=new LinearGradientBrush(full,Color.FromArgb(29,39,53),Color.FromArgb(18,25,38),90f))g.FillPath(surface,shape);
            var saved=g.Save();g.SetClip(shape);
            Glow(g,new RectangleF(-85,-72,370,128),Color.FromArgb(40,163,227,245));
            Glow(g,new RectangleF(180,-36,230,115),Color.FromArgb(26,174,161,238));
            using(var highlight=new LinearGradientBrush(new RectangleF(0,0,WidthUnits,28),Color.FromArgb(12,255,255,255),Color.FromArgb(0,255,255,255),90f))g.FillRectangle(highlight,0,0,WidthUnits,28);
            if(glassPointer.X>=0)Glow(g,new RectangleF(glassPointer.X-55,glassPointer.Y-35,110,70),Color.FromArgb(24,210,242,255));
            g.Restore(saved);
            using(var edge=new LinearGradientBrush(full,Color.FromArgb(150,201,223,239),Color.FromArgb(55,113,144,173),100f))
            using(var pen=new Pen(edge,1))g.DrawPath(pen,shape);
            using(var inner=Round(new RectangleF(1.5f,1.5f,WidthUnits-3,heightUnits-3),11))
            using(var pen=new Pen(Color.FromArgb(20,235,247,255),.7f))g.DrawPath(pen,inner);
        }
    }
    static void Glow(Graphics g,RectangleF bounds,Color color){
        using(var path=new GraphicsPath()){
            path.AddEllipse(bounds);
            using(var glow=new PathGradientBrush(path)){glow.CenterColor=color;glow.SurroundColors=new[]{Color.FromArgb(0,color)};g.FillPath(glow,path);}
        }
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);glassPointer=new PointF(-1,-1);Invalidate();}
    void Browse(int hours){CloseDetails();shiftHours=Math.Max(-24,Math.Min(24*6,shiftHours+hours));Invalidate();}
    PointF Logical(Point point) {return new PointF(point.X/(ClientSize.Width/WidthUnits),point.Y/(ClientSize.Width/WidthUnits));}
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left || Logical(e.Location).Y>=DetailTop)return;
        pressed=true;dragging=false;dragScreen=Cursor.Position;dragWindow=Location;Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if(pressed) {
            var p=Cursor.Position;int dx=p.X-dragScreen.X,dy=p.Y-dragScreen.Y;
            if(Math.Abs(dx)>4 || Math.Abs(dy)>4)dragging=true;
            if(dragging){Location=new Point(dragWindow.X+dx,dragWindow.Y+dy);return;}
        }
        var logical=Logical(e.Location);
        glassPointer=logical.Y<BarHeight?logical:new PointF(-1,-1);Invalidate();
        Cursor=logical.Y<BarHeight || logical.Y<DetailTop?Cursors.Hand:Cursors.Default;
        string key=previous.Contains(logical)?"previous":current.Contains(logical)?"current":next.Contains(logical)?"next":logical.Y<BarHeight?"header":"";
        if(key!=hoverKey){
            hoverKey=key;
            string status=error.Length>0?error:snapshot==null?"正在读取日程":"日程 · "+DateTimeOffset.Parse(snapshot.FetchedAt).ToString("HH:mm")+" 更新";
            tip.SetToolTip(this,key=="previous"?"上一时段":key=="current"?"回到当前":key=="next"?"下一时段":key=="header"?status+"\n点击展开日程 · 拖动移动":"");
        }
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);if(e.Button!=MouseButtons.Left||!pressed)return;pressed=false;Capture=false;
        if(dragging){KeepOnScreen();return;}
        ActivateAt(Logical(e.Location));
    }
    internal void ActivateAt(PointF point,bool animate=true) {
        if(previous.Contains(point)){Browse(-spanHours/2);return;}
        if(next.Contains(point)){Browse(spanHours/2);return;}
        if(current.Contains(point)){CloseDetails();shiftHours=0;Invalidate();return;}
        if(point.Y>=BarHeight){if(point.Y<DetailTop)CloseDetails(animate);return;}
        var nearby=hits.Where(h=>point.Y>=33 && point.X>=h.Bounds.Left && point.X<=h.Bounds.Right).Select(h=>h.Event).ToArray();
        var now=AgendaData.Now;
        var chosen=nearby.Length>0?nearby:CalendarEvents.Where(ev=>ev.Begins<Begin.AddHours(spanHours) && ev.Ends>Begin).OrderBy(ev=>ev.Begins).ToArray();
        if(chosen.Length==0)chosen=CalendarEvents.Where(ev=>ev.Ends>now).OrderBy(ev=>ev.Begins).Take(6).ToArray();
        string key=string.Join("|",chosen.Select(ev=>ev.Id+ev.Start));
        if(chosen.Length==0 || (DetailsOpen && key==detailKey)){CloseDetails(animate);return;}
        details=chosen;detailKey=key;detailScroll=0;tip.Hide(this);
        using(var bitmap=new Bitmap(1,1))using(var g=Graphics.FromImage(bitmap))
            detailContentHeight=details.Sum(ev=>DetailRowHeight(g,ev));
        float available=260;
        if(Visible)available=Math.Max(90,Math.Min(260,(Screen.FromControl(this).WorkingArea.Bottom-Top)/scale-DetailTop-DetailBottom));
        targetHeight=DetailTop+Math.Min(available,detailContentHeight)+DetailBottom;
        if(animate)curtain.Start();else{heightUnits=targetHeight;UpdateLayout();}
        Invalidate();
    }
    void CloseDetails(bool animate=true){
        details=new CalendarEvent[0];detailKey="";detailScroll=0;targetHeight=BarHeight;
        if(animate)curtain.Start();else{curtain.Stop();heightUnits=targetHeight;UpdateLayout();}
        Invalidate();
    }
    void DrawNavigation(Graphics g){
        using(var pen=new Pen(muted,1.2f)){
            g.DrawLines(pen,new[]{new PointF(266,9),new PointF(262,13),new PointF(266,17)});
            g.DrawEllipse(pen,279,8,10,10);
            using(var brush=new SolidBrush(cyan))g.FillEllipse(brush,282,11,4,4);
            g.DrawLines(pen,new[]{new PointF(301,9),new PointF(305,13),new PointF(301,17)});
        }
    }
    static float WrappedHeight(Graphics g,string text,float size,float width){
        using(var font=new Font("Microsoft YaHei UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
            return (float)Math.Ceiling(g.MeasureString(text ?? "",font,(int)width).Height)+2;
    }
    static void WrappedText(Graphics g,string text,float size,Color color,RectangleF bounds){
        using(var font=new Font("Microsoft YaHei UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))g.DrawString(text ?? "",font,brush,bounds);
    }
    float DetailRowHeight(Graphics g,CalendarEvent ev){return WrappedHeight(g,ev.Title,12,WidthUnits-40)+23+(string.IsNullOrEmpty(ev.Location)?0:WrappedHeight(g,ev.Location,10,WidthUnits-40)+4)+16;}
    void DrawDetails(Graphics g){
        if(heightUnits<=BarHeight+1)return;
        using(var line=new Pen(Color.FromArgb(56,67,83)))g.DrawLine(line,12,BarHeight,WidthUnits-12,BarHeight);
        TextAt(g,"日程详情"+(details.Length>1?" · "+details.Length+" 项":""),10,muted,new RectangleF(14,64,240,20));
        using(var pen=new Pen(muted,1.2f))g.DrawLines(pen,new[]{new PointF(296,77),new PointF(300,73),new PointF(304,77)});
        var saved=g.Save();g.SetClip(new RectangleF(12,DetailTop,WidthUnits-24,Math.Max(1,Math.Min(heightUnits,targetHeight)-DetailTop-DetailBottom)));
        float y=DetailTop-detailScroll;
        foreach(var ev in details){
            float row=DetailRowHeight(g,ev),titleHeight=WrappedHeight(g,ev.Title,12,WidthUnits-40);
            WrappedText(g,ev.Title,12,ink,new RectangleF(16,y,WidthUnits-40,titleHeight));
            string when=ev.AllDay?ev.Begins.ToString("MM/dd")+" · 全天":ev.Begins.ToString("MM/dd HH:mm")+" – "+ev.Ends.ToString(ev.Ends.Date==ev.Begins.Date?"HH:mm":"MM/dd HH:mm");
            TextAt(g,when,10,cyan,new RectangleF(16,y+titleHeight+2,WidthUnits-40,19));
            if(!string.IsNullOrEmpty(ev.Location))WrappedText(g,ev.Location,10,muted,new RectangleF(16,y+titleHeight+25,WidthUnits-40,row-titleHeight-30));
            y+=row;
        }
        g.Restore(saved);
        if(detailContentHeight>DetailViewport){
            float thumb=Math.Max(18,DetailViewport*DetailViewport/detailContentHeight);
            float offset=detailScroll/(detailContentHeight-DetailViewport)*(DetailViewport-thumb);
            using(var brush=new SolidBrush(Color.FromArgb(100,125,145)))g.FillRectangle(brush,WidthUnits-8,DetailTop+offset,2,thumb);
        }
    }
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)pressed=false;}
    protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);
        if(DetailsOpen && Logical(e.Location).Y>=BarHeight){detailScroll=Math.Max(0,Math.Min(Math.Max(0,detailContentHeight-DetailViewport),detailScroll+(e.Delta<0?40:-40)));Invalidate();}
        else Browse(e.Delta<0?1:-1);
    }
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Escape){CloseDetails();e.Handled=true;}if(e.KeyCode==Keys.Home){CloseDetails();shiftHours=0;UpdateLayout();Invalidate();}}
    void KeepOnScreen(){var area=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-Width)),Math.Max(area.Top,Math.Min(Top,area.Bottom-Height)));}
    void SavePosition(){try{Directory.CreateDirectory(AgendaData.Folder);File.WriteAllText(Path.Combine(AgendaData.Folder,"position.txt"),Left+","+Top);}catch{}}
    void RestorePosition(){try{var parts=File.ReadAllText(Path.Combine(AgendaData.Folder,"position.txt")).Split(',');var p=new Point(int.Parse(parts[0]),int.Parse(parts[1]));if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(new Rectangle(p,Size))))Location=p;}catch{}}
    protected override void Dispose(bool disposing){if(disposing){curtain.Dispose();clock.Dispose();sync.Dispose();tip.Dispose();menu.Dispose();}base.Dispose(disposing);}
}
