using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FilmGrainStudioPreview
{
    internal enum OutputPreviewStage { Preparing, Live, AfterMux }

    internal sealed class OutputPreviewSample
    {
        internal readonly BridgeExecutionRequest Request;
        internal readonly string Input, Output;
        internal readonly double Seconds, Offset;
        internal readonly bool Finished;

        internal OutputPreviewSample(BridgeExecutionRequest request,string output,double seconds,bool finished)
        {
            Request=request;
            Input=request.PreviewOriginal ?? request.InputFiles[0];
            Output=output;
            Seconds=seconds;
            Offset=request.PreviewOriginalOffset;
            Finished=finished;
        }
    }

    internal sealed class OutputPreviewForm : Form
    {
        private readonly Func<BridgeTaskRequest> currentTask;
        private readonly string ffmpeg, ffprobe;
        private readonly bool chinese;
        private readonly OutputComparisonCanvas canvas;
        private readonly Label status;
        private readonly Button mode;
        private readonly System.Windows.Forms.Timer timer;
        private CancellationTokenSource active;
        private BridgeTaskRequest shownTask;
        private OutputPreviewSample lastSample;
        private bool closed;

        private string T(string zh,string en) {return chinese?zh:en;}

        internal OutputPreviewForm(Func<BridgeTaskRequest> task,string ffmpeg,bool chinese)
        {
            this.currentTask=task;
            this.ffmpeg=ffmpeg;
            ffprobe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
            this.chinese=chinese;
            Text=T("输出实时预览","Live output preview");
            StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(1160,700);
            MinimumSize=new Size(560,320);
            Opacity=0;
            KeyPreview=true;
            canvas=new OutputComparisonCanvas(T("原片","ORIGINAL"),T("输出","FINAL")) {Dock=DockStyle.Fill};
            var footer=new Panel {Dock=DockStyle.Bottom,Height=40,Padding=new Padding(10,5,10,5)};
            status=new ThemeLabel {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            mode=new ThemeButton {Dock=DockStyle.Right,Width=120,Text=T("左右并排","Side by Side")};
            mode.Click+=delegate {ToggleMode();};
            footer.Controls.Add(status);footer.Controls.Add(mode);
            Controls.Add(canvas);Controls.Add(footer);
            KeyDown+=delegate(object sender,KeyEventArgs e)
            {
                if(e.KeyCode==Keys.Space){ToggleMode();e.SuppressKeyPress=true;}
                else if(e.KeyCode==Keys.Left || e.KeyCode==Keys.Right)
                {canvas.MoveSplit(e.KeyCode==Keys.Left?-0.025f:0.025f);e.SuppressKeyPress=true;}
            };
            timer=new System.Windows.Forms.Timer {Interval=2000};
            timer.Tick+=delegate {RefreshComparison();};
            Shown+=delegate {Refresh();Opacity=1;RefreshComparison();timer.Start();};
            FormClosed+=delegate {closed=true;timer.Dispose();if(active!=null)active.Cancel();canvas.SetFrames(null,null);};
        }

        private void ToggleMode()
        {
            canvas.SideBySide=!canvas.SideBySide;
            mode.Text=canvas.SideBySide?T("滑动对照","Slider"):T("左右并排","Side by Side");
            canvas.Invalidate();
        }

        private async void RefreshComparison()
        {
            if(closed)return;
            var task=currentTask();
            if(task!=shownTask)
            {
                shownTask=task;lastSample=null;
                canvas.SetFrames(null,null);
                if(active!=null)active.Cancel();
            }
            if(task==null){status.Text=T("等待编码任务","Waiting for an encode");return;}
            var request=task.ExecutionRequest;
            var result=request.PreviewResult;
            if(result!=null && (result.Cancelled || result.ExitCode!=0 || result.Exception!=null))
            {
                if(active!=null)active.Cancel();
                status.Text=result.Cancelled?T("编码已取消","Encode cancelled"):T("编码失败","Encode failed");
                return;
            }
            var sample=request.PreviewSample;
            if(sample==null)
            {
                string waiting = request.PreviewStage == OutputPreviewStage.AfterMux
                    ? T("此 MP4 任务将在封装完成后显示","This MP4 will be shown after muxing")
                    : request.PreviewStage == OutputPreviewStage.Live
                        ? T("等待首帧可读","Waiting for the first readable frame")
                        : T("等待最终输出阶段","Waiting for the final output stage");
                status.Text=Path.GetFileName(request.InputFiles[0])+"  ·  "+waiting;
                return;
            }
            if(active!=null || sample==lastSample)return;
            lastSample=sample;
            var cancellation=new CancellationTokenSource();
            active=cancellation;
            try
            {
                bool hasPair=canvas.HasPair;
                var frames=await Task.Run(()=>ReadPair(sample,cancellation.Token,hasPair));
                if(closed || cancellation.IsCancellationRequested || currentTask()!=task)
                {frames.Item1.Dispose();frames.Item2.Dispose();return;}
                canvas.SetFrames(frames.Item1,frames.Item2);
                status.Text=Path.GetFileName(sample.Input)+"  ·  "+TimeSpan.FromSeconds(frames.Item3).ToString(@"hh\:mm\:ss\.fff")+
                    "  ·  "+(sample.Finished?T("已完成","Finished"):T("编码中","Encoding"))+
                    "  ·  "+T("空格切换布局","Space switches layout");
            }
            catch(OperationCanceledException) {}
            catch(Exception ex)
            {
                if(!closed && !cancellation.IsCancellationRequested && currentTask()==task)
                {
                    status.Text=sample.Finished?T("预览读取失败　","Preview unavailable  ")+ex.Message:
                        Path.GetFileName(sample.Input)+"  ·  "+T("等待可读取的输出帧","Waiting for a readable output frame");
                }
            }
            finally {active=null;cancellation.Dispose();}
        }

        private Tuple<Bitmap,Bitmap,double> ReadPair(OutputPreviewSample sample,CancellationToken cancel,bool canvasHasPair)
        {
            string dir=Path.Combine(Path.GetTempPath(),"FGS_OutputPreview_"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var input=Probe(sample.Input,dir,cancel);
                string final=Path.Combine(dir,"final.png"), original=Path.Combine(dir,"original.png");
                double seconds=sample.Seconds;
                // Release Windows read handles before the execution worker renames a staged output.
                lock (sample.Request.OutputPreviewReadSync)
                {
                    var output=Probe(sample.Output,dir,cancel);
                    try {seconds=ReadFrame(sample.Output,output,seconds,final,dir,cancel);}
                    catch(IOException)
                    {
                        if(seconds<=0 || (!sample.Finished && canvasHasPair))throw;
                        seconds=ReadFrame(sample.Output,output,0,final,dir,cancel);
                    }
                }
                ReadFrame(sample.Input,input,seconds+sample.Offset,original,dir,cancel);
                var before=LoadBitmap(original);
                try{return Tuple.Create(before,LoadBitmap(final),seconds+sample.Offset);}
                catch{before.Dispose();throw;}
            }
            finally {try{Directory.Delete(dir,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }

        private static Bitmap LoadBitmap(string path)
        {using(var image=Image.FromFile(path))return new Bitmap(image);}

        private MediaProbeInfo Probe(string path,string dir,CancellationToken cancel)
        {
            var json=new StringBuilder();
            int rc=NativeLibraryTools.RunProcessEnvironment(ffprobe,new[]{"-v","quiet","-select_streams","v:0",
                "-show_entries","stream=index,codec_type,codec_name,width,height,pix_fmt,field_order,color_range,color_space,color_transfer,color_primaries:format=format_name",
                "-of","json",path},dir,null,7000,cancel,line=>{lock(json)json.AppendLine(line);});
            if(rc!=0)throw new IOException("No readable video header.");
            var media=MediaProbeInfo.Parse(path,json.ToString());
            if(!media.HasVideo)throw new IOException("No readable video stream.");
            return media;
        }

        internal static string FrameFilter(MediaProbeInfo media)
        {
            // Apply the same SDR display transform to PQ/HLG on either side. Use
            // the stream tags of each actual file, so an SDR encode is never tone mapped again.
            string filter=media.IsHdr?HdrColorProcessingCore.DisplayToSdr(media,"hable")+",":"";
            string deinterlace = media.IsInterlaced
                ? SharedHdrPreprocessCore.ResolveDeinterlaceParity("bwdif=mode=send_frame:parity=auto:deint=all,",media)
                : "";
            return deinterlace+filter+"scale=1280:720:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=bicubic:out_range=full,setsar=1,format=rgb24";
        }

        private double ReadFrame(string path,MediaProbeInfo media,double seconds,string destination,string dir,CancellationToken cancel)
        {
            var log=new StringBuilder();
            double frameOffset=0;
            int result=NativeLibraryTools.RunProcessEnvironment(ffmpeg,new[]{"-hide_banner","-nostdin","-v","info","-y",
                "-filter_threads","1","-threads","2","-ss",Math.Max(0,seconds).ToString("0.000",CultureInfo.InvariantCulture),
                "-i",path,"-map","0:v:0","-frames:v","1","-an","-sn","-dn","-vf","showinfo,"+FrameFilter(media),
                "-threads","1",destination},dir,null,10000,cancel,line=>
                {
                    lock(log)
                    {
                        if(line.Contains("Parsed_showinfo"))
                        {
                            var match=Regex.Match(line,@"\bn:\s*0\b.*?\bpts_time:([0-9.eE+-]+)",RegexOptions.CultureInvariant);
                            double value;
                            if(match.Success && double.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out value))
                                frameOffset=value;
                        }
                        if(!line.StartsWith("[Parsed_showinfo",StringComparison.Ordinal) && log.Length<1600)
                            log.AppendLine(line);
                    }
                });
            if(result!=0 || !File.Exists(destination))throw new IOException(log.Length>0?log.ToString().Trim():"Frame not yet available.");
            return Math.Max(0,seconds+frameOffset);
        }
    }

    internal sealed class OutputComparisonCanvas : Control
    {
        private Bitmap left,right;
        private readonly string final;
        // Only enabled by the video enhancement dialog; existing preview consumers are unchanged.
        internal bool LinkedZoom;
        internal event EventHandler ZoomChanged;
        private double linkedScale=1, centerX=.5, centerY=.5;
        private double dragCenterX, dragCenterY;
        private bool linkedSplitDrag;
        private Rectangle linkedDragPane;
        internal bool LinkedZoomed { get { return linkedScale > 1.0001; } }
        private Rectangle LinkedPane(Point point)
        {
            if (!SideBySide || SingleOutput) return ClientRectangle;
            int mid=Width/2;
            return point.X<mid ? new Rectangle(0,0,Math.Max(1,mid-2),Height) :
                new Rectangle(mid+2,0,Math.Max(1,Width-mid-2),Height);
        }
        private double LinkedFit(Rectangle pane)
        {
            return right == null ? 1 : Math.Min(pane.Width / (right.Width * SampleAspect), pane.Height / (double)right.Height);
        }
        private Rectangle LinkedBounds(Rectangle pane)
        {
            double scale=LinkedFit(pane)*linkedScale;
            int w=Math.Max(1,(int)Math.Round(right.Width*SampleAspect*scale));
            int h=Math.Max(1,(int)Math.Round(right.Height*scale));
            return new Rectangle((int)Math.Round(pane.X+pane.Width*.5-centerX*w),
                (int)Math.Round(pane.Y+pane.Height*.5-centerY*h),w,h);
        }
        private void ClampLinked(Rectangle pane)
        {
            var bounds=LinkedBounds(pane);
            double x=Math.Min(.5,pane.Width/(2.0*bounds.Width));
            double y=Math.Min(.5,pane.Height/(2.0*bounds.Height));
            centerX=Math.Max(x,Math.Min(1-x,centerX));
            centerY=Math.Max(y,Math.Min(1-y,centerY));
        }
        private void NotifyLinked()
        {
            Invalidate();
            if(ZoomChanged!=null)ZoomChanged(this,EventArgs.Empty);
        }
        internal void ToggleLinkedZoom()
        {
            if (!HasPair) return;
            var pane=LinkedPane(Point.Empty);
            linkedScale=LinkedZoomed?1:Math.Min(16,Math.Max(1,1/LinkedFit(pane)));
            centerX=centerY=.5;
            NotifyLinked();
        }
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if(LinkedZoom && CanFocus)Focus();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!LinkedZoom || !HasPair) return;
            var pane=LinkedPane(e.Location);
            var old=LinkedBounds(pane);
            double u=(e.X-old.X)/(double)old.Width,v=(e.Y-old.Y)/(double)old.Height;
            linkedScale=Math.Max(1,Math.Min(16,linkedScale*Math.Pow(1.25,e.Delta/120.0)));
            var next=LinkedBounds(pane);
            centerX=u-(e.X-pane.X-pane.Width*.5)/next.Width;
            centerY=v-(e.Y-pane.Y-pane.Height*.5)/next.Height;
            ClampLinked(pane);
            NotifyLinked();
        }
        internal string OriginalCaption { get; set; }
        private float divider=0.5f;
        private Rectangle viewport;
        private Point pan, dragStart, panStart;
        private bool panning;
        private bool CanPan { get { return SingleOutput && ActualSize && right != null && (right.Width > ClientSize.Width || right.Height > ClientSize.Height); } }
        internal void ResetPan() { pan = Point.Empty; panning = false; centerX=centerY=.5; Cursor = Cursors.Default; }
        internal bool SideBySide;
        internal bool SingleOutput;
        internal bool ActualSize;
        internal double SampleAspect = 1.0;
        internal bool HasPair {get{return left!=null && right!=null;}}

        internal OutputComparisonCanvas(string original,string final)
        {
            OriginalCaption=original;this.final=final;
            BackColor=Color.Black;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) {e.Graphics.Clear(Color.Black);}

        internal void SetFrames(Bitmap a,Bitmap b)
        {
            if(left!=null)left.Dispose();if(right!=null)right.Dispose();
            left=a;right=b;Invalidate();
        }

        internal void MoveSplit(float delta) {if(!SideBySide)SetSplit(divider+delta);}
        private void SetSplit(float value){divider=Math.Max(0,Math.Min(1,value));Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (LinkedZoom && HasPair && e.Button==MouseButtons.Left)
            {
                Focus();
                linkedDragPane=LinkedPane(e.Location);
                int split=viewport.Left+(int)(viewport.Width*divider);
                linkedSplitDrag=!SideBySide && !SingleOutput && viewport.Contains(e.Location) &&
                    (!LinkedZoomed || Math.Abs(e.X-split)<14);
                if(linkedSplitDrag)SetSplit((e.X-viewport.X)/(float)Math.Max(1,viewport.Width));
                else if(LinkedZoomed)
                {
                    dragStart=e.Location;dragCenterX=centerX;dragCenterY=centerY;
                    panning=true;Cursor=Cursors.SizeAll;
                }
                Capture=linkedSplitDrag||panning;
                return;
            }
            if (e.Button == MouseButtons.Left && CanPan && viewport.Contains(e.Location))
            {
                dragStart = e.Location;
                panStart = pan;
                panning = Capture = true;
                Cursor = Cursors.SizeAll;
                return;
            }
            if(e.Button==MouseButtons.Left && !SideBySide && !SingleOutput && viewport.Contains(e.Location))
            {Capture=true;SetSplit((e.X-viewport.X)/(float)viewport.Width);}
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (LinkedZoom && HasPair)
            {
                if (Capture && e.Button==MouseButtons.Left)
                {
                    if(linkedSplitDrag && viewport.Width>0)SetSplit((e.X-viewport.X)/(float)viewport.Width);
                    else if(panning)
                    {
                        var bounds=LinkedBounds(linkedDragPane);
                        centerX=dragCenterX-(e.X-dragStart.X)/(double)bounds.Width;
                        centerY=dragCenterY-(e.Y-dragStart.Y)/(double)bounds.Height;
                        ClampLinked(linkedDragPane);Invalidate();
                    }
                }
                Cursor=panning||LinkedZoomed?Cursors.SizeAll:!SideBySide&&!SingleOutput?Cursors.VSplit:Cursors.Default;
                return;
            }
            if (CanPan)
            {
                if (Capture && panning && e.Button == MouseButtons.Left)
                {
                    pan = ClampPan(new Point(panStart.X + e.X - dragStart.X, panStart.Y + e.Y - dragStart.Y));
                    Invalidate();
                }
                Cursor = panning || viewport.Contains(e.Location) ? Cursors.SizeAll : Cursors.Default;
                return;
            }
            Cursor=!SideBySide && !SingleOutput && viewport.Contains(e.Location)?Cursors.VSplit:Cursors.Default;
            if(Capture && e.Button==MouseButtons.Left && viewport.Width>0)SetSplit((e.X-viewport.X)/(float)viewport.Width);
        }
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);panning=false;linkedSplitDrag=false;Capture=false;}

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { panning = false; linkedSplitDrag=false; }
        }

        private Point ClampPan(Point value)
        {
            int x = Math.Max(0, right.Width - ClientSize.Width);
            int y = Math.Max(0, right.Height - ClientSize.Height);
            return new Point(Math.Max(-(x + 1) / 2, Math.Min(x / 2, value.X)),
                Math.Max(-(y + 1) / 2, Math.Min(y / 2, value.Y)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            var area=ClientRectangle;
            viewport = Rectangle.Empty;
            if(LinkedZoom && HasPair)
            {
                PaintLinked(g,area);
                if(!SingleOutput)DrawLabel(g,OriginalCaption+" · "+left.Width+"×"+left.Height,false);
                DrawLabel(g,final+" · "+right.Width+"×"+right.Height,true);
                return;
            }
            if(left!=null && right!=null)
            {
                if (SingleOutput)
                {
                    var bounds = Fit(right, area);
                    if (CanPan)
                    {
                        pan = ClampPan(pan);
                        bounds.Offset(pan);
                    }
                    viewport = Rectangle.Intersect(bounds, area);
                    g.DrawImage(right, bounds);
                }
                else if(SideBySide)
                {
                    viewport=Rectangle.Empty;
                    int mid=area.Width/2;
                    DrawFrame(g,left,new Rectangle(0,0,Math.Max(0,mid-2),area.Height));
                    DrawFrame(g,right,new Rectangle(mid+2,0,Math.Max(0,area.Width-mid-2),area.Height));
                }
                else
                {
                    var leftBounds=Fit(left,area);
                    viewport=Rectangle.Intersect(leftBounds,area);
                    int x=viewport.Left+(int)(viewport.Width*divider);
                    g.DrawImage(left,leftBounds);
                    var state=g.Save();
                    g.SetClip(new Rectangle(x,viewport.Top,viewport.Right-x,viewport.Height),CombineMode.Intersect);
                    var output=Fit(right,ActualSize ? area : leftBounds);
                    g.FillRectangle(Brushes.Black,viewport);
                    g.DrawImage(right,output);
                    g.Restore(state);
                    g.DrawLine(Pens.White,x,viewport.Top,x,viewport.Bottom);
                    int y=viewport.Top+viewport.Height/2;
                    g.FillEllipse(Brushes.White,x-9,y-9,18,18);
                    g.DrawLines(Pens.Black,new[]{new Point(x-3,y-3),new Point(x-6,y),new Point(x-3,y+3)});
                    g.DrawLines(Pens.Black,new[]{new Point(x+3,y-3),new Point(x+6,y),new Point(x+3,y+3)});
                }
            }
            if (!SingleOutput) DrawLabel(g,OriginalCaption,false);
            DrawLabel(g,final,true);
        }

        private void PaintLinked(Graphics g,Rectangle area)
        {
            ClampLinked(LinkedPane(Point.Empty));
            if(SingleOutput)
            {
                var bounds=LinkedBounds(area);
                viewport=Rectangle.Intersect(area,bounds);
                DrawLinkedFrame(g,right,bounds,area);
            }
            else if(SideBySide)
            {
                var a=LinkedPane(Point.Empty);
                var b=LinkedPane(new Point(Math.Max(0,area.Width-1),0));
                DrawLinkedFrame(g,left,LinkedBounds(a),a);
                DrawLinkedFrame(g,right,LinkedBounds(b),b);
                viewport=Rectangle.Empty;
            }
            else
            {
                var bounds=LinkedBounds(area);
                viewport=Rectangle.Intersect(bounds,area);
                DrawLinkedFrame(g,left,bounds,area);
                int x=viewport.Left+(int)(viewport.Width*divider);
                DrawLinkedFrame(g,right,bounds,new Rectangle(x,viewport.Top,Math.Max(0,viewport.Right-x),viewport.Height));
                g.DrawLine(Pens.White,x,viewport.Top,x,viewport.Bottom);
            }
        }

        private static void DrawLinkedFrame(Graphics g, Bitmap image, Rectangle bounds, Rectangle pane)
        {
            var visible=Rectangle.Intersect(bounds,pane);
            if(visible.Width<=0||visible.Height<=0)return;
            // Map just the visible normalized region; do not scale a huge off-screen bitmap.
            float sx=image.Width/(float)bounds.Width,sy=image.Height/(float)bounds.Height;
            var source=new RectangleF((visible.X-bounds.X)*sx,(visible.Y-bounds.Y)*sy,visible.Width*sx,visible.Height*sy);
            g.DrawImage(image,visible,source,GraphicsUnit.Pixel);
        }

        private void DrawLabel(Graphics g,string text,bool rightSide)
        {
            var size=TextRenderer.MeasureText(text,Font);
            var bounds=new Rectangle(rightSide?Width-size.Width-16:8,8,size.Width+8,size.Height+6);
            using(var brush=new SolidBrush(Color.FromArgb(185,0,0,0)))g.FillRectangle(brush,bounds);
            TextRenderer.DrawText(g,text,Font,bounds,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }

        private void DrawFrame(Graphics graphics, Image image, Rectangle area)
        {
            var state = graphics.Save();
            graphics.SetClip(area, CombineMode.Intersect);
            graphics.DrawImage(image, Fit(image, area));
            graphics.Restore(state);
        }

        internal int DisplayPercent
        {
            get
            {
                if (right == null) return 0;
                if (LinkedZoom) return (int)Math.Round(100*LinkedFit(LinkedPane(Point.Empty))*linkedScale);
                if (ActualSize) return 100;
                int width = SideBySide ? Math.Max(0, Width / 2 - 2) : Width;
                return (int)Math.Round(100 * Math.Min(width / (right.Width * SampleAspect), Height / (double)right.Height));
            }
        }

        private Rectangle Fit(Image image,Rectangle area)
        {
            double scale=ActualSize ? 1.0 : Math.Min(area.Width/(image.Width*SampleAspect),area.Height/(double)image.Height);
            var size=new Size((int)(image.Width*scale*(ActualSize ? 1.0 : SampleAspect)),(int)(image.Height*scale));
            return new Rectangle(area.X+(area.Width-size.Width)/2,area.Y+(area.Height-size.Height)/2,size.Width,size.Height);
        }
    }

    internal sealed partial class MainForm
    {
        private Button btnOutputPreview;
        private BridgeTaskRequest outputPreviewTask;
        private OutputPreviewForm outputPreviewWindow;

        private void ShowOutputPreview()
        {
            if(outputPreviewWindow!=null && !outputPreviewWindow.IsDisposed)
            {outputPreviewWindow.Activate();return;}
            string ffmpeg=Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe");
            outputPreviewWindow=new OutputPreviewForm(()=>outputPreviewTask,ffmpeg,lang.Code=="zh-CN");
            var window=outputPreviewWindow;
            window.FormClosed+=delegate
            {
                if(outputPreviewWindow!=window)return;
                outputPreviewWindow=null;
                SetOutputPreviewHighlight(false);
            };
            AttachOwnedTheme(window,this);
            window.Show(this);
            SetOutputPreviewHighlight(true);
        }
        private void SetOutputPreviewHighlight(bool enabled)
        {
            if(btnOutputPreview==null||btnOutputPreview.IsDisposed)return;
            btnOutputPreview.BackColor=enabled?Color.FromArgb(32,132,87):SystemColors.Control;
            btnOutputPreview.ForeColor=enabled?Color.White:SystemColors.ControlText;
            btnOutputPreview.FlatStyle=enabled?FlatStyle.Flat:FlatStyle.Standard;
            btnOutputPreview.UseVisualStyleBackColor=!enabled;
            if(uiTheme!=null)uiTheme.CorrectionState(btnOutputPreview,enabled);
        }
    }
}
