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
        private byte[] pixels;
        public bool DarkTheme {get;set;}
        internal event Action<ulong> Seeked;
        internal WorkshopCoverageStrip(){DoubleBuffered=true;ResizeRedraw=true;Height=28;Cursor=Cursors.Hand;AccessibleName="Grain coverage";}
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
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button!=MouseButtons.Left||limit==0)return;
            decimal f=(decimal)Math.Max(0,Math.Min(Math.Max(1,Width-16),e.X-8))/Math.Max(1,Width-16);
            ulong tick=(ulong)decimal.Floor(f*(limit-1));
            Mark(tick);if(Seeked!=null)Seeked(tick);
        }
    }

    internal sealed class NativeGrainWorkshopForm : SettingsDialogForm
    {
        private readonly string root,ffmpeg,grav,tools,currentInput;
        private ulong currentTargetStart;
        private readonly bool zh;
        private readonly ThemeTextBox source=new ThemeTextBox(),start=new ThemeTextBox(),end=new ThemeTextBox(),
            tick=new ThemeTextBox(),target=new ThemeTextBox(),targetTime=new ThemeTextBox(),length=new ThemeTextBox(),
            loopStart=new ThemeTextBox(),loopEnd=new ThemeTextBox();
        private readonly ThemeButton browse=new ThemeButton(),analyze=new ThemeButton(),import=new ThemeButton(),random=new ThemeButton(),
            chooseTarget=new ThemeButton(),currentTarget=new ThemeButton(),clearTarget=new ThemeButton(),preview=new ThemeButton(),save=new ThemeButton(),apply=new ThemeButton(),cancel=new ThemeButton(),close=new ThemeButton(),logs=new ThemeButton();
        private readonly ThemeCheckBox scenes=new ThemeCheckBox(),optimized=new ThemeCheckBox(),actualSize=new ThemeCheckBox();
        private readonly ThemeComboBox mode=new ThemeComboBox();
        private readonly ThemeTrackBar strength=new ThemeTrackBar();
        private readonly ThemeLabel summary=new ThemeLabel(),strengthValue=new ThemeLabel(),status=new ThemeLabel(),positionInfo=new ThemeLabel(),modeInfo=new ThemeLabel();
        private readonly WorkshopCoverageStrip coverage=new WorkshopCoverageStrip();
        private readonly PictureBox clean=new PictureBox(),grain=new PictureBox();
        private readonly ProgressBar progress=new ProgressBar();
        private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        private readonly StringBuilder logText=new StringBuilder();
        private string newest="";
        private CancellationTokenSource cancellation;
        private GrainTable table;
        private MediaProbeInfo media;
        private string provenance="";
        private ulong horizon;
        private bool busy,closing;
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
                    length.Text=d.ToString("0.#######",CultureInfo.InvariantCulture);
                else length.Text="";
            }
            UpdateState();
        }
        private string T(string cn,string en){return zh?cn:en;}
        private static void Stretch(Control c){c.Dock=DockStyle.Fill;c.Margin=new Padding(4);}
        private ThemeLabel LabelText(string text)
        {return new ThemeLabel{Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=new Padding(4)};}
        private void Row(TableLayoutPanel panel,int row,string label,Control field,Control tail=null)
        {
            panel.Controls.Add(LabelText(label),0,row);Stretch(field);panel.Controls.Add(field,1,row);
            if(tail==null)panel.SetColumnSpan(field,2);else{Stretch(tail);panel.Controls.Add(tail,2,row);}
        }
        private void Full(TableLayoutPanel panel,int row,Control field)
        {Stretch(field);panel.Controls.Add(field,0,row);panel.SetColumnSpan(field,3);}
        private SettingsFlowPanel Buttons(params Control[] items)
        {
            var flow=new SettingsFlowPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
            foreach(Control c in items){c.AutoSize=true;c.Margin=new Padding(3,2,3,2);flow.Controls.Add(c);}
            return flow;
        }
        internal NativeGrainWorkshopForm(string appRoot,string ffmpegPath,string gravPath,string initialSource,string language)
            :base(false)
        {
            root=appRoot;ffmpeg=ffmpegPath;grav=gravPath;tools=Path.Combine(root,"GrainWorkshop_TestTools");
            zh=string.Equals(language,"zh-CN",StringComparison.OrdinalIgnoreCase);
            Text=T("颗粒工坊 · Grain Workshop (GW04-A 测试)","Grain Workshop (GW04-A test)");
            Name="GRAIN_WORKSHOP";AutoScaleMode=AutoScaleMode.Dpi;
            Size=new Size(1200,780);MinimumSize=new Size(1000,700);StartPosition=FormStartPosition.CenterParent;
            RestoreSize();
            Rectangle screen=Screen.FromPoint(Cursor.Position).WorkingArea;
            Size=new Size(Math.Max(MinimumSize.Width,Math.Min(Size.Width,screen.Width)),Math.Max(MinimumSize.Height,Math.Min(Size.Height,screen.Height)));
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(10),ColumnCount=2,RowCount=3};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,37));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,63));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            Controls.Add(layout);
            var left=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=13,Margin=new Padding(0,0,8,0)};
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,104));left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));left.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,82));
            for(int i=0;i<12;i++)left.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
            left.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.Controls.Add(left,0,0);
            currentInput=File.Exists(initialSource)?initialSource:"";
            source.ReadOnly=true;source.Text=currentInput;
            browse.Text=T("选择…","Browse");start.Text="0";end.Text="";
            Row(left,0,T("分析素材","Source"),source,browse);
            Row(left,1,T("开始 / 秒","Start / s"),start);
            Row(left,2,T("结束 / 秒","End / s"),end);
            scenes.Text=T("场景检测（额外一遍分析）","Scene detection (extra pass)");scenes.Checked=false;
            optimized.Text=T("优化种子序列 (-1)","Optimized seed sequence (-1)");optimized.Checked=true;
            Full(left,3,scenes);Full(left,4,optimized);
            analyze.Text=T("提取颗粒","Extract grain");import.Text=T("导入已有表…","Import table...");
            Full(left,5,Buttons(analyze,import));
            mode.DropDownStyle=ComboBoxStyle.DropDownList;
            mode.Items.AddRange(new object[]{T("完整颗粒表","Full grain table"),T("风格移植 · 动态循环","Style · dynamic loop"),T("风格移植 · 单一模型","Style · selected model")});
            mode.SelectedIndex=1;
            Row(left,6,T("保存模式","Save mode"),mode);
            loopStart.Text="0";loopEnd.Text="";length.Text="60";
            Row(left,7,T("循环起点","Loop start"),loopStart);
            Row(left,8,T("循环终点","Loop end"),loopEnd);
            Row(left,9,T("目标时长","Duration"),length);
            modeInfo.TextAlign=ContentAlignment.MiddleLeft;modeInfo.AutoEllipsis=true;Full(left,10,modeInfo);
            Full(left,11,LabelText(T("自动强度分析 · 不默认降噪","Automatic estimation · no default denoise")));
            summary.TextAlign=ContentAlignment.TopLeft;summary.Text=T("选择素材提取，或直接导入已有颗粒表。\r\n结束时间留空表示到 EOF。","Extract from a video, or import a grain table.\r\nBlank end means EOF.");Full(left,12,summary);

            var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=9,Margin=Padding.Empty};
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute,28));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            for(int i=2;i<9;i++)right.RowStyles.Add(new RowStyle(SizeType.Absolute,i==2?28:35));
            layout.Controls.Add(right,1,0);
            right.Controls.Add(LabelText(T("目标底图（保留像素颗粒）","Target base (pixel grain retained)")),0,0);right.Controls.Add(LabelText(T("目标 + 选定颗粒模型","Target + selected grain model")),1,0);
            foreach(var pic in new[]{clean,grain}){pic.Dock=DockStyle.Fill;pic.Margin=new Padding(3);pic.SizeMode=PictureBoxSizeMode.Zoom;pic.BackColor=Color.Black;}
            right.Controls.Add(clean,0,1);right.Controls.Add(grain,1,1);
            right.Controls.Add(coverage,0,2);coverage.Dock=DockStyle.Fill;right.SetColumnSpan(coverage,2);
            var seek=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
            seek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));seek.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));seek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));
            seek.Controls.Add(LabelText(T("模型时间 / 秒","Model time / s")),0,0);Stretch(tick);tick.Text="0";seek.Controls.Add(tick,1,0);
            random.Text=T("随机有效点","Random");Stretch(random);seek.Controls.Add(random,2,0);
            right.Controls.Add(seek,0,3);right.SetColumnSpan(seek,2);
            positionInfo.AutoEllipsis=true;positionInfo.Dock=DockStyle.Fill;positionInfo.TextAlign=ContentAlignment.MiddleLeft;right.Controls.Add(positionInfo,0,4);right.SetColumnSpan(positionInfo,2);
            var targetRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
            targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,90));targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,74));
            target.ReadOnly=true;target.Text=currentInput;Stretch(target);targetRow.Controls.Add(target,0,0);
            currentTarget.Text=T("当前输入","Current input");chooseTarget.Text=T("其它视频…","Other video...");clearTarget.Text=T("中性底图","Ramp");
            Stretch(currentTarget);Stretch(chooseTarget);Stretch(clearTarget);targetRow.Controls.Add(currentTarget,1,0);targetRow.Controls.Add(chooseTarget,2,0);targetRow.Controls.Add(clearTarget,3,0);
            right.Controls.Add(targetRow,0,5);right.SetColumnSpan(targetRow,2);
            var targetSeek=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
            targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));targetSeek.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,114));
            targetTime.Text="0";targetSeek.Controls.Add(LabelText(T("目标时间 / 秒","Target time / s")),0,0);Stretch(targetTime);targetSeek.Controls.Add(targetTime,1,0);
            actualSize.Text=T("1:1 像素","1:1 pixels");Stretch(actualSize);targetSeek.Controls.Add(actualSize,2,0);
            right.Controls.Add(targetSeek,0,6);right.SetColumnSpan(targetSeek,2);
            var slider=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
            slider.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));slider.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));slider.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,65));
            strength.Minimum=1;strength.Maximum=100;strength.Value=100;strength.TickFrequency=10;strength.AutoSize=false;Stretch(strength);
            strengthValue.Text="100%";strengthValue.Dock=DockStyle.Fill;strengthValue.TextAlign=ContentAlignment.MiddleLeft;
            slider.Controls.Add(LabelText(T("颗粒强度","Strength")),0,0);slider.Controls.Add(strength,1,0);slider.Controls.Add(strengthValue,2,0);
            right.Controls.Add(slider,0,7);right.SetColumnSpan(slider,2);
            preview.Text=T("生成预览 (CPU)","Render preview (CPU)");right.Controls.Add(Buttons(preview),0,8);right.SetColumnSpan(right.GetControlFromPosition(0,8),2);

            var stat=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            stat.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));stat.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,145));
            status.Text=T("就绪。预览目标与分析源独立；AV1 原有合成颗粒关闭，像素颗粒保留。","Ready. Target is independent of analysis source; existing AV1 synthesized grain off, pixel grain retained.");status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;
            progress.Dock=DockStyle.Fill;progress.Margin=new Padding(5,8,5,8);progress.Style=ProgressBarStyle.Marquee;progress.MarqueeAnimationSpeed=0;progress.Visible=false;
            stat.Controls.Add(status,0,0);stat.Controls.Add(progress,1,0);layout.Controls.Add(stat,0,1);layout.SetColumnSpan(stat,2);
            save.Text=T("保存至颗粒图库…","Save grain table...");cancel.Text=T("取消任务","Cancel task");close.Text=T("关闭","Close");logs.Text=T("任务日志","Task log");
            apply.Text=T("应用到当前任务","Apply to current task");
            var bottom=Buttons(save,apply,cancel,logs,close);layout.Controls.Add(bottom,0,2);layout.SetColumnSpan(bottom,2);
            browse.Click+=delegate{ChooseSource();};import.Click+=delegate{Import();};analyze.Click+=delegate{Extract();};
            random.Click+=delegate{TryUi(RandomPosition);};coverage.Seeked+=delegate(ulong value){tick.Text=WorkshopCore.Seconds(value);};
            tick.TextChanged+=delegate{UpdatePosition();ClearPictures();};mode.SelectedIndexChanged+=delegate{UpdateState();};
            chooseTarget.Click+=delegate{ChooseTarget();};currentTarget.Click+=delegate{SelectTarget(currentInput,currentTargetStart);};clearTarget.Click+=delegate{SelectTarget("",0);};
            targetTime.TextChanged+=delegate{ClearPictures();};strength.ValueChanged+=delegate{strengthValue.Text=strength.Value+"%";ClearPictures();};
            actualSize.CheckedChanged+=delegate{clean.SizeMode=grain.SizeMode=actualSize.Checked?PictureBoxSizeMode.CenterImage:PictureBoxSizeMode.Zoom;};
            preview.Click+=delegate{Render();};save.Click+=delegate{Save(false);};apply.Click+=delegate{Save(true);};cancel.Click+=delegate{RequestCancel();};close.Click+=delegate{Close();};logs.Click+=delegate{ShowLog();};
            timer.Interval=150;timer.Tick+=delegate{lock(logText){if(busy&&cancellation!=null&&!cancellation.IsCancellationRequested&&!string.IsNullOrEmpty(newest))status.Text=newest;}};
            timer.Start();
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy){e.Cancel=true;closing=true;RequestCancel();}};
            FormClosed+=delegate{timer.Stop();timer.Dispose();ClearPictures();SaveSize();};
            UpdateState();
        }
        private void RestoreSize()
        {
            try{string[] v=new FgsConfig(root,null).Get("GRAIN_WORKSHOP_SIZE").Split(',');int w,h;
                if(v.Length==2&&int.TryParse(v[0],out w)&&int.TryParse(v[1],out h))
                {Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;Size=new Size(Math.Max(MinimumSize.Width,Math.Min(w,area.Width)),Math.Max(MinimumSize.Height,Math.Min(h,area.Height)));}}
            catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.Message);}
        }
        private void SaveSize()
        {
            try{Size s=WindowState==FormWindowState.Normal?Size:RestoreBounds.Size;new FgsConfig(root,null).SaveValue("GRAIN_WORKSHOP_SIZE",s.Width+","+s.Height);}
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
                form.Controls.Add(new ThemeLogFrame(box){Dock=DockStyle.Fill});MainForm.AttachOwnedTheme(form,this,box);form.ShowDialog(this);
            }
        }
        private string PickFile(string title,string filter)
        {
            using(var d=new OpenFileDialog{Title=title,Filter=filter,CheckFileExists=true,Multiselect=false})
                return d.ShowDialog(this)==DialogResult.OK?d.FileName:"";
        }
        private void ChooseSource()
        {
            string p=PickFile(T("选择颗粒分析素材","Choose analysis source"),T("视频文件","Video files")+"|*.mkv;*.mp4;*.mov;*.avi;*.ts;*.m2ts;*.webm;*.y4m;*.ivf;*.vob|"+T("所有文件","All files")+"|*.*");
            if(p.Length==0)return;source.Text=p;start.Text="0";end.Text="";SetModel(null,null,"");
        }
        internal void SetCurrentTargetStart(ulong value)
        {
            currentTargetStart=value;
            if(currentInput.Length>0)SelectTarget(currentInput,currentTargetStart);
        }
        private void SelectTarget(string path,ulong value)
        {
            target.Text=path;targetTime.Text=WorkshopCore.Seconds(value);ClearPictures();UpdateState();
        }
        private void ChooseTarget()
        {
            string p=PickFile(T("选择独立的预览目标视频","Choose an independent preview target"),T("视频文件","Video files")+"|*.mkv;*.mp4;*.mov;*.avi;*.ts;*.m2ts;*.webm;*.y4m;*.ivf|"+T("所有文件","All files")+"|*.*");
            if(p.Length==0)return;
            SelectTarget(p,0);
        }
        private void ClearPictures()
        {
            foreach(var p in new[]{clean,grain}){Image old=p.Image;p.Image=null;if(old!=null)old.Dispose();}
        }
        private void SetModel(GrainTable value,MediaProbeInfo info,string origin)
        {
            table=value;media=info;provenance=origin;ClearPictures();
            if(table==null){horizon=0;coverage.SetTable(null,0);tick.Text="0";summary.Text=T("尚无颗粒表。","No table loaded.");UpdateState();return;}
            var list=table.Events;ulong first=0,last=0;int active=0,disabled=0,gaps=0;bool seen=false;
            foreach(GrainEvent e in list)
            {
                if(e.End<=e.Start)continue;
                if(!seen){first=e.Start;seen=true;}
                if(e.Start>last)gaps++;
                last=e.End;if(e.Enabled)active++;else disabled++;
            }
            horizon=last==ulong.MaxValue?(first>ulong.MaxValue-60*GrainTable.TicksPerSecond?ulong.MaxValue:first+60*GrainTable.TicksPerSecond):last;
            coverage.SetTable(table,horizon);loopStart.Text=WorkshopCore.Seconds(first);loopEnd.Text=last==ulong.MaxValue?"":WorkshopCore.Seconds(last);
            string signal=info==null?T("导入表：信号、尺寸未知；中性预览按 SDR BT.709 1920×1080","Imported: signal/size unknown; SDR BT.709 1920x1080 ramp"):
                info.Width+"x"+info.Height+" · "+info.PixelFormat+" · "+(info.IsHdr?info.ColorTransfer:"SDR")+" · "+info.ColorRange;
            summary.Text=Path.GetFileName(origin)+"\r\n"+signal+"\r\n"+T("有效 / 禁用 / 空洞：","Active / disabled / gaps: ")+active+" / "+disabled+" / "+gaps+
                "\r\n"+T("覆盖：","Coverage: ")+WorkshopCore.Seconds(first)+" – "+(last==ulong.MaxValue?"∞":WorkshopCore.Seconds(last))+" s";
            if(active>0)RandomPosition();else tick.Text=WorkshopCore.Seconds(first);
            UpdatePosition();UpdateState();
        }
        private void RandomPosition()
        {
            if(table==null)throw new InvalidOperationException("No table.");
            tick.Text=WorkshopCore.Seconds(table.PickActiveTick(horizon,rng.NextDouble()));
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
                    T("有效颗粒 · Seed ","Active grain · Seed ")+e.Seed+" · "+WorkshopCore.Seconds(e.Start)+" – "+(e.End==ulong.MaxValue?"∞":WorkshopCore.Seconds(e.End))+" s";
            }
            catch(Exception){positionInfo.Text=T("时间格式无效。","Invalid time.");}
        }
        private void UpdateState()
        {
            bool ready=!busy,has=table!=null;
            foreach(Control c in new Control[]{browse,source,start,end,scenes,optimized,analyze,import,mode,chooseTarget,clearTarget,strength,tick,coverage,actualSize})
                c.Enabled=ready;
            analyze.Enabled=ready&&source.Text.Length>0;
            random.Enabled=preview.Enabled=save.Enabled=ready&&has;
            apply.Enabled=ready&&has&&applyMedia!=null;
            strength.Enabled=tick.Enabled=coverage.Enabled=ready&&has;
            loopStart.Enabled=loopEnd.Enabled=ready&&has&&mode.SelectedIndex==1;
            length.Enabled=ready&&has&&mode.SelectedIndex!=0;
            currentTarget.Enabled=ready&&File.Exists(currentInput);
            targetTime.Enabled=ready&&target.Text.Length>0;
            cancel.Enabled=busy;progress.Visible=busy;progress.MarqueeAnimationSpeed=busy?30:0;
            modeInfo.Text=mode.SelectedIndex==0?T("保留原始时间轴，不填补空洞。","Preserve source clock; do not fill gaps."):
                mode.SelectedIndex==1?T("循环指定范围，保留内部空洞。","Repeat the explicit window, preserving gaps."):
                T("采用当前有效模型；不自动选代表帧。","Hold the selected active model.");
            if(applyMedia==null&&applyReason.Length>0)modeInfo.Text+=" "+applyReason;

        }
        private void RequestCancel()
        {
            if(cancellation==null||cancellation.IsCancellationRequested)return;
            cancellation.Cancel();cancel.Enabled=false;status.Text=T("正在停止并清理临时文件…","Stopping and cleaning temporary files...");
            lock(logText)newest="";
        }
        private void Job(string phase,Func<CancellationToken,Action<string>,Action> run)
        {
            if(busy)return;
            busy=true;cancellation=new CancellationTokenSource();var own=cancellation;
            lock(logText){logText.Clear();newest=phase;logText.AppendLine(phase);}
            status.Text=phase;UpdateState();
            var worker=new Thread(delegate(){
                Action success=null;Exception failure=null;bool wasCancelled=false;
                try{success=run(own.Token,AddLog);}
                catch(OperationCanceledException){wasCancelled=true;}
                catch(Exception ex){if(own.IsCancellationRequested)wasCancelled=true;else{failure=ex;AddLog(ex.ToString());}}
                try{BeginInvoke(new Action(delegate{
                    busy=false;cancellation=null;own.Dispose();UpdateState();
                    if(wasCancelled)status.Text=T("已取消。","Cancelled.");
                    else if(failure!=null)status.Text=failure.Message;
                    else if(success!=null)TryUi(success);
                    if(closing)Close();
                }));}catch(InvalidOperationException){own.Dispose();}
            });worker.IsBackground=true;worker.Name="FGS Grain Workshop";worker.Start();
        }
        private void Import()
        {
            string p=PickFile(T("导入 AV1 颗粒表","Import AV1 grain table"),"Grain table (*.tbl;*.txt)|*.tbl;*.txt|All files|*.*");
            if(p.Length==0)return;
            Job(T("正在解析颗粒表…","Parsing grain table..."),delegate(CancellationToken token,Action<string> log){
                GrainTable parsed=WorkshopCore.ReadCancellable(p,token);token.ThrowIfCancellationRequested();
                return delegate{SetModel(parsed,null,p);status.Text=T("颗粒表已载入。","Table loaded.");};
            });
        }
        private void Extract()
        {
            TryUi(delegate{
                string path=source.Text;ulong a=WorkshopCore.ParseSeconds(start.Text);ulong? b=string.IsNullOrWhiteSpace(end.Text)?(ulong?)null:WorkshopCore.ParseSeconds(end.Text);
                bool scene=scenes.Checked,seed=optimized.Checked;
                Job(T("正在准备分析…","Preparing analysis..."),delegate(CancellationToken token,Action<string> log){
                    WorkshopResult result=WorkshopCore.Analyze(ffmpeg,tools,path,a,b,scene,seed,token,log);
                    return delegate{SetModel(result.Table,result.Media,result.Source);status.Text=T("提取完成，已按实际解码 PTS 对齐。","Extraction complete; mapped to decoded PTS.");};
                });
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
        private void Render()
        {
            TryUi(delegate{
                ulong value=SelectedTick(),targetTick=target.Text.Length==0?0:WorkshopCore.ParseSeconds(targetTime.Text);
                string p=target.Text;int percent=strength.Value;GrainTable model=table;MediaProbeInfo info=media;
                ClearPictures();
                Job(T("正在生成同一底图的实际 AV1 预览…","Rendering actual AV1 grain on one shared base..."),delegate(CancellationToken token,Action<string> log){
                    string work=WorkshopCore.NewWork();
                    try{
                        WorkshopCore.Preview(ffmpeg,grav,model,value,percent,info,p,targetTick,work,token,log);
                        byte[] a=File.ReadAllBytes(Path.Combine(work,"clean.png")),b=File.ReadAllBytes(Path.Combine(work,"grain.png"));
                        return delegate{ClearPictures();clean.Image=DecodeBitmap(a);grain.Image=DecodeBitmap(b);
                            status.Text=p.Length==0?T("中性底图技术预览 · HDR 仅显示时映射。","Neutral ramp technical preview; HDR tone mapped for display only."):
                            T("叠加效果预览（不是原片还原）· AV1 原有合成颗粒关闭，像素颗粒保留。","Overlay preview (not source restoration); existing AV1 synthesized grain off, pixel grain retained.");};
                    }finally{WorkshopCore.Clean(work);}
                });
            });
        }
        private void Save(bool forTask)
        {
            TryUi(delegate{
                if(table==null)return;
                if(forTask&&!apply.Enabled)throw new InvalidOperationException("Workshop current task is not eligible.");
                MediaProbeInfo boundTarget=applyMedia;
                int kind=mode.SelectedIndex,percent=strength.Value;GrainTable input=table;
                ulong a=0,b=0,d=0,p=0;
                if(kind==1){a=WorkshopCore.ParseSeconds(loopStart.Text);b=WorkshopCore.ParseSeconds(loopEnd.Text);d=WorkshopCore.ParseSeconds(length.Text);}
                else if(kind==2){p=SelectedTick();d=WorkshopCore.ParseSeconds(length.Text);}
                if(kind!=0&&d==0)throw new ArgumentException(T("目标时长必须大于零。","Duration must be positive."));
                string library=Path.Combine(root,"_AV1_Grain_Tables");
                if(media!=null){string tier=Av1GrainTableSelectionCore.GetAv1GrainTierFromDimensions(media.Width,media.Height);if(tier.Length>0)library=Path.Combine(library,tier);}
                if(forTask)
                {
                    // Use the actual processing target's tier, not the analysis/preview target.
                    library=Path.Combine(root,"_AV1_Grain_Tables",Av1GrainTableSelectionCore.GetAv1GrainTierFromDimensions(boundTarget.Width,boundTarget.Height));
                }
                Directory.CreateDirectory(library);
                string name="Workshop_"+(media==null?"":media.Width+"x"+media.Height+"_")+(kind==0?"Full":kind==1?"Loop":"Model")+"_S"+percent+".tbl";
                string destination;
                if(forTask)destination=Path.Combine(library,"Workshop_"+boundTarget.Width+"x"+boundTarget.Height+"_"+(kind==0?"Full":kind==1?"Loop":"Model")+"_"+"S"+percent+"_"+Guid.NewGuid().ToString("N").Substring(0,12)+".tbl");
                else using(var dialog=new SaveFileDialog{Title=T("保存颗粒表（不覆盖既有文件）","Save grain table (no overwrite)"),Filter="AV1 grain table (*.tbl)|*.tbl",DefaultExt="tbl",AddExtension=true,OverwritePrompt=false,InitialDirectory=library,FileName=name})
                {if(dialog.ShowDialog(this)!=DialogResult.OK)return;destination=dialog.FileName;}
                if(WorkshopTaskTable.IsBound(destination))throw new InvalidDataException("Reserved Workshop task filename; save an ordinary .tbl instead.");
                Job(T("正在保存颗粒表…","Saving grain table..."),delegate(CancellationToken token,Action<string> log){
                    WorkshopCore.SaveCreative(input,destination,kind,a,b,d,p,percent,token);
                    if(!forTask)
                        return delegate{SavedAny=true;status.Text=T("已保存：","Saved: ")+destination;};
                    return delegate{
                        // A late cancel/close must not change the owner or retain the newly created task resource.
                        if(closing||token.IsCancellationRequested){NativeLibraryTools.DeleteTemp(destination);return;}
                        AppliedTable=destination;AppliedStrength=100;SavedAny=true;
                        DialogResult=DialogResult.OK;Close();
                    };
                });
            });
        }
    }
}
