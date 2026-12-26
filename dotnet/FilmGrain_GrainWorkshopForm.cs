using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Fgs.GrainWorkshop;

namespace FilmGrainStudioPreview
{
    internal sealed class WorkshopCoverageStrip : Panel, IThemeSurface
    {
        private struct Span { internal ulong A,B;internal bool Enabled; }
        private readonly List<Span> spans=new List<Span>();
        private ulong limit,position;
        internal ulong FrameStepTicks=(ulong)Math.Round(GrainTable.TicksPerSecond/30.0);
        private byte[] pixels;
        public bool DarkTheme {get;set;}
        internal event Action<ulong> Seeked;
        internal WorkshopCoverageStrip(){DoubleBuffered=true;ResizeRedraw=true;Height=28;Cursor=Cursors.Hand;AccessibleName="Grain coverage";SetStyle(ControlStyles.Selectable,true);TabStop=true;}
        internal void SetTable(GrainTable table,ulong end)
        {
            limit=end;position=0;spans.Clear();pixels=null;
            if(table!=null)foreach(GrainEvent e in table.Events)
            {
                if(e.Start>=end)break;
                ulong b=Math.Min(e.End,end);
                if(b<=e.Start)continue;
                if(spans.Count>0)
                {
                    Span last=spans[spans.Count-1];
                    if(last.B==e.Start&&last.Enabled==e.Enabled){last.B=b;spans[spans.Count-1]=last;continue;}
                }
                spans.Add(new Span{A=e.Start,B=b,Enabled=e.Enabled});
            }
            Invalidate();
        }
        internal void Mark(ulong value){position=Math.Min(limit,value);Invalidate();}
        private int X(ulong value){return 8+(int)Math.Round(Math.Max(1,Width-16)*(limit==0?0:(double)value/limit));}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int y=Height/2-3,w=Math.Max(1,Width-16);
            using(var gap=new SolidBrush(DarkTheme?UiTheme.Border:Color.FromArgb(185,188,191)))
            using(var active=new SolidBrush(UiTheme.Accent))
            using(var off=new SolidBrush(DarkTheme?UiTheme.Muted:Color.FromArgb(115,125,138)))
            using(var cursor=new SolidBrush(DarkTheme?UiTheme.TextColor:SystemColors.ControlText))
            {
                e.Graphics.FillRectangle(gap,8,y,w,6);
                // Collapse sub-pixel intervals into a display-width cache.
                if(pixels==null||pixels.Length!=w){
                    pixels=new byte[w];
                    foreach(Span s in spans){
                        int a=Math.Min(w-1,Math.Max(0,X(s.A)-8)),b=Math.Min(w,Math.Max(a+1,X(s.B)-8));
                        for(int i=a;i<b;i++)pixels[i]=s.Enabled?(byte)2:(byte)1;
                    }
                }
                for(int i=0;i<w;){
                    byte value=pixels[i];int j=i+1;
                    while(j<w&&pixels[j]==value)j++;
                    if(value!=0)e.Graphics.FillRectangle(value==2?active:off,8+i,y,j-i,6);
                    i=j;
                }
                int x=X(position);e.Graphics.FillEllipse(cursor,x-5,y-2,10,10);
            }
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-1,-1));
        }
        protected override bool IsInputKey(Keys keyData)
        {return keyData==Keys.Left||keyData==Keys.Right||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.Modifiers==Keys.None&&(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right)) {
                e.Handled=true;e.SuppressKeyPress=true;
                if(!Enabled||limit==0||Capture)return;
                ulong current=Math.Min(position,limit-1),step=Math.Max(1UL,FrameStepTicks);
                ulong next=e.KeyCode==Keys.Left?current-Math.Min(current,step):current+Math.Min(limit-1-current,step);
                if(next!=position){Mark(next);if(Seeked!=null)Seeked(position);}
                return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        private void DragTo(int x)
        {
            if(limit==0)return;
            decimal f=(decimal)Math.Max(0,Math.Min(Math.Max(1,Width-16),x-8))/Math.Max(1,Width-16);
            Mark((ulong)decimal.Floor(f*(limit-1)));
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left&&limit>0){Focus();Capture=true;DragTo(e.X);}
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture)DragTo(e.X);}
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button!=MouseButtons.Left||limit==0||!Capture)return;
            DragTo(e.X);Capture=false;if(Seeked!=null)Seeked(position);
        }
    }

    // Only UI compositing: both images are already rendered by the GPU core.
    internal sealed class WorkshopPicture : PictureBox
    {
        internal Point Pan;
        internal Image Alternate;
        internal double Wipe=0.5;
        internal bool WipeMode;
        internal WorkshopPicture(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.Black;}
        internal Rectangle ImageBounds()
        {
            if(Image==null||Width<=0||Height<=0)return Rectangle.Empty;
            int w=Image.Width,h=Image.Height;
            if(SizeMode!=PictureBoxSizeMode.CenterImage){
                double scale=Math.Min((double)Width/w,(double)Height/h);
                w=Math.Max(1,(int)Math.Round(w*scale));h=Math.Max(1,(int)Math.Round(h*scale));
            }
            return new Rectangle((Width-w)/2+(SizeMode==PictureBoxSizeMode.CenterImage?Pan.X:0),
                (Height-h)/2+(SizeMode==PictureBoxSizeMode.CenterImage?Pan.Y:0),w,h);
        }
        internal Rectangle VisibleImage(){return Rectangle.Intersect(ClientRectangle,ImageBounds());}
        internal int WipeX(){Rectangle r=VisibleImage();return r.Left+(int)Math.Round(r.Width*Wipe);}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);
            Rectangle bounds=ImageBounds(),visible=VisibleImage();
            if(Image==null||visible.Width<=0||visible.Height<=0)return;
            e.Graphics.InterpolationMode=SizeMode==PictureBoxSizeMode.CenterImage?
                System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor:System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            if(SizeMode==PictureBoxSizeMode.CenterImage)e.Graphics.DrawImageUnscaled(Image,bounds.Location);
            else e.Graphics.DrawImage(Image,bounds);
            if(!WipeMode||Alternate==null)return;
            int x=WipeX();
            var state=e.Graphics.Save();
            e.Graphics.SetClip(new Rectangle(visible.Left,visible.Top,Math.Max(0,x-visible.Left),visible.Height));
            if(SizeMode==PictureBoxSizeMode.CenterImage)e.Graphics.DrawImageUnscaled(Alternate,bounds.Location);
            else e.Graphics.DrawImage(Alternate,bounds);
            e.Graphics.Restore(state);
            using(var dark=new Pen(Color.FromArgb(200,0,0,0),3))
            using(var light=new Pen(Color.White,1)){
                e.Graphics.DrawLine(dark,x,visible.Top,x,visible.Bottom-1);
                e.Graphics.DrawLine(light,x,visible.Top,x,visible.Bottom-1);
                int y=visible.Top+visible.Height/2;
                using(var brush=new SolidBrush(Color.FromArgb(220,24,24,24)))e.Graphics.FillEllipse(brush,x-10,y-10,20,20);
                e.Graphics.DrawEllipse(light,x-10,y-10,20,20);
                e.Graphics.DrawLines(light,new[]{new Point(x-3,y-4),new Point(x-7,y),new Point(x-3,y+4)});
                e.Graphics.DrawLines(light,new[]{new Point(x+3,y-4),new Point(x+7,y),new Point(x+3,y+4)});
            }
        }
    }

    internal sealed class NativeGrainWorkshopForm : SettingsDialogForm
    {
        // Match the LUT gallery's buffered, opaque layout surfaces; do not
        // compose the entire window or the resizable preview subtree.
        private sealed class WorkshopLayoutPanel : TableLayoutPanel
        {
            internal WorkshopLayoutPanel(){DoubleBuffered=true;ResizeRedraw=true;SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
            protected override void OnPaintBackground(PaintEventArgs e)
            {using(var brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);}
        }
        private sealed class WorkshopSurfacePanel : Panel
        {
            internal WorkshopSurfacePanel(){DoubleBuffered=true;ResizeRedraw=true;SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
            protected override void OnPaintBackground(PaintEventArgs e)
            {using(var brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);}
        }
        private sealed class WorkshopControlsPanel : FlowLayoutPanel
        {
            internal WorkshopControlsPanel(){DoubleBuffered=true;ResizeRedraw=true;SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
            protected override void OnPaintBackground(PaintEventArgs e)
            {using(var brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);}
        }
        protected override void OnLoad(EventArgs e)
        {
            MainForm.AttachOwnedTheme(this,Owner);
            PerformLayout();
            SetViewMode();
            base.OnLoad(e);
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Same first-paint gate as LUT Studio: show native children while
            // fully transparent, then reveal the completed window together.
            Refresh();
            Opacity=1;
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x0014&&m.WParam!=IntPtr.Zero){
                using(var graphics=Graphics.FromHdc(m.WParam))
                using(var brush=new SolidBrush(BackColor))graphics.FillRectangle(brush,ClientRectangle);
                m.Result=new IntPtr(1);return;
            }
            base.WndProc(ref m);
        }
        private readonly string root,ffmpeg,grav,currentInput;
        private ulong currentTargetStart;
        private readonly bool zh;
        private readonly ThemeTextBox source=new ThemeTextBox(),start=new ThemeTextBox(),end=new ThemeTextBox(),
            tick=new ThemeTextBox(),target=new ThemeTextBox(),targetTime=new ThemeTextBox(),length=new ThemeTextBox(),
            loopStart=new ThemeTextBox(),loopEnd=new ThemeTextBox();
        private readonly ThemeButton browse=new ThemeButton(),analyze=new ThemeButton(),import=new ThemeButton(),random=new ThemeButton(),
            chooseTarget=new ThemeButton(),currentTarget=new ThemeButton(),clearTarget=new ThemeButton(),save=new ThemeButton(),apply=new ThemeButton(),cancel=new ThemeButton(),close=new ThemeButton(),logs=new ThemeButton();
        private readonly ThemeCheckBox scenes=new ThemeCheckBox(),optimized=new ThemeCheckBox(),actualSize=new ThemeCheckBox();
        private readonly ThemeComboBox mode=new ThemeComboBox();
        private readonly ThemeButton compareView=new ThemeButton(),grainView=new ThemeButton(),originalView=new ThemeButton(),slideView=new ThemeButton();
        private int viewMode=3;
        private string initialTable="";
        private int initialStrength=100;
        private readonly ThemeButton targetRandom=new ThemeButton();
        private readonly NativeSeekStrip targetTimeline=new NativeSeekStrip();
        private readonly WorkshopCore.GpuFrameCache gpuCache=new WorkshopCore.GpuFrameCache();
        private readonly System.Windows.Forms.Timer previewDelay=new System.Windows.Forms.Timer();
        private Panel pictureHost;
        private Panel cleanPane,grainPane;
        private ThemeLabel cleanLabel,grainLabel;
        private bool updatingTargetTimeline;
        private readonly ThemeTrackBar strength=new ThemeTrackBar();
        private readonly ThemeLabel summaryName=new ThemeLabel(),summary=new ThemeLabel(),strengthValue=new ThemeLabel(),status=new ThemeLabel(),positionInfo=new ThemeLabel(),modeInfo=new ThemeLabel();
        private readonly ToolTip detailTip=new ThemeToolTip();
        private readonly WorkshopCoverageStrip coverage=new WorkshopCoverageStrip();
        private readonly WorkshopPicture clean=new WorkshopPicture(),grain=new WorkshopPicture();
        private Point pan,dragPoint;
        private bool draggingPan,draggingWipe;
        private double wipe=0.5;
        private readonly ProgressBar progress=new ProgressBar();
        private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        private readonly StringBuilder logText=new StringBuilder();
        private string newest="";
        private readonly ThemeLabel analysisStatus=new ThemeLabel();
        private readonly Panel analysisPanel=new WorkshopSurfacePanel();
        private readonly ProgressBar analysisBar=new ProgressBar();
        private System.Diagnostics.Stopwatch analysisWatch;
        private WorkshopAnalysisProgress analysisProgress;
        private DateTime analysisUpdated;
        private bool analysisScenes;
        private CancellationTokenSource cancellation;
        private GrainTable table;
        private MediaProbeInfo media;
        private string provenance="";
        private ulong horizon;
        private bool busy,closing;
        private bool previewRendering,previewPending;
        private bool unsavedExtraction,confirmingDiscard,closeConfirmed,closePromptPending;
        private readonly Random rng=new Random();
        internal bool SavedAny{get;private set;}
        internal string AppliedTable{get;private set;}
        internal int AppliedStrength{get;private set;}
        private MediaProbeInfo applyMedia;
        private string applyReason="";
        internal void ConfigureApply(MediaProbeInfo info,string reason)
        {
            applyMedia=info;applyReason=reason??"";
            if(info!=null){
                decimal d;
                if(decimal.TryParse(info.Duration,NumberStyles.Float,CultureInfo.InvariantCulture,out d)&&d>0)
                    length.Text=ClockText(checked((ulong)decimal.Round(d*GrainTable.TicksPerSecond)));
                else length.Text="";
            }
            if(target.Text==currentInput)SetTargetDuration(info);
            UpdateState();
        }
        private static string ClockText(ulong ticks)
        {
            ulong seconds=ticks/GrainTable.TicksPerSecond,part=ticks%GrainTable.TicksPerSecond;
            string text=(seconds/3600).ToString("00",CultureInfo.InvariantCulture)+":"+((seconds/60)%60).ToString("00",CultureInfo.InvariantCulture)+":"+(seconds%60).ToString("00",CultureInfo.InvariantCulture);
            return part==0?text:text+"."+part.ToString("D7",CultureInfo.InvariantCulture).TrimEnd('0');
        }
        private string T(string cn,string en){return zh?cn:en;}
        private static void Stretch(Control c){c.Dock=DockStyle.Fill;c.Margin=new Padding(4);}
        private ThemeLabel LabelText(string text)
        {return new ThemeLabel{Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=new Padding(4)};}
        private void Row(TableLayoutPanel panel,int row,string label,Control field,Control tail=null)
        {
            panel.Controls.Add(LabelText(label),0,row);Stretch(field);
            if(field is TableLayoutPanel)field.Margin=new Padding(4,0,4,0);
            panel.Controls.Add(field,1,row);
            if(tail==null)panel.SetColumnSpan(field,2);else{Stretch(tail);panel.Controls.Add(tail,2,row);}
        }
        private void Full(TableLayoutPanel panel,int row,Control field)
        {Stretch(field);panel.Controls.Add(field,0,row);panel.SetColumnSpan(field,3);}
        private Control RangeFields(Control first,Control last)
        {
            var pair=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));pair.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,22));pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            pair.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            // Center the actual single-line edit bounds, not their outer cells.
            first.Dock=last.Dock=DockStyle.None;first.Anchor=last.Anchor=AnchorStyles.Left|AnchorStyles.Right;
            first.Height=((TextBox)first).PreferredHeight;last.Height=((TextBox)last).PreferredHeight;
            first.Margin=new Padding(0,4,4,4);last.Margin=new Padding(4,4,0,4);pair.Controls.Add(first,0,0);
            pair.Controls.Add(new ThemeLabel{Text="—",Dock=DockStyle.Fill,AutoSize=false,AutoEllipsis=false,TextAlign=ContentAlignment.MiddleCenter,Margin=new Padding(0,4,0,4)},1,0);
            pair.Controls.Add(last,2,0);return pair;
        }
        private FlowLayoutPanel Buttons(params Control[] items)
        {
            // No WS_EX_COMPOSITED on the resizing Workshop button surfaces.
            var flow=new WorkshopControlsPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
            foreach(Control c in items){
                c.AutoSize=!(c is Button);
                if(c is Button)c.Size=new Size(135,29);
                c.Margin=new Padding(3,2,3,2);flow.Controls.Add(c);
            }
            return flow;
        }
        internal NativeGrainWorkshopForm(string appRoot,string ffmpegPath,string gravPath,string initialSource,string language)
            :base(false)
        {
            Opacity=0;
            root=appRoot;ffmpeg=ffmpegPath;grav=gravPath;
            zh=string.Equals(language,"zh-CN",StringComparison.OrdinalIgnoreCase);
            Text=T("颗粒工坊 · Grain Workshop","Grain Workshop");
            Name="GRAIN_WORKSHOP";AutoScaleMode=AutoScaleMode.None;
            Font=new Font("Microsoft YaHei UI",9F,FontStyle.Regular,GraphicsUnit.Point);
            BackColor=Color.FromArgb(245,246,248);
            // LUT Workshop's preview proportions and 452-pixel adjustment pane.
            Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;
            int previewWidth=Math.Max(600,Math.Min(area.Width>=1600?1120:900,area.Width-502));
            int previewHeight=Math.Max(430,Math.Min(area.Height>=1000?640:540,area.Height-225));
            int timeTitleWidth=zh?76:100;
            int timeFieldWidth=Math.Max(126,TextRenderer.MeasureText("88:88:88.8888888",Font).Width+12);
            MinimumSize=new Size(1100,700);ClientSize=new Size(previewWidth+452+42,Math.Max(710,previewHeight+242));
            StartPosition=FormStartPosition.CenterParent;
            Rectangle screen=Screen.FromPoint(Cursor.Position).WorkingArea;
            Size=new Size(Math.Max(MinimumSize.Width,Math.Min(Size.Width,screen.Width)),Math.Max(MinimumSize.Height,Math.Min(Size.Height,screen.Height)));
            RestoreSize();
            var layout=new WorkshopLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=2,RowCount=2,GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,452));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
            Controls.Add(layout);
            var left=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=9,Margin=Padding.Empty};
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,96));left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));left.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));
            for(int i=0;i<8;i++)left.RowStyles.Add(new RowStyle(SizeType.Absolute,i==7?52:(i==1||i==2||i==3||i==5)?44:34));
            left.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.Controls.Add(left,1,0);
            currentInput=File.Exists(initialSource)?initialSource:"";
            source.ReadOnly=true;source.Text=currentInput;
            browse.Text=T("选择…","Browse");start.Text="0";end.Text="";
            Row(left,0,T("分析素材","Source"),source,browse);
            Row(left,1,T("提取范围","Extract range"),RangeFields(start,end));
            scenes.Text=T("场景检测","Scene detection");scenes.Checked=false;
            optimized.Text=T("优化种子 (-1)","Optimized seed (-1)");optimized.Checked=true;
            Full(left,2,Buttons(scenes,optimized));
            analyze.Text=T("提取颗粒","Extract grain");import.Text=T("导入 TBL…","Import TBL...");
            Full(left,3,Buttons(analyze,import));
            mode.DropDownStyle=ComboBoxStyle.DropDownList;
            mode.Items.AddRange(new object[]{T("完整颗粒表","Full grain table"),T("风格移植 · 动态循环","Style · dynamic loop"),T("风格移植 · 单一模型","Style · selected model")});
            mode.SelectedIndex=1;
            Row(left,4,T("保存模式","Save mode"),mode);
            loopStart.Text="00:00:00";loopEnd.Text="";length.Text="00:01:00";
            Row(left,5,T("选段范围","Loop range"),RangeFields(loopStart,loopEnd));
            Row(left,6,T("目标时长","Duration"),length);
            modeInfo.TextAlign=ContentAlignment.MiddleLeft;modeInfo.AutoEllipsis=true;Full(left,7,modeInfo);modeInfo.Margin=new Padding(4,8,4,4);
            var infoPanel=new WorkshopSurfacePanel{Dock=DockStyle.Fill,Margin=new Padding(4)};
            summaryName.Dock=DockStyle.Top;summaryName.AutoSize=false;summaryName.TextAlign=ContentAlignment.TopLeft;
            summaryName.UseMnemonic=false;summaryName.Height=0;
            summary.Dock=DockStyle.Top;summary.AutoSize=false;summary.TextAlign=ContentAlignment.TopLeft;summary.UseMnemonic=false;
            // Shared light-theme muted color maps to UiTheme.Muted in dark mode.
            summary.ForeColor=Color.FromArgb(100,107,116);
            summary.Text=T("提取或导入 TBL。结束留空表示到 EOF。","Extract or import TBL. Blank extraction end means EOF.");
            analysisPanel.Dock=DockStyle.Top;analysisPanel.Height=124;analysisPanel.Padding=new Padding(0,14,0,0);
            analysisPanel.Visible=false;
            analysisStatus.Dock=DockStyle.Fill;analysisStatus.TextAlign=ContentAlignment.TopLeft;analysisStatus.UseMnemonic=false;
            analysisBar.Dock=DockStyle.Top;analysisBar.Height=8;analysisBar.Style=ProgressBarStyle.Marquee;analysisBar.MarqueeAnimationSpeed=0;
            analysisPanel.Controls.Add(analysisStatus);analysisPanel.Controls.Add(analysisBar);
            analysisStatus.Padding=new Padding(0,8,0,0);
            analysisStatus.TextChanged+=delegate{detailTip.SetToolTip(analysisStatus,analysisStatus.Text);};
            infoPanel.Controls.Add(analysisPanel);infoPanel.Controls.Add(summary);infoPanel.Controls.Add(summaryName);
            Action layoutInfo=delegate{
                bool hasName=!string.IsNullOrEmpty(summaryName.Text);
                int height=hasName?TextRenderer.MeasureText(summaryName.Text,summaryName.Font,
                    new Size(Math.Max(1,infoPanel.ClientSize.Width),int.MaxValue),
                    TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height:0;
                summaryName.Height=height;
                summary.Padding=new Padding(0,hasName?summary.Font.Height:0,0,0);
                summary.Height=TextRenderer.MeasureText(summary.Text,summary.Font,new Size(Math.Max(1,infoPanel.ClientSize.Width),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+summary.Padding.Vertical+4;
            };
            infoPanel.SizeChanged+=delegate{layoutInfo();};
            summaryName.TextChanged+=delegate{layoutInfo();};
            summaryName.FontChanged+=delegate{layoutInfo();};
            summary.TextChanged+=delegate{layoutInfo();};
            summary.FontChanged+=delegate{layoutInfo();};
            Full(left,8,infoPanel);layoutInfo();

            var right=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Margin=new Padding(0,0,14,0),GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            right.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            for(int i=1;i<6;i++)right.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
            layout.Controls.Add(right,0,0);
            cleanLabel=LabelText(T("原图","Original"));grainLabel=LabelText(T("颗粒","Grain"));
            cleanPane=PicturePane(clean,cleanLabel);grainPane=PicturePane(grain,grainLabel);
            pictureHost=new WorkshopSurfacePanel{Dock=DockStyle.Fill,Margin=Padding.Empty};
            pictureHost.Controls.Add(cleanPane);pictureHost.Controls.Add(grainPane);
            pictureHost.Resize+=delegate{LayoutPictures();};
            right.Controls.Add(pictureHost,0,0);
            var viewHost=new WorkshopSurfacePanel{Dock=DockStyle.Fill,Margin=Padding.Empty};
            var views=new WorkshopLayoutPanel{ColumnCount=4,RowCount=1,Margin=Padding.Empty,GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
            for(int i=0;i<4;i++)views.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            views.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            viewHost.Controls.Add(views);
            Action sizeViews=delegate{
                int w=Math.Min(564,viewHost.ClientSize.Width);
                views.Bounds=new Rectangle((viewHost.ClientSize.Width-w)/2,0,w,viewHost.ClientSize.Height);
            };
            viewHost.Resize+=delegate{sizeViews();};
            compareView.Text=T("并排对比","Compare");grainView.Text=T("仅颗粒","Grain");originalView.Text=T("仅原图","Original");slideView.Text=T("滑动对比","Slide");
            ThemeButton[] buttons={compareView,grainView,originalView,slideView};
            for(int i=0;i<buttons.Length;i++){
                int index=i;var button=buttons[i];Stretch(button);button.Margin=new Padding(3,2,3,2);
                button.Click+=delegate{viewMode=index;SetViewMode();};views.Controls.Add(button,i,0);
            }
            right.Controls.Add(viewHost,0,2);sizeViews();
            var seek=new WorkshopSurfacePanel{Dock=DockStyle.Fill,Margin=Padding.Empty};
            var grainTitle=LabelText(T("颗粒时间","Grain time"));grainTitle.Dock=DockStyle.None;
            tick.Text="0";tick.Dock=DockStyle.None;
            positionInfo.AutoEllipsis=true;positionInfo.AutoSize=false;positionInfo.Dock=DockStyle.None;
            positionInfo.TextAlign=ContentAlignment.MiddleLeft;
            random.Text=T("随机有效点","Random");random.AutoSize=false;
            seek.Controls.AddRange(new Control[]{grainTitle,coverage,tick,positionInfo,random});
            Action layoutSeek=delegate{
                int w=seek.ClientSize.Width,h=seek.ClientSize.Height;
                if(w<=0||h<=0)return;
                int title=Math.Min(timeTitleWidth,Math.Max(0,w/5));
                int randomWidth=Math.Min(100,Math.Max(0,(w-title)/4));
                int field=Math.Min(timeFieldWidth,Math.Max(0,(w-title-randomWidth)/3));
                int desired=Math.Max(340,TextRenderer.MeasureText(T("有效颗粒","Active grain")+" · 88:88:88.8888888 – 88:88:88.8888888",positionInfo.Font).Width+24);
                int available=Math.Max(0,w-title-field-randomWidth);
                int statusWidth=Math.Min(desired,Math.Max(0,available-84));
                int rail=available-statusWidth;
                int x=0;
                grainTitle.SetBounds(x+4,0,Math.Max(0,title-8),h);x+=title;
                coverage.SetBounds(x,0,rail,h);x+=rail;
                tick.SetBounds(x+4,Math.Max(0,(h-tick.PreferredHeight)/2),Math.Max(0,field-8),tick.PreferredHeight);x+=field;
                int labelHeight=Math.Min(h,positionInfo.Font.Height+4);
                positionInfo.SetBounds(x+4,Math.Max(0,(h-labelHeight)/2),Math.Max(0,statusWidth-8),labelHeight);x+=statusWidth;
                random.SetBounds(x+4,4,Math.Max(0,randomWidth-8),Math.Max(0,h-8));
            };
            seek.SizeChanged+=delegate{layoutSeek();};
            positionInfo.FontChanged+=delegate{layoutSeek();};
            right.Controls.Add(seek,0,1);layoutSeek();
            const int targetActionWidth=112;
            var targetRow=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
            targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<3;i++)targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,targetActionWidth));
            targetRow.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            target.ReadOnly=true;target.AutoSize=false;target.Text=currentInput;Stretch(target);targetRow.Controls.Add(target,0,0);
            currentTarget.Text=T("当前输入","Current input");chooseTarget.Text=T("其它视频…","Other video...");clearTarget.Text=T("中性底图","Ramp");
            foreach(var button in new[]{currentTarget,chooseTarget,clearTarget}){button.AutoSize=false;Stretch(button);}
            targetRow.Controls.Add(currentTarget,1,0);targetRow.Controls.Add(chooseTarget,2,0);targetRow.Controls.Add(clearTarget,3,0);
            right.Controls.Add(targetRow,0,3);
            var targetSeek=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
            targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,timeTitleWidth));targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,targetActionWidth));targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,targetActionWidth));
            targetSeek.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            targetSeek.Controls.Add(LabelText(T("画面时间","Frame time")),0,0);targetTimeline.Dock=DockStyle.Fill;targetSeek.Controls.Add(targetTimeline,1,0);
            targetTime.Text="0";targetTime.AutoSize=false;Stretch(targetTime);targetSeek.Controls.Add(targetTime,2,0);
            targetRandom.Text=T("随机一帧","Random frame");targetRandom.AutoSize=false;Stretch(targetRandom);targetSeek.Controls.Add(targetRandom,3,0);
            right.Controls.Add(targetSeek,0,4);
            var slider=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
            slider.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,timeTitleWidth));slider.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));slider.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,62));
            slider.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,96));
            slider.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            strength.Minimum=1;strength.Maximum=100;strength.Value=100;strength.SmallChange=1;strength.LargeChange=5;strength.TickStyle=TickStyle.None;strength.AutoSize=false;Stretch(strength);
            strengthValue.Text="100%";strengthValue.Dock=DockStyle.Fill;strengthValue.TextAlign=ContentAlignment.MiddleCenter;
            slider.Controls.Add(LabelText(T("颗粒强度","Strength")),0,0);slider.Controls.Add(strength,1,0);slider.Controls.Add(strengthValue,2,0);
            actualSize.Text=T("1:1 像素","1:1 pixels");
            Stretch(actualSize);slider.Controls.Add(actualSize,3,0);
            right.Controls.Add(slider,0,5);

            var stat=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            stat.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));stat.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,145));
            status.Text=T("就绪。预览目标与分析源独立；AV1 原有合成颗粒关闭，像素颗粒保留。","Ready. Target is independent of analysis source; existing AV1 synthesized grain off, pixel grain retained.");status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;
            progress.Dock=DockStyle.Fill;progress.Margin=new Padding(5,8,5,8);progress.Style=ProgressBarStyle.Marquee;progress.MarqueeAnimationSpeed=0;progress.Visible=false;
            stat.Controls.Add(status,0,0);stat.Controls.Add(progress,1,0);
            status.TextChanged+=delegate{detailTip.SetToolTip(status,status.Text);};
            positionInfo.TextChanged+=delegate{detailTip.SetToolTip(positionInfo,positionInfo.Text);};
            logs.Text=T("任务日志","Task log");save.Text=T("保存颗粒...","Save grain...");apply.Text=T("应用","Apply");cancel.Text=T("取消","Cancel");close.Text=T("关闭","Close");
            // One shared bottom row; the status consumes the remaining width.
            var footer=new WorkshopLayoutPanel{Dock=DockStyle.Fill,ColumnCount=6,RowCount=1,Margin=Padding.Empty,GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<5;i++)footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            footer.Controls.Add(stat,0,0);
            Control[] actions={logs,save,apply,cancel,close};
            for(int i=0;i<actions.Length;i++){actions[i].AutoSize=false;Stretch(actions[i]);actions[i].Margin=new Padding(4,2,4,2);footer.Controls.Add(actions[i],i+1,0);}
            layout.Controls.Add(footer,0,1);layout.SetColumnSpan(footer,2);
            EnableVideoDrop(source,SelectSource);EnableVideoDrop(browse,SelectSource);
            Action<string> dropTarget=delegate(string p){SelectTarget(p,0);};
            EnableVideoDrop(target,dropTarget);EnableVideoDrop(currentTarget,dropTarget);EnableVideoDrop(chooseTarget,dropTarget);
            EnableVideoDrop(targetRow,dropTarget,delegate(DragEventArgs e){return currentTarget.Bounds.Contains(targetRow.PointToClient(new Point(e.X,e.Y)));});
            browse.Click+=delegate{ChooseSource();};import.Click+=delegate{Import();};analyze.Click+=delegate{Extract();};
            random.Click+=delegate{TryUi(delegate{RandomPosition();QueuePreview();});};coverage.Seeked+=delegate(ulong value){tick.Text=ClockText(value);QueuePreview();};
            tick.TextChanged+=delegate{UpdatePosition();};mode.SelectedIndexChanged+=delegate{UpdateState();};
            tick.KeyDown+=CommitPreviewTime;targetTime.KeyDown+=CommitPreviewTime;
            targetTimeline.PositionChanged+=delegate{if(!updatingTargetTimeline)targetTime.Text=ClockText((ulong)Math.Round(targetTimeline.Position*GrainTable.TicksPerSecond));};
            targetTimeline.SeekCommitted+=delegate{QueuePreview();};
            targetRandom.Click+=delegate{if(targetTimeline.Duration>0){targetTimeline.Position=targetTimeline.Duration*rng.NextDouble();QueuePreview();}};
            chooseTarget.Click+=delegate{ChooseTarget();};currentTarget.Click+=delegate{SelectTarget(currentInput,currentTargetStart);};clearTarget.Click+=delegate{SelectTarget("",0);};
            targetTime.TextChanged+=delegate{SyncTargetTimeline();};strength.ValueChanged+=delegate{strengthValue.Text=strength.Value+"%";QueuePreview();};
            actualSize.CheckedChanged+=delegate{clean.SizeMode=grain.SizeMode=actualSize.Checked?PictureBoxSizeMode.CenterImage:PictureBoxSizeMode.Zoom;if(!actualSize.Checked)pan=Point.Empty;SyncPictures();};
            Shown+=delegate{if(initialTable.Length>0){strength.Value=initialStrength;LoadTable(initialTable);}};
            foreach(var pic in new[]{clean,grain}){
                pic.DoubleClick+=delegate{actualSize.Checked=!actualSize.Checked;};
                pic.MouseDown+=PictureMouseDown;pic.MouseMove+=PictureMouseMove;pic.MouseUp+=PictureMouseUp;
                pic.MouseCaptureChanged+=delegate{if(!pic.Capture){draggingPan=draggingWipe=false;}};
            }
            previewDelay.Interval=180;previewDelay.Tick+=delegate{previewDelay.Stop();if(!busy&&!closing)Render();};
            save.Click+=delegate{Save(false);};apply.Click+=delegate{Save(true);};cancel.Click+=delegate{RequestCancel();};close.Click+=delegate{Close();};logs.Click+=delegate{ShowLog();};
            timer.Interval=150;timer.Tick+=delegate{
                if(!busy||cancellation==null||cancellation.IsCancellationRequested)return;
                if(analysisWatch!=null){RefreshAnalysisProgress();return;}
                string line;lock(logText)line=newest;
                if(!string.IsNullOrEmpty(line))status.Text=line;
            };
            timer.Start();
            FormClosing+=ProtectClose;
            FormClosed+=delegate{timer.Stop();timer.Dispose();previewDelay.Stop();previewDelay.Dispose();gpuCache.Dispose();ClearPictures();SaveSize();detailTip.Dispose();};
            UpdateState();
        }
        private void RestoreSize()
        {
            try{
                string[] v=new FgsConfig(root,null).Get("GRAIN_WORKSHOP_SIZE").Split(',');
                int w,h,x,y;
                if(v.Length==2&&int.TryParse(v[0],out w)&&int.TryParse(v[1],out h)){
                    Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;
                    Size=new Size(Math.Max(MinimumSize.Width,Math.Min(w,area.Width)),Math.Max(MinimumSize.Height,Math.Min(h,area.Height)));
                }else if(v.Length==4&&int.TryParse(v[0],out x)&&int.TryParse(v[1],out y)&&int.TryParse(v[2],out w)&&int.TryParse(v[3],out h)&&w>0&&h>0){
                    Rectangle area=Screen.FromRectangle(new Rectangle(x,y,w,h)).WorkingArea;
                    w=Math.Max(MinimumSize.Width,Math.Min(w,area.Width));h=Math.Max(MinimumSize.Height,Math.Min(h,area.Height));
                    x=Math.Max(area.Left,Math.Min(x,area.Right-w));y=Math.Max(area.Top,Math.Min(y,area.Bottom-h));
                    StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(x,y,w,h);
                }
            }
            catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.Message);}
        }
        private void SaveSize()
        {
            try{Rectangle r=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
                new FgsConfig(root,null).SaveValue("GRAIN_WORKSHOP_SIZE",string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3}",r.X,r.Y,r.Width,r.Height));}
            catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.Message);}
        }
        private void TryUi(Action action){try{action();}catch(Exception ex){status.Text=ex.Message;AddLog(ex.ToString());}}
        private void AddLog(string line)
        {
            lock(logText){if(logText.Length>250000)logText.Remove(0,Math.Min(50000,logText.Length));logText.AppendLine(line);newest=line;}
        }
        private void ShowLog()
        {
            using(var form=new SettingsDialogForm(false))
            {
                form.Text=T("颗粒工坊 · 任务日志","Grain Workshop · Task log");form.Size=new Size(850,500);form.StartPosition=FormStartPosition.CenterParent;
                var box=new RichTextBox{ReadOnly=true,Dock=DockStyle.Fill,WordWrap=false,Font=new Font("Consolas",9)};
                lock(logText)box.Text=logText.ToString();
                form.Controls.Add(new ThemeLogFrame(box){Dock=DockStyle.Fill});MainForm.AttachOwnedTheme(form,this,box);ModalWindowGroup.Show(form,this);
            }
        }
        private string PickFile(string title,string filter)
        {
            using(var d=new OpenFileDialog{Title=title,Filter=filter,CheckFileExists=true,Multiselect=false})
                return d.ShowDialog(this)==DialogResult.OK?d.FileName:"";
        }
        private bool CanDropVideo {get{return !busy&&!closing&&!confirmingDiscard&&!closePromptPending;}}
        private string DroppedVideo(DragEventArgs e)
        {
            if(!CanDropVideo||(e.AllowedEffect&DragDropEffects.Copy)==0||e.Data==null||!e.Data.GetDataPresent(DataFormats.FileDrop))return "";
            var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(paths==null||paths.Length!=1||!File.Exists(paths[0]))return "";
            switch(Path.GetExtension(paths[0]).ToLowerInvariant())
            {
                case ".mkv":case ".mp4":case ".mov":case ".avi":case ".ts":case ".m2ts":
                case ".webm":case ".y4m":case ".ivf":case ".vob":case ".m4v":case ".mpg":
                case ".mpeg":case ".mts":case ".wmv":case ".flv":case ".asf":case ".3gp":
                case ".mxf":case ".ogv":case ".rm":case ".rmvb":case ".h264":case ".h265":
                case ".hevc":case ".264":case ".265":case ".av1":return paths[0];
                default:return "";
            }
        }
        private void EnableVideoDrop(Control control,Action<string> select,Func<DragEventArgs,bool> hit=null)
        {
            control.AllowDrop=true;
            DragEventHandler over=delegate(object sender,DragEventArgs e){
                e.Effect=(hit==null||hit(e))&&DroppedVideo(e).Length!=0?DragDropEffects.Copy:DragDropEffects.None;
            };
            control.DragEnter+=over;control.DragOver+=over;
            control.DragDrop+=delegate(object sender,DragEventArgs e){
                string p=hit==null||hit(e)?DroppedVideo(e):"";
                e.Effect=p.Length!=0?DragDropEffects.Copy:DragDropEffects.None;
                if(p.Length==0)return;
                // Finish the OLE drop before opening any unsaved-table dialog.
                BeginInvoke((MethodInvoker)delegate{
                    if(!IsDisposed&&!Disposing&&CanDropVideo&&File.Exists(p))TryUi(delegate{select(p);});
                });
            };
        }
        private void ChooseSource()
        {
            string p=PickFile(T("选择颗粒分析素材","Choose analysis source"),T("视频文件","Video files")+"|*.mkv;*.mp4;*.mov;*.avi;*.ts;*.m2ts;*.webm;*.y4m;*.ivf;*.vob|"+T("所有文件","All files")+"|*.*");
            if(p.Length==0)return;
            SelectSource(p);
        }
        private void SelectSource(string p)
        {
            ConfirmUnsaved(delegate{source.Text=p;start.Text="0";end.Text="";SetModel(null,null,"");});
        }
        internal void SetCurrentTargetStart(ulong value)
        {
            currentTargetStart=value;
            if(currentInput.Length>0)SelectTarget(currentInput,currentTargetStart);
        }
        private void SelectTarget(string path,ulong value)
        {
            target.Text=path;targetTime.Text=ClockText(value);SetTargetDuration(path==currentInput?applyMedia:null);ClearPictures();UpdateState();QueuePreview();
        }
        private void ChooseTarget()
        {
            string p=PickFile(T("选择独立的预览目标视频","Choose an independent preview target"),T("视频文件","Video files")+"|*.mkv;*.mp4;*.mov;*.avi;*.ts;*.m2ts;*.webm;*.y4m;*.ivf|"+T("所有文件","All files")+"|*.*");
            if(p.Length==0)return;
            SelectTarget(p,0);
        }
        internal void ConfigureInitialTable(string path,int percent)
        {
            initialTable=path??"";initialStrength=Math.Max(1,Math.Min(100,percent));
        }
        private static Panel PicturePane(PictureBox pic,Label label)
        {
            var pane=new WorkshopSurfacePanel{Padding=new Padding(3)};
            pic.Dock=DockStyle.Fill;pic.SizeMode=PictureBoxSizeMode.Zoom;pic.BackColor=Color.Black;
            label.Dock=DockStyle.Top;label.Height=24;
            pane.Controls.Add(pic);pane.Controls.Add(label);return pane;
        }
        private void LayoutPictures()
        {
            if(pictureHost==null)return;
            int w=pictureHost.ClientSize.Width,h=pictureHost.ClientSize.Height,half=w/2;
            pictureHost.SuspendLayout();
            try{
                cleanPane.Bounds=new Rectangle(0,0,viewMode==0?half:w,h);
                grainPane.Bounds=new Rectangle(viewMode==0?half:0,0,viewMode==0?w-half:w,h);
                cleanPane.Visible=viewMode==0||viewMode==2;grainPane.Visible=viewMode!=2;
            }finally{pictureHost.ResumeLayout(true);}
            SyncPictures();
        }
        private void SetViewMode()
        {
            grainLabel.Text=viewMode==3?T("原图 / 颗粒","Original / Grain"):T("颗粒","Grain");
            grain.WipeMode=viewMode==3;
            LayoutPictures();
            ThemeButton[] buttons={compareView,grainView,originalView,slideView};
            for(int i=0;i<buttons.Length;i++){
                bool selected=i==viewMode;
                buttons[i].UseVisualStyleBackColor=false;
                buttons[i].BackColor=selected?UiTheme.Accent:buttons[i].DarkTheme?UiTheme.Input:SystemColors.Control;
                buttons[i].ForeColor=selected?Color.White:buttons[i].DarkTheme?UiTheme.TextColor:SystemColors.ControlText;
                buttons[i].AccessibleDescription=selected?T("已选择","Selected"):"";
                buttons[i].Invalidate();
            }
        }
        private void SyncPictures()
        {
            if(cleanPane==null||grainPane==null)return;
            Image image=grain.Image??clean.Image;
            if(!actualSize.Checked||image==null)pan=Point.Empty;
            else{
                int w=viewMode==0?Math.Min(clean.Width,grain.Width):viewMode==2?clean.Width:grain.Width;
                int h=viewMode==0?Math.Min(clean.Height,grain.Height):viewMode==2?clean.Height:grain.Height;
                int mx=Math.Max(0,(image.Width-w)/2),my=Math.Max(0,(image.Height-h)/2);
                pan=new Point(Math.Max(-mx,Math.Min(mx,pan.X)),Math.Max(-my,Math.Min(my,pan.Y)));
            }
            clean.Pan=grain.Pan=pan;grain.Alternate=clean.Image;grain.Wipe=wipe;
            clean.Cursor=actualSize.Checked?Cursors.SizeAll:Cursors.Default;
            grain.Cursor=viewMode==3?Cursors.SizeWE:clean.Cursor;
            clean.Invalidate();grain.Invalidate();
        }
        private void MoveWipe(WorkshopPicture pic,int x)
        {
            Rectangle visible=pic.VisibleImage();
            if(visible.Width<=0)return;
            wipe=Math.Max(0,Math.Min(1,(double)(x-visible.Left)/visible.Width));
            grain.Wipe=wipe;grain.Invalidate();
        }
        private void PictureMouseDown(object sender,MouseEventArgs e)
        {
            var pic=(WorkshopPicture)sender;
            if(pic.Image==null||(e.Button!=MouseButtons.Left&&e.Button!=MouseButtons.Middle))return;
            bool slide=pic==grain&&viewMode==3;
            draggingWipe=slide&&e.Button==MouseButtons.Left&&
                (!actualSize.Checked||Math.Abs(e.X-pic.WipeX())<=14)&& (ModifierKeys&Keys.Shift)==0;
            draggingPan=!draggingWipe&&actualSize.Checked;
            if(!draggingWipe&&!draggingPan)return;
            dragPoint=e.Location;pic.Capture=true;
            if(draggingWipe)MoveWipe(pic,e.X);
        }
        private void PictureMouseMove(object sender,MouseEventArgs e)
        {
            var pic=(WorkshopPicture)sender;
            if(!pic.Capture)return;
            if(draggingWipe)MoveWipe(pic,e.X);
            else if(draggingPan){
                pan=new Point(pan.X+e.X-dragPoint.X,pan.Y+e.Y-dragPoint.Y);dragPoint=e.Location;SyncPictures();
            }
        }
        private void PictureMouseUp(object sender,MouseEventArgs e)
        {
            var pic=(WorkshopPicture)sender;
            if(pic.Capture){PictureMouseMove(sender,e);pic.Capture=false;}
            draggingPan=draggingWipe=false;
        }
        private void SetTargetDuration(MediaProbeInfo info)
        {
            double d=0;
            if(info!=null&&!double.TryParse(info.Duration,NumberStyles.Float,CultureInfo.InvariantCulture,out d))d=0;
            targetTimeline.FrameStep=NativeSeekStrip.FrameInterval(info==null?null:info.AvgFrameRate);
            targetTimeline.Duration=double.IsNaN(d)||double.IsInfinity(d)||d<=0?0:Math.Max(0,d-targetTimeline.FrameStep);
            UpdateCoverageStep();
            SyncTargetTimeline();targetTimeline.Invalidate();
        }
        private void UpdateCoverageStep()
        {
            double step=media!=null?NativeSeekStrip.FrameInterval(media.AvgFrameRate):targetTimeline.FrameStep;
            coverage.FrameStepTicks=(ulong)Math.Max(1,Math.Round(step*GrainTable.TicksPerSecond));
        }
        private void SyncTargetTimeline()
        {
            if(updatingTargetTimeline)return;
            try{
                updatingTargetTimeline=true;
                targetTimeline.Position=(double)WorkshopCore.ParseSeconds(targetTime.Text)/GrainTable.TicksPerSecond;
            }catch(ArgumentException){}catch(OverflowException){}finally{updatingTargetTimeline=false;}
        }
        private void CommitPreviewTime(object sender,KeyEventArgs e)
        {
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;QueuePreview();}
        }
        private void QueuePreview()
        {
            previewDelay.Stop();
            if(closing||confirmingDiscard||closePromptPending||table==null||!IsHandleCreated||string.IsNullOrEmpty(ffmpeg))return;
            if(busy){if(previewRendering&&cancellation!=null&&!cancellation.IsCancellationRequested)previewPending=true;return;}
            previewDelay.Start();
        }
        private void ClearPictures()
        {
            grain.Alternate=null;
            foreach(var p in new[]{clean,grain}){Image old=p.Image;p.Image=null;if(old!=null)old.Dispose();}
        }
        private void SetModel(GrainTable value,MediaProbeInfo info,string origin)
        {
            table=value;media=info;provenance=origin;unsavedExtraction=false;UpdateCoverageStep();ClearPictures();
            if(table==null){horizon=0;coverage.SetTable(null,0);tick.Text="0";summaryName.Text="";summary.Text=T("尚无颗粒表。","No table loaded.");UpdateState();return;}
            var list=table.Events;ulong first=0,last=0;int active=0,disabled=0,gaps=0;bool seen=false;
            foreach(GrainEvent e in list)
            {
                if(e.End<=e.Start)continue;
                if(!seen){first=e.Start;seen=true;}
                if(e.Start>last)gaps++;
                last=e.End;if(e.Enabled)active++;else disabled++;
            }
            horizon=last==ulong.MaxValue?(first>ulong.MaxValue-60*GrainTable.TicksPerSecond?ulong.MaxValue:first+60*GrainTable.TicksPerSecond):last;
            coverage.SetTable(table,horizon);loopStart.Text=ClockText(first);loopEnd.Text=ClockText(last==ulong.MaxValue?horizon:last);
            string signal=info==null?T("导入表：信号、尺寸未知；中性预览按 SDR BT.709 1920×1080","Imported: signal/size unknown; SDR BT.709 1920x1080 ramp"):
                info.Width+"x"+info.Height+" · "+info.PixelFormat+" · "+(info.IsHdr?info.ColorTransfer:"SDR")+" · "+info.ColorRange;
            summaryName.Text=Path.GetFileName(origin);
            summary.Text=signal+"\r\n"+T("有效 / 禁用 / 空洞：","Active / disabled / gaps: ")+active+" / "+disabled+" / "+gaps+
                "\r\n"+T("覆盖：","Coverage: ")+WorkshopCore.Seconds(first)+" – "+(last==ulong.MaxValue?"∞":WorkshopCore.Seconds(last))+" s";
            if(active>0)RandomPosition();else tick.Text=ClockText(first);
            UpdatePosition();UpdateState();
        }
        private void RandomPosition()
        {
            if(table==null)throw new InvalidOperationException("No table.");
            tick.Text=ClockText(table.PickActiveTick(horizon,rng.NextDouble()));
        }
        private void UpdatePosition()
        {
            if(table==null){positionInfo.Text="";return;}
            try
            {
                ulong p=WorkshopCore.ParseSeconds(tick.Text);
                coverage.Mark(p);
                GrainEvent e=p<horizon?table.At(p):null;
                positionInfo.Text=e==null?T("超出有效覆盖或位于空洞。","Outside coverage or in a gap."):
                    !e.Enabled?T("该时间段未启用颗粒。","Grain disabled at this position."):
                    T("有效颗粒","Active grain")+" · "+ClockText(e.Start)+" – "+(e.End==ulong.MaxValue?"∞":ClockText(e.End));
            }
            catch(Exception){positionInfo.Text=T("时间格式无效。","Invalid time.");}
        }
        private void UpdateState()
        {
            bool ready=!busy,has=table!=null;
            bool seekReady=ready||(previewRendering&&cancellation!=null&&!cancellation.IsCancellationRequested);
            foreach(Control c in new Control[]{browse,source,start,end,scenes,optimized,analyze,import,mode,chooseTarget,clearTarget,strength,tick,actualSize})
                c.Enabled=ready;
            analyze.Enabled=ready&&source.Text.Length>0;
            random.Enabled=save.Enabled=ready&&has;
            apply.Enabled=ready&&has&&applyMedia!=null;
            strength.Enabled=tick.Enabled=ready&&has;
            coverage.Enabled=seekReady&&has;
            loopStart.Enabled=loopEnd.Enabled=ready&&has&&mode.SelectedIndex==1;
            length.Enabled=ready&&has&&mode.SelectedIndex!=0;
            currentTarget.Enabled=ready&&File.Exists(currentInput);
            targetTime.Enabled=ready&&target.Text.Length>0;targetTimeline.Enabled=seekReady&&has&&target.Text.Length>0&&targetTimeline.Duration>0;
            targetRandom.Enabled=ready&&targetTimeline.Enabled;
            compareView.Enabled=grainView.Enabled=originalView.Enabled=slideView.Enabled=true;
            cancel.Enabled=busy;progress.Visible=busy&&analysisWatch==null;progress.MarqueeAnimationSpeed=progress.Visible?30:0;
            modeInfo.Text=mode.SelectedIndex==0?T("保留原始时间轴，不填补空洞。","Preserve source clock; do not fill gaps."):
                mode.SelectedIndex==1?T("循环指定范围，保留内部空洞。","Repeat the explicit window, preserving gaps."):
                T("采用当前有效模型；不自动选代表帧。","Hold the selected active model.");
            if(applyMedia==null&&applyReason.Length>0)modeInfo.Text+=" "+applyReason;

        }
        private static string ElapsedText(double seconds)
        {
            if(double.IsNaN(seconds)||double.IsInfinity(seconds)||seconds<0||seconds>TimeSpan.MaxValue.TotalSeconds-1)return "--:--:--";
            var t=TimeSpan.FromSeconds(Math.Floor(seconds));
            return ((long)t.TotalHours).ToString("00",CultureInfo.InvariantCulture)+":"+t.Minutes.ToString("00",CultureInfo.InvariantCulture)+":"+t.Seconds.ToString("00",CultureInfo.InvariantCulture);
        }
        private void PublishAnalysisProgress(WorkshopAnalysisProgress snapshot)
        {
            lock(logText){analysisProgress=snapshot;analysisUpdated=DateTime.UtcNow;}
        }
        private void RefreshAnalysisProgress()
        {
            WorkshopAnalysisProgress p;DateTime updated;string line;
            lock(logText){p=analysisProgress;updated=analysisUpdated;line=newest;}
            double elapsed=analysisWatch.Elapsed.TotalSeconds;
            double age=Math.Max(0,(DateTime.UtcNow-updated).TotalSeconds);
            string phase=p==null?T("准备分析","Preparing"):p.Stage==3?T("正在整理颗粒表","Finalizing grain table"):
                p.Stage==1?T("场景检测 (1/2)","Scene detection (1/2)"):
                analysisScenes?T("提取颗粒 (2/2)","Extracting (2/2)"):T("提取颗粒","Extracting");
            if(p!=null&&p.Draining&&p.Stage!=3)phase+=T(" · 分析器收尾"," · Analyzer finalizing");
            bool active=p!=null&&!p.Draining&&age<10;
            bool known=active&&!double.IsNaN(p.Fraction);
            string percent=known?(p.Fraction*100).ToString("0.0",CultureInfo.InvariantCulture)+"%":"--%";
            double eta=active&&!double.IsNaN(p.Remaining)?Math.Max(0,p.Remaining-age):double.NaN;
            string finish="--:--:--";
            DateTime now=DateTime.Now;
            if(!double.IsNaN(eta)&&!double.IsInfinity(eta)&&eta>=0&&eta<(DateTime.MaxValue-now).TotalSeconds-1)
            {
                DateTime when=now.AddSeconds(eta);
                finish=when.ToString(when.Date==now.Date?"HH:mm:ss":"MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
            }
            string speed=active&&p.Fps>0?p.Fps.ToString("0.0",CultureInfo.InvariantCulture)+" fps":"-- fps";
            bool scenePass=p!=null&&p.Stage==1;
            analysisStatus.Text=phase+"  ·  "+percent+"  ·  "+speed+
                "\r\n"+T("已耗时  ","Elapsed  ")+ElapsedText(elapsed)+
                "\r\n"+(scenePass?T("本阶段剩余  ","Stage remaining  "):T("预计剩余  ","Remaining ~  "))+ElapsedText(eta)+
                "\r\n"+(scenePass?T("本阶段预计结束  ","Stage finish ~  "):T("预计完成  ","Finish ~  "))+finish;
            if(!string.IsNullOrEmpty(line)&&status.Text!=line)status.Text=line;
            if(known)
            {
                if(analysisBar.Style!=ProgressBarStyle.Continuous){analysisBar.MarqueeAnimationSpeed=0;analysisBar.Style=ProgressBarStyle.Continuous;}
                analysisBar.Maximum=1000;analysisBar.Value=Math.Max(0,Math.Min(999,(int)(p.Fraction*1000)));
            }
            else if(analysisBar.Style!=ProgressBarStyle.Marquee){analysisBar.Style=ProgressBarStyle.Marquee;analysisBar.MarqueeAnimationSpeed=30;}
        }
        // Only newly extracted originals need protection. A derived export or
        // a temporary task table is not a permanent, lossless copy of that original.
        private bool NeedsSave {get{return unsavedExtraction&&table!=null;}}
        private void ConfirmUnsaved(Action proceed)
        {
            if(busy||confirmingDiscard)return;
            if(!NeedsSave){proceed();return;}
            previewDelay.Stop();
            DialogResult answer;
            confirmingDiscard=true;
            try
            {
                answer=FgsMessageBox.Show(this,
                    T("新提取的完整颗粒表尚未保存。继续将丢失原始提取成果。\r\n\r\n是：保存完整颗粒表（100% 原始强度）后继续。\r\n否：不保存，继续。\r\n取消：保留当前颗粒表。",
                      "The newly extracted full grain table has not been saved. Continuing will discard the original extraction.\r\n\r\nYes: save the complete table at original 100% strength, then continue.\r\nNo: continue without saving.\r\nCancel: keep the current table."),
                    T("未保存的颗粒表","Unsaved grain table"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button3);
            }
            finally{confirmingDiscard=false;}
            if(answer==DialogResult.Yes)SaveCore(false,true,proceed);
            else if(answer==DialogResult.No)proceed();
        }
        private void CloseConfirmed(DialogResult result)
        {
            closeConfirmed=true;
            DialogResult=result==DialogResult.None?DialogResult.Cancel:result;
            Close();
        }
        private void ProtectClose(object sender,FormClosingEventArgs e)
        {
            if(closeConfirmed)return;
            if(busy){e.Cancel=true;closing=true;RequestCancel();return;}
            closing=false;
            if(!NeedsSave)return;
            e.Cancel=true;
            DialogResult result=DialogResult;
            DialogResult=DialogResult.None;
            if(confirmingDiscard||closePromptPending)return;
            closePromptPending=true;previewDelay.Stop();
            BeginInvoke((MethodInvoker)delegate{
                closePromptPending=false;
                if(!IsDisposed&&!Disposing)ConfirmUnsaved(delegate{CloseConfirmed(result);});
            });
        }
        private void RequestCancel()
        {
            if(cancellation==null||cancellation.IsCancellationRequested)return;
            previewPending=false;cancellation.Cancel();UpdateState();cancel.Enabled=false;status.Text=T("正在停止并清理临时文件…","Stopping and cleaning temporary files...");
            lock(logText)newest="";
            if(analysisWatch!=null){analysisBar.MarqueeAnimationSpeed=0;analysisStatus.Text=T("正在取消 · 已耗时 ","Cancelling · Elapsed ")+ElapsedText(analysisWatch.Elapsed.TotalSeconds);}
        }
        private void Job(string phase,Func<CancellationToken,Action<string>,Action> run,Action abandoned=null,bool trackAnalysis=false,bool previewJob=false)
        {
            if(busy)return;
            previewDelay.Stop();busy=true;previewRendering=previewJob;previewPending=false;cancellation=new CancellationTokenSource();var own=cancellation;
            lock(logText){logText.Clear();newest=phase;logText.AppendLine(phase);analysisProgress=null;analysisUpdated=DateTime.UtcNow;}
            progress.Style=ProgressBarStyle.Marquee;
            if(trackAnalysis)
            {
                analysisWatch=System.Diagnostics.Stopwatch.StartNew();
                analysisStatus.Text=phase;
                analysisBar.Style=ProgressBarStyle.Marquee;analysisBar.MarqueeAnimationSpeed=30;analysisPanel.Visible=true;
            }
            status.Text=phase;UpdateState();
            var worker=new Thread(delegate(){
                Action success=null;Exception failure=null;bool wasCancelled=false;
                try{success=run(own.Token,AddLog);}
                catch(OperationCanceledException){wasCancelled=true;}
                catch(Exception ex){if(own.IsCancellationRequested)wasCancelled=true;else{failure=ex;AddLog(ex.ToString());}}
                try{BeginInvoke(new Action(delegate{
                    if(trackAnalysis&&analysisWatch!=null)
                    {
                        analysisWatch.Stop();string elapsed=ElapsedText(analysisWatch.Elapsed.TotalSeconds);
                        AddLog((wasCancelled?T("提取已取消","Extraction cancelled"):failure!=null?T("提取失败","Extraction failed"):T("提取完成","Extraction complete"))+T("  ·  总耗时 ","  ·  Total elapsed ")+elapsed);
                        analysisWatch=null;analysisBar.MarqueeAnimationSpeed=0;analysisPanel.Visible=false;
                    }
                    bool rerender=previewRendering&&previewPending&&!own.IsCancellationRequested&&!wasCancelled&&!closing;
                    busy=false;previewRendering=false;previewPending=false;cancellation=null;own.Dispose();UpdateState();
                    if(wasCancelled)status.Text=T("已取消。","Cancelled.");
                    else if(failure!=null)status.Text=failure.Message;
                    else if(success!=null)TryUi(success);
                    if(closing)Close();else if(rerender)QueuePreview();
                }));}catch(InvalidOperationException){own.Dispose();if(abandoned!=null)abandoned();}
            });worker.IsBackground=true;worker.Name="FGS Grain Workshop";worker.Start();
        }
        private void Import()
        {
            string p=PickFile(T("导入 AV1 颗粒表","Import AV1 grain table"),"Grain table (*.tbl;*.txt)|*.tbl;*.txt|All files|*.*");
            if(p.Length==0)return;
            LoadTable(p);
        }
        private void LoadTable(string p)
        {
            ConfirmUnsaved(delegate{Job(T("正在解析颗粒表…","Parsing grain table..."),delegate(CancellationToken token,Action<string> log){
                GrainTable parsed=WorkshopCore.ReadCancellable(p,token);token.ThrowIfCancellationRequested();
                return delegate{SetModel(parsed,null,p);status.Text=T("颗粒表已载入。","Table loaded.");QueuePreview();};
            });});
        }
        private void Extract()
        {
            TryUi(delegate{
                string path=source.Text;ulong a=WorkshopCore.ParseSeconds(start.Text);ulong? b=string.IsNullOrWhiteSpace(end.Text)?(ulong?)null:WorkshopCore.ParseSeconds(end.Text);
                bool scene=scenes.Checked,seed=optimized.Checked;
                var config=new FgsConfig(root,null);
                string workRoot=WorkshopCore.AnalysisWorkRoot(path,config.Get("TEMP_MODE"),config.Get("TEMP_CUSTOM_DIR"));
                ConfirmUnsaved(delegate{
                analysisScenes=scene;
                Job(T("正在准备分析…","Preparing analysis..."),delegate(CancellationToken token,Action<string> log){
                    bool useLocalHashes;
                    string tools = WorkshopCore.ResolveAnalyzerDirectory(root, out useLocalHashes);
                    WorkshopResult result=WorkshopCore.AnalyzeWithProgress(ffmpeg,tools,useLocalHashes,path,a,b,scene,seed,token,log,workRoot,PublishAnalysisProgress);
                    return delegate{SetModel(result.Table,result.Media,result.Source);unsavedExtraction=true;status.Text=T("提取完成 · 请保存颗粒表。","Extraction complete · Save the grain table.");QueuePreview();};
                },null,true);});
            });
        }
        private ulong SelectedTick()
        {
            if(table==null)throw new InvalidOperationException("No table.");
            ulong value=WorkshopCore.ParseSeconds(tick.Text);
            GrainEvent e=value<horizon?table.At(value):null;
            if(e==null||!e.Enabled)throw new InvalidDataException(T("当前位置无有效颗粒，请选择有效时间。","No active grain at this position."));
            return value;
        }
        private static Bitmap DecodeBitmap(byte[] bytes){using(var s=new MemoryStream(bytes))using(var image=Image.FromStream(s))return new Bitmap(image);}
        private void ReplacePictures(byte[] cleanBytes,byte[] grainBytes)
        {
            // Decode the complete pair first. Neither a slow render nor a failed
            // decode may blank the last valid preview or split the comparison.
            Bitmap nextClean=null,nextGrain=null;
            try{
                nextClean=DecodeBitmap(cleanBytes);nextGrain=DecodeBitmap(grainBytes);
            }catch{
                if(nextClean!=null)nextClean.Dispose();if(nextGrain!=null)nextGrain.Dispose();throw;
            }
            Image oldClean=clean.Image,oldGrain=grain.Image;
            clean.Image=nextClean;grain.Image=nextGrain;SyncPictures();
            if(oldClean!=null)oldClean.Dispose();if(oldGrain!=null)oldGrain.Dispose();
        }
        private void Render()
        {
            TryUi(delegate{
                previewDelay.Stop();
                ulong value=SelectedTick(),targetTick=target.Text.Length==0?0:WorkshopCore.ParseSeconds(targetTime.Text);
                string p=target.Text;int percent=strength.Value;GrainTable model=table;MediaProbeInfo info=media;
                Job(T("GPU 预览…","GPU preview..."),delegate(CancellationToken token,Action<string> log){
                    string work=WorkshopCore.NewWork();
                    try{
                        WorkshopCore.PreviewGpu(root,ffmpeg,gpuCache,model,value,percent,info,p,targetTick,work,token,log);
                        byte[] a=File.ReadAllBytes(Path.Combine(work,"clean.bmp")),b=File.ReadAllBytes(Path.Combine(work,"grain.bmp"));
                        return delegate{
                            SetTargetDuration(p.Length==0?null:gpuCache.Info);UpdateState();
                            // Do not display an older frame/model under a newer timeline position.
                            if(WorkshopCore.ParseSeconds(tick.Text)!=value||(p.Length!=0&&WorkshopCore.ParseSeconds(targetTime.Text)!=targetTick))return;
                            ReplacePictures(a,b);
                            status.Text=T("GPU · 原始像素 · HDR 仅显示时映射","GPU · Native pixels · HDR display mapping only");};
                    }finally{WorkshopCore.Clean(work);}
                },previewJob:true);
            });
        }
        private ulong ReadTime(ThemeTextBox field,string caption)
        {
            try{return WorkshopCore.ParseSeconds(field.Text);}
            catch(ArgumentException){field.Focus();throw new ArgumentException(caption+T("：请输入秒数或 HH:MM:SS。",": Enter seconds or HH:MM:SS."));}
            catch(OverflowException){field.Focus();throw new ArgumentException(caption+T("：时间超出范围。",": Time out of range."));}
        }
        private void ValidateLoop(ulong a,ulong b)
        {
            if(b<=a){loopEnd.Focus();throw new ArgumentException(T("选段终点必须大于起点。","Loop end must be later than start."));}
            var list=table.Events;ulong last=list[list.Count-1].End;
            if(b>last){loopEnd.Focus();throw new ArgumentException(T("选段终点超出颗粒表覆盖范围，最大：","Loop end exceeds table coverage; maximum: ")+ClockText(last));}
            bool covered=false;
            foreach(GrainEvent e in list){if(e.Start>=b)break;if(Math.Max(a,e.Start)<Math.Min(b,e.End)){covered=true;break;}}
            if(!covered){loopStart.Focus();throw new ArgumentException(T("选段范围内没有颗粒记录。","No grain records in the selected interval."));}
        }
        private void Save(bool forTask)
        {
            if(forTask)ConfirmUnsaved(delegate{SaveCore(true,false,null);});
            else SaveCore(false,false,null);
        }
        private void SaveCore(bool forTask,bool fullOriginal,Action afterSave)
        {
            TryUi(delegate{
                if(busy)return;
                if(table==null)return;
                if(forTask&&!apply.Enabled)throw new InvalidOperationException("Workshop current task is not eligible.");
                int kind=fullOriginal?0:mode.SelectedIndex,percent=fullOriginal?100:strength.Value;GrainTable input=table;
                ulong a=0,b=0,d=0,p=0;
                if(kind==1){a=ReadTime(loopStart,T("选段起点","Loop start"));b=ReadTime(loopEnd,T("选段终点","Loop end"));ValidateLoop(a,b);d=ReadTime(length,T("目标时长","Duration"));}
                else if(kind==2){p=SelectedTick();d=ReadTime(length,T("目标时长","Duration"));}
                if(kind!=0&&d==0)throw new ArgumentException(T("目标时长必须大于零。","Duration must be positive."));
                string library=Path.Combine(root,"_AV1_Grain_Tables","Workshop");
                string donor=Path.GetFileNameWithoutExtension(provenance);
                if(string.IsNullOrWhiteSpace(donor))donor="Workshop";
                if(donor.Length>64)donor=donor.Substring(0,64);
                donor=donor.TrimEnd(' ','.');
                if(donor.Length==0)donor="Workshop";
                string stem=donor+"_"+(kind==0?"Full":kind==1?"Loop":"Model")+"_S"+percent;
                string name=stem+".tbl";
                string destination;
                if(forTask)destination=WorkshopTemporaryTables.Allocate(stem);
                else
                {
                    Directory.CreateDirectory(library);
                    using(var dialog=new SaveFileDialog{Title=T("保存颗粒表（不覆盖既有文件）","Save grain table (no overwrite)"),Filter="AV1 grain table (*.tbl)|*.tbl",DefaultExt="tbl",AddExtension=true,OverwritePrompt=false,InitialDirectory=library,FileName=name})
                    {if(dialog.ShowDialog(this)!=DialogResult.OK)return;destination=dialog.FileName;}
                    if(WorkshopTemporaryTables.IsInTemporaryStorage(destination))
                        throw new InvalidDataException(T("请将永久颗粒表保存到其他目录。","Choose a different directory for a permanent grain table."));
                }
                if(WorkshopTaskTable.IsBound(destination))throw new InvalidDataException("Reserved Workshop task filename; save an ordinary .tbl instead.");
                SaveTo(input,destination,forTask,kind,a,b,d,p,percent,afterSave);
            });
        }
        private void SaveTo(GrainTable input,string destination,bool forTask,int kind,ulong a,ulong b,ulong d,ulong p,int percent,Action afterSave)
        {
            Job(forTask?T("正在生成任务临时颗粒表…","Preparing temporary task grain table..."):T("正在保存颗粒表…","Saving grain table..."),
                    delegate(CancellationToken token,Action<string> log){
                    try { WorkshopCore.SaveCreative(input,destination,kind,a,b,d,p,percent,token); }
                    catch { if(forTask)WorkshopTemporaryTables.AbandonCreation(destination); throw; }
                    if(!forTask)
                        return delegate{
                            SavedAny=true;
                            if(kind==0&&percent==100&&object.ReferenceEquals(input,table))unsavedExtraction=false;
                            status.Text=T("已保存：","Saved: ")+destination;
                            if(afterSave!=null&&!closing&&!token.IsCancellationRequested)afterSave();
                        };
                    return delegate{
                        // A late cancel/close must not change the owner or retain the newly created task resource.
                        if(closing||token.IsCancellationRequested){WorkshopTemporaryTables.AbandonCreation(destination);return;}
                        AppliedTable=destination;AppliedStrength=100;
                        CloseConfirmed(DialogResult.OK);
                    };
            }, forTask?(Action)delegate{WorkshopTemporaryTables.AbandonCreation(destination);}:null);
        }
    }
}
