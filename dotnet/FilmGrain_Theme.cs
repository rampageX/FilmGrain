using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace FilmGrainStudioPreview
{
    // An independent icon per Form; no shared disposed Icon and no file handle retained.
    internal static class UiWindowIcon
    {
        private static readonly Dictionary<Form, Icon> owned = new Dictionary<Form, Icon>();
        internal static void Apply(Form window, string root)
        {
            if(window == null || window.IsDisposed || window.Disposing || owned.ContainsKey(window))return;
            if(string.IsNullOrEmpty(root))root=AppDomain.CurrentDomain.BaseDirectory;
            Icon icon=null;
            try {
                string[] candidates={System.IO.Path.Combine(root,"Utils","FGS.ico"),System.IO.Path.Combine(root,"images","FGS.ico"),
                    System.IO.Path.Combine(root,"..","Utils","FGS.ico")};
                foreach(string path in candidates) {
                    if(!System.IO.File.Exists(path))continue;
                    try {using(Icon source=new Icon(path)){icon=(Icon)source.Clone();}break;}catch { }
                }
                if(icon==null) {
                    string executable=System.Reflection.Assembly.GetExecutingAssembly().Location;
                    using(Icon source=Icon.ExtractAssociatedIcon(executable))if(source!=null)icon=(Icon)source.Clone();
                }
                if(icon==null)return;
                window.Icon=icon;window.ShowIcon=true;
                owned.Add(window,icon);window.Disposed+=Release;
            } catch {if(icon!=null)icon.Dispose();}
        }
        private static void Release(object sender,EventArgs e)
        {
            Form window=(Form)sender;Icon icon;
            if(!owned.TryGetValue(window,out icon))return;
            window.Disposed-=Release;owned.Remove(window);icon.Dispose();
        }
    }
    // Keep a modal dialog and its disabled owners together. Never enable an
    // owner or end the modal loop just to minimize; work continues as before.
    internal sealed class ModalWindowGroup
    {
        [ThreadStatic] private static ModalWindowGroup active;
        private readonly ModalWindowGroup previous;
        private readonly Form dialog;
        private readonly List<Form> owners=new List<Form>();
        private readonly Dictionary<Form,FormWindowState> saved=new Dictionary<Form,FormWindowState>();
        private sealed class NativeOwnerLink
        {
            internal Form Form;
            internal IntPtr Handle,Owner;
        }
        private readonly List<NativeOwnerLink> detached=new List<NativeOwnerLink>();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hwnd,uint command);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)]
        private static extern IntPtr SetOwner64(IntPtr hwnd,int index,IntPtr value);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)]
        private static extern int SetOwner32(IntPtr hwnd,int index,int value);
        private static void SetNativeOwner(IntPtr hwnd,IntPtr owner)
        {
            if(IntPtr.Size==8)SetOwner64(hwnd,-8,owner);else SetOwner32(hwnd,-8,owner.ToInt32());
            if(GetWindow(hwnd,4)!=owner)throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(),"Could not update modal native owner.");
        }
        private FormWindowState dialogState;
        private bool changing,minimized,restorePending,finished;

        private ModalWindowGroup(Form dialog,Form owner)
        {
            this.dialog=dialog;previous=active;
            dialogState=dialog.WindowState==FormWindowState.Minimized?FormWindowState.Normal:dialog.WindowState;
            var seen=new HashSet<Form>{dialog};
            for(Form form=owner;form!=null&&seen.Add(form);)
            {
                owners.Add(form);
                Form parent=form.Owner;
                // ShowDialog's temporary native ownership need not be a managed
                // Owner property. Use the explicit parent of an outer scope.
                for(var scope=previous;scope!=null;scope=scope.previous)
                    if(scope.dialog==form&&scope.owners.Count>0){parent=scope.owners[0];break;}
                form=parent;
            }
        }
        internal static DialogResult Show(Form dialog,IWin32Window owner)
        {
            Form parent=owner as Form;
            if(parent==null&&owner is Control)parent=((Control)owner).FindForm();
            if(parent==null)return owner==null?dialog.ShowDialog():dialog.ShowDialog(owner);
            var group=new ModalWindowGroup(dialog,parent);
            active=group;
            dialog.Resize+=group.DialogResize;
            foreach(Form form in group.owners)form.Resize+=group.OwnerResize;
            try{return dialog.ShowDialog(owner);}
            finally
            {
                group.finished=true;
                dialog.Resize-=group.DialogResize;
                foreach(Form form in group.owners)form.Resize-=group.OwnerResize;
                try{group.Restore(false);}
                finally{active=group.previous;}
            }
        }
        private static bool Live(Form form){return !form.IsDisposed&&!form.Disposing&&form.IsHandleCreated;}
        // Minimizing a native owner automatically hides owned popups. For a
        // WinForms ShowDialog, that can end the modal loop as Cancel. Suspend
        // just those native HWND ownership links during grouped minimization.
        // The managed modal loop, owner disable state and Form.Owner stay intact.
        private void DetachNativeOwners()
        {
            var handles=new HashSet<IntPtr>();
            foreach(Form form in saved.Keys)if(Live(form))handles.Add(form.Handle);
            var forms=new List<Form>{dialog};forms.AddRange(owners);
            foreach(Form form in forms)
            {
                if(!Live(form))continue;
                IntPtr hwnd=form.Handle,owner=GetWindow(hwnd,4);
                if(!handles.Contains(owner))continue;
                SetNativeOwner(hwnd,IntPtr.Zero);
                detached.Add(new NativeOwnerLink{Form=form,Handle=hwnd,Owner=owner});
            }
        }
        private void RestoreNativeOwners(bool includeDialog)
        {
            for(int i=detached.Count-1;i>=0;i--)
            {
                var link=detached[i];
                if((includeDialog||link.Form!=dialog)&&Live(link.Form)&&link.Form.Handle==link.Handle&&IsWindow(link.Owner))
                    SetNativeOwner(link.Handle,link.Owner);
            }
            detached.Clear();
        }
        private void DialogResize(object sender,EventArgs e)
        {
            if(active!=this||finished||changing||!dialog.Modal||!dialog.MinimizeBox)return;
            if(dialog.WindowState==FormWindowState.Minimized)
            {
                if(minimized)return;
                changing=true;minimized=true;
                try
                {
                    saved.Clear();
                    foreach(Form form in owners)
                        if(Live(form)&&form.WindowState!=FormWindowState.Minimized)
                            saved.Add(form,form.WindowState);
                    try{DetachNativeOwners();}
                    catch(System.ComponentModel.Win32Exception ex)
                    {
                        System.Diagnostics.Trace.WriteLine(ex);
                        RestoreNativeOwners(true);saved.Clear();minimized=false;
                        dialog.WindowState=dialogState;return;
                    }
                    // Nearest owner first, then the main window.
                    foreach(Form form in owners)
                        if(saved.ContainsKey(form)&&Live(form))form.WindowState=FormWindowState.Minimized;
                }
                finally{changing=false;}
            }
            else if(minimized)QueueRestore();
            else dialogState=dialog.WindowState;
        }
        private void OwnerResize(object sender,EventArgs e)
        {
            var form=(Form)sender;
            if(active==this&&!finished&&!changing&&minimized&&saved.ContainsKey(form)&&form.WindowState!=FormWindowState.Minimized)
                QueueRestore();
        }
        private void QueueRestore()
        {
            if(restorePending||!Live(dialog))return;
            restorePending=true;
            try{dialog.BeginInvoke((MethodInvoker)delegate{
                restorePending=false;
                if(active==this&&!finished&&minimized&&Live(dialog))Restore(true);
            });}
            catch(InvalidOperationException){restorePending=false;}
        }
        private void Restore(bool restoreDialog)
        {
            if(!minimized)return;
            changing=true;
            try
            {
                // Restore root first so Windows can show owned windows again.
                for(int i=owners.Count-1;i>=0;i--)
                {
                    Form form=owners[i];FormWindowState state;
                    if(Live(form)&&saved.TryGetValue(form,out state)&&form.WindowState!=state)form.WindowState=state;
                }
                RestoreNativeOwners(restoreDialog);
                if(restoreDialog&&Live(dialog))
                {
                    if(dialog.WindowState!=dialogState)dialog.WindowState=dialogState;
                    if(dialog.Visible)dialog.Activate();
                }
            }
            finally{saved.Clear();minimized=false;changing=false;}
        }
    }
    // Only settings forms and static button surfaces opt in. No global window hook.
    internal static class SettingsPaintPolicy
    {
        internal static CreateParams Apply(CreateParams parameters,bool compose)
        {
            if(compose && (parameters.ClassStyle & 0xE0)==0)parameters.ExStyle|=0x02000000;
            return parameters;
        }
    }
    internal class SettingsDialogForm : Form
    {
        private readonly bool composeNativeChildren;
        internal SettingsDialogForm() : this(true) { }
        internal SettingsDialogForm(bool compose)
        {
            composeNativeChildren=compose;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
        }
        protected override CreateParams CreateParams
        {get{return SettingsPaintPolicy.Apply(base.CreateParams,composeNativeChildren);}}
    }
    internal sealed class SettingsFlowPanel : FlowLayoutPanel
    {
        internal SettingsFlowPanel(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        protected override CreateParams CreateParams
        {get{return SettingsPaintPolicy.Apply(base.CreateParams,true);}}
    }
    internal sealed class SettingsTablePanel : TableLayoutPanel
    {
        internal SettingsTablePanel(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        protected override CreateParams CreateParams
        {get{return SettingsPaintPolicy.Apply(base.CreateParams,true);}}
    }

    // One engine per registered form; images are never transformed.
    internal sealed class UiTheme : IDisposable
    {
#if FGS_COMPACT
        internal static readonly Color Surface = Color.FromArgb(28, 28, 28);
        internal static readonly Color Input = Color.FromArgb(44, 44, 44);
        internal static readonly Color TextColor = Color.FromArgb(221, 221, 221);
        internal static readonly Color Muted = Color.FromArgb(160, 160, 160);
#else
        internal static readonly Color Surface = Color.FromArgb(37, 38, 40);
        internal static readonly Color Input = Color.FromArgb(27, 28, 30);
        internal static readonly Color TextColor = Color.FromArgb(235, 237, 240);
        internal static readonly Color Muted = Color.FromArgb(162, 167, 174);
#endif
        internal static readonly Color Accent = Color.FromArgb(0, 151, 111);
        internal static readonly Color Border = Color.FromArgb(64, 66, 71);
        internal static readonly Color FieldHoverBorder = Color.FromArgb(88, 94, 101);
        internal static readonly Color FieldFocusBorder = Color.FromArgb(43, 139, 117);
        // Initial paint and the reversible light baseline are separate. The
        // weak keys cannot keep a closed/unregistered dialog alive.
        private sealed class SeedColors { internal Color? Back, Fore; internal bool Muted; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control,SeedColors> seededColors =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Control,SeedColors>();
        internal static void SeedDialogColors(Control control,bool dark)
        {
            var seed=seededColors.GetValue(control,delegate(Control key){return new SeedColors();});
            seed.Back=SystemColors.Control;seed.Fore=SystemColors.ControlText;
            control.BackColor=dark?Surface:seed.Back.Value;
            control.ForeColor=dark?TextColor:seed.Fore.Value;
        }
        internal static void SeedMutedText(Control control,bool dark)
        {
            var seed=seededColors.GetValue(control,delegate(Control key){return new SeedColors();});
            seed.Fore=SystemColors.GrayText;seed.Muted=true;
            control.ForeColor=dark?Muted:seed.Fore.Value;
        }
        private bool dark, applying;
        private readonly HashSet<Control> nativeScrollControls = new HashSet<Control>();
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr handle, string appName, string idList);
        internal void EnableNativeScrollbars(Control control)
        {
            if (control == null || !nativeScrollControls.Add(control)) return;
            control.HandleCreated += NativeScrollHandleCreated;
            control.Disposed += NativeScrollDisposed;
        }
        private void NativeScrollHandleCreated(object sender, EventArgs e) { ApplyNativeScrollbars((Control)sender); }
        private void NativeScrollDisposed(object sender, EventArgs e) { RemoveNativeScrollbars((Control)sender); }
        private void RemoveNativeScrollbars(Control control)
        {
            control.HandleCreated -= NativeScrollHandleCreated;
            control.Disposed -= NativeScrollDisposed;
            nativeScrollControls.Remove(control);
        }
        private void ApplyNativeScrollbars(Control control)
        {
            if (control.IsDisposed || control.Disposing || !control.IsHandleCreated) return;
            // Probe MODE 1: change the native theme only, never repaint a scrollbar.
            // NULL/NULL removes our override and restores the Windows default in light mode.
            try { SetWindowTheme(control.Handle, dark ? "DarkMode_Explorer" : null, null); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
        private readonly ThemeToolTip stripTip=new ThemeToolTip { ShowAlways=true };
        private readonly Timer statusTipDelay=new Timer();
        private ToolStripItem pendingStatusTip;
        private ToolStrip pendingStatusOwner;
        internal UiTheme()
        {
            statusTipDelay.Interval=450;
            statusTipDelay.Tick+=ShowStatusTip;
        }
        private void HideStatusTip()
        {
            statusTipDelay.Stop();
            if(pendingStatusOwner!=null && !pendingStatusOwner.IsDisposed) {
                stripTip.Hide(pendingStatusOwner);
                stripTip.SetToolTip(pendingStatusOwner, "");
            }
            pendingStatusTip=null;pendingStatusOwner=null;
        }
        private void QueueStatusTip(object sender,EventArgs e)
        {
            ToolStripItem item=sender as ToolStripItem;
            ToolStrip owner=item==null ? null : item.GetCurrentParent();
            if(!(owner is StatusStrip))return;
            if(item==pendingStatusTip)return;
            HideStatusTip();
            if(item.IsDisposed || string.IsNullOrEmpty(item.ToolTipText))return;
            pendingStatusTip=item;pendingStatusOwner=owner;
            statusTipDelay.Start();
        }
        private void StatusItemMouseMove(object sender,MouseEventArgs e) { QueueStatusTip(sender,e); }
        private void StatusItemMouseLeave(object sender,EventArgs e)
        {
            if(sender==pendingStatusTip)HideStatusTip();
        }
        private void ShowStatusTip(object sender,EventArgs e)
        {
            statusTipDelay.Stop();
            ToolStripItem item=pendingStatusTip;ToolStrip owner=pendingStatusOwner;
            if(item==null || item.IsDisposed || owner==null || owner.IsDisposed || !owner.Visible)return;
            Point pointer=owner.PointToClient(Cursor.Position);
            if(owner.GetItemAt(pointer)!=item || string.IsNullOrEmpty(item.ToolTipText)) {HideStatusTip();return;}
            stripTip.SetToolTip(owner,item.ToolTipText);
            stripTip.Show(item.ToolTipText,owner,pointer.X+12,pointer.Y+22,20000);
        }
        private readonly ToolStripRenderer darkRenderer = new ToolStripProfessionalRenderer(new ThemeTable());
        private readonly Dictionary<Control, Snapshot> controls = new Dictionary<Control, Snapshot>();
        private readonly Dictionary<ToolStripItem, Color> items = new Dictionary<ToolStripItem, Color>();
        private sealed class Snapshot
        {
            internal Color Back, Fore;
            internal bool SeededMuted;
            internal FlatStyle Flat;
            internal bool Visual;
            internal Color Edge, Hover, Down;
            internal DrawMode Draw;
            internal ToolStripRenderer Renderer;
            internal bool OwnerDraw, GridLines, ShowItemToolTips;
            internal BorderStyle TextBorder;
            internal bool PageVisual;
            internal Color Link, ActiveLink, VisitedLink, DisabledLink;
        }
        internal static Color Foreground(Color value)
        {
            // Preserve HDR status semantics across light/dark themes.
            if(value.ToArgb()==Color.FromArgb(42,137,82).ToArgb())return Color.FromArgb(109,219,154);
            if(value.ToArgb()==Color.FromArgb(150,112,0).ToArgb())return Color.FromArgb(255,205,40);
            if(value.ToArgb()==Color.FromArgb(191,99,18).ToArgb())return Color.FromArgb(255,181,83);
            if(value.ToArgb()==Color.FromArgb(189,42,42).ToArgb())return Color.FromArgb(255,110,110);
            if (value.ToArgb() == Color.White.ToArgb() || value.ToArgb() == Color.Gainsboro.ToArgb()) return value;
            if (value.G > value.R * 1.25 && value.G > value.B) return Color.FromArgb(109, 219, 154);
            if (value.R > value.G * 1.5 && value.R > value.B * 1.5) return Color.FromArgb(255, 157, 126);
            if (value.ToArgb() == Color.FromArgb(100, 107, 116).ToArgb()) return Muted;
            return TextColor;
        }
        internal void Apply(Control root, bool useDark)
        {
            dark = useDark;
            Register(root);
            root.SuspendLayout();
            bool previousApplying = applying; applying = true;
            try {
                foreach (Control c in new List<Control>(controls.Keys)) if (!c.IsDisposed) PaintControl(c);
                foreach (ToolStripItem i in new List<ToolStripItem>(items.Keys)) if (!i.IsDisposed) PaintItem(i);
                foreach (Control c in new List<Control>(nativeScrollControls)) ApplyNativeScrollbars(c);
            } finally { root.ResumeLayout(true); applying = previousApplying; }
            root.Invalidate(true);
        }
        private static Color LocalColor(Control c, string property)
        {
            System.ComponentModel.PropertyDescriptor descriptor = System.ComponentModel.TypeDescriptor.GetProperties(c)[property];
            return descriptor != null && descriptor.ShouldSerializeValue(c) ? (Color)descriptor.GetValue(c) : Color.Empty;
        }
        private void Register(Control c)
        {
            if (c is PictureBox || c is System.Windows.Forms.Integration.ElementHost || c is ThemeColorButton || controls.ContainsKey(c)) return;
            Form window = c as Form;
            if (window != null) UiWindowIcon.Apply(window, null);
            Snapshot s = new Snapshot(); s.Back = LocalColor(c, "BackColor"); s.Fore = LocalColor(c, "ForeColor");
            SeedColors seed;
            if(seededColors.TryGetValue(c,out seed)) {
                if(seed.Back.HasValue)s.Back=seed.Back.Value;
                if(seed.Fore.HasValue)s.Fore=seed.Fore.Value;
                s.SeededMuted=seed.Muted;
            }
            Button b = c as Button;
            if (b != null) { s.Flat = b.FlatStyle; s.Visual = b.UseVisualStyleBackColor; s.Edge = b.FlatAppearance.BorderColor; s.Hover = b.FlatAppearance.MouseOverBackColor; s.Down = b.FlatAppearance.MouseDownBackColor; }
            TabPage page = c as TabPage;
            if (page != null) s.PageVisual = page.UseVisualStyleBackColor;
            LinkLabel link = c as LinkLabel;
            if (link != null) { s.Link=link.LinkColor; s.ActiveLink=link.ActiveLinkColor; s.VisitedLink=link.VisitedLinkColor; s.DisabledLink=link.DisabledLinkColor; }
            MaskedTextBox masked = c as MaskedTextBox;
            if (masked != null) s.TextBorder = masked.BorderStyle;
            ComboBox combo = c as ComboBox;
            if (combo != null) { s.Draw = combo.DrawMode; if (s.Draw == DrawMode.Normal) combo.DrawItem += DrawCombo; }
            ListView list = c as ListView;
            if (list != null) {
                s.OwnerDraw = list.OwnerDraw; s.GridLines = list.GridLines;s.ShowItemToolTips=list.ShowItemToolTips;list.ShowItemToolTips=false;list.MouseMove+=ListMouseMove;list.MouseLeave+=StripMouseLeave;
                if (!s.OwnerDraw) { list.DrawColumnHeader += DrawHeader; list.DrawItem += DrawListItem; list.DrawSubItem += DrawSubItem; }
            }
            controls.Add(c, s);
            c.ForeColorChanged += ForeChanged;
            c.BackColorChanged += BackChanged;
            c.ControlAdded += Added;
            c.ContextMenuStripChanged += ContextMenuChanged;
            c.Disposed += Removed;
            ToolStrip strip = c as ToolStrip;
            if (strip != null) { s.Renderer = strip.Renderer;s.ShowItemToolTips=strip.ShowItemToolTips;strip.ShowItemToolTips=false;strip.MouseMove+=StripMouseMove;strip.MouseLeave+=StripMouseLeave; strip.ItemAdded += StripItemAdded; foreach (ToolStripItem i in strip.Items) RegisterItem(i); }
            if (c.ContextMenuStrip != null) Register(c.ContextMenuStrip);
            foreach (Control child in c.Controls) Register(child);
        }
        private void ListMouseMove(object sender,MouseEventArgs e)
        {
            var list=(ListView)sender;var item=list.GetItemAt(e.X,e.Y);
            string text=item==null?"":item.ToolTipText;
            if(stripTip.GetToolTip(list)!=text)stripTip.SetToolTip(list,text);
        }
        private void StripMouseMove(object sender,MouseEventArgs e)
        {
            var strip=(ToolStrip)sender;
            // StatusStrip routes pointer events through its items; those have a delayed explicit tooltip.
            if(strip is StatusStrip)return;
            var item=strip.GetItemAt(e.Location);
            string text=item==null?"":item.ToolTipText;
            if(stripTip.GetToolTip(strip)!=text)stripTip.SetToolTip(strip,text);
        }
        private void StripMouseLeave(object sender,EventArgs e)
        {
            if(sender is StatusStrip) {
                var strip=(StatusStrip)sender;
                if(!strip.ClientRectangle.Contains(strip.PointToClient(Cursor.Position)))HideStatusTip();
            }
            else stripTip.SetToolTip((Control)sender,"");
        }
        private void StripItemAdded(object sender, ToolStripItemEventArgs e)
        {
            RegisterItem(e.Item);
        }
        private void ContextMenuChanged(object sender, EventArgs e)
        {
            Control control = (Control)sender;
            ContextMenuStrip menu = control.ContextMenuStrip;
            if (control.IsDisposed || menu == null || menu.IsDisposed) return;
            Register(menu); ApplyBranch(menu);
        }
        private static Color LocalItemFore(ToolStripItem item)
        {
            System.ComponentModel.PropertyDescriptor descriptor = System.ComponentModel.TypeDescriptor.GetProperties(item)["ForeColor"];
            return descriptor != null && descriptor.ShouldSerializeValue(item) ? item.ForeColor : Color.Empty;
        }
        private void RegisterItem(ToolStripItem i)
        {
            if (items.ContainsKey(i)) return;
            items.Add(i, LocalItemFore(i)); i.ForeColorChanged += ItemForeChanged; i.Disposed += ItemDisposed;
            i.MouseEnter+=QueueStatusTip;i.MouseMove+=StatusItemMouseMove;i.MouseLeave+=StatusItemMouseLeave;
            ToolStripDropDownItem d = i as ToolStripDropDownItem;
            if (d != null) foreach (ToolStripItem child in d.DropDownItems) RegisterItem(child);
            if (dark) PaintItem(i);
        }
        private void ItemDisposed(object sender, EventArgs e)
        {
            ToolStripItem item = (ToolStripItem)sender;
            item.MouseEnter-=QueueStatusTip;item.MouseMove-=StatusItemMouseMove;item.MouseLeave-=StatusItemMouseLeave;
            if(item==pendingStatusTip)HideStatusTip();
            item.ForeColorChanged -= ItemForeChanged; item.Disposed -= ItemDisposed; items.Remove(item);
        }
        private void PaintControl(Control c)
        {
            Snapshot s = controls[c]; bool previousApplying = applying; applying = true;
            try {
                bool field = c is TextBoxBase || c is ComboBox || c is NumericUpDown || c is ListView || c is ListBox;
                bool promptBody = c is TextBoxBase && object.Equals(c.Tag, "FgsPromptBody");
#if FGS_COMPACT
                var timeline=c as ThemeListView;
                if(timeline!=null&&timeline.ImmersiveTimeline)field=false;
#endif
                bool selectedCard = c is ThemeSelectionPanel && s.Back.ToArgb() == Color.LightSteelBlue.ToArgb();
                c.BackColor = dark ? (selectedCard ? Color.FromArgb(35,78,66) : !promptBody && (field || c is Button) ? Input : Surface) : s.Back;
                c.ForeColor = dark ? (s.SeededMuted?Muted:Foreground(s.Fore)) : s.Fore;
                TabPage page = c as TabPage;
                if (page != null) page.UseVisualStyleBackColor = dark ? false : s.PageVisual;
                LinkLabel link = c as LinkLabel;
                if (link != null) {
                    link.LinkColor = dark ? Color.FromArgb(109,219,154) : s.Link;
                    link.ActiveLinkColor = dark ? TextColor : s.ActiveLink;
                    link.VisitedLinkColor = dark ? Color.FromArgb(182,167,218) : s.VisitedLink;
                    link.DisabledLinkColor = dark ? Muted : s.DisabledLink;
                    if (string.Equals(link.Tag as string, "MutedInfoLink", StringComparison.Ordinal))
                        link.LinkColor = link.ActiveLinkColor = link.VisitedLinkColor = link.DisabledLinkColor = c.ForeColor;
                }
                MaskedTextBox masked = c as MaskedTextBox;
                if (masked != null) masked.BorderStyle = dark ? BorderStyle.FixedSingle : s.TextBorder;
                IThemeSurface custom = c as IThemeSurface;
                if (custom != null) custom.DarkTheme = dark;
                ListView list = c as ListView;
                if (list != null && !s.OwnerDraw) { list.OwnerDraw = dark || MiddleFilename(list); list.GridLines = dark ? false : s.GridLines; }
                Button b = c as Button;
                if (b != null) {
                    b.FlatStyle = dark ? FlatStyle.Flat : s.Flat;
                    b.UseVisualStyleBackColor = dark ? false : s.Visual;
                    b.FlatAppearance.BorderColor = dark ? Border : s.Edge;
                    b.FlatAppearance.MouseOverBackColor = dark ? Color.FromArgb(53, 56, 60) : s.Hover;
                    b.FlatAppearance.MouseDownBackColor = dark ? Color.FromArgb(35, 78, 66) : s.Down;
                    if (dark && b.UseVisualStyleBackColor==false && s.Back.G>s.Back.R*1.5 && s.Back.G>s.Back.B*1.25) {b.BackColor=s.Back;b.ForeColor=Color.White;}
                    if (dark && (s.Back.R > s.Back.G * 1.5 || s.Back.B > s.Back.R * 1.5 || s.Back.ToArgb() == Color.LightSteelBlue.ToArgb())) { b.BackColor = s.Back.R > s.Back.G * 1.5 ? s.Back : Accent; b.ForeColor = Color.White; if (s.Back.B > s.Back.R * 1.5 || s.Back.ToArgb() == Color.LightSteelBlue.ToArgb()) { b.FlatAppearance.MouseOverBackColor = Color.FromArgb(0,170,126); b.FlatAppearance.MouseDownBackColor = Color.FromArgb(0,123,90); } }
#if FGS_COMPACT
                    // Ordinary toolbar actions are neutral; reserve green for selection and Start.
                    if(dark && object.Equals(b.Tag,"CompactHeaderButton")) {
                        b.BackColor=Input; b.ForeColor=TextColor;
                        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(53,53,53);
                        b.FlatAppearance.MouseDownBackColor=Color.FromArgb(63,63,63);
                    }
#endif
                }
                ComboBox combo = c as ComboBox;
                if (combo != null && s.Draw == DrawMode.Normal && combo.DropDownStyle == ComboBoxStyle.DropDownList) combo.DrawMode = dark ? DrawMode.OwnerDrawFixed : s.Draw;
                ToolStrip strip = c as ToolStrip;
                if (strip != null) strip.Renderer = dark ? darkRenderer : s.Renderer;
            } finally { applying = previousApplying; }
        }
        private void PaintItem(ToolStripItem i) { bool previousApplying = applying; applying = true; try { i.ForeColor = dark ? Foreground(items[i]) : items[i]; } finally { applying = previousApplying; } }
        private void ForeChanged(object sender, EventArgs e) { if (applying) return; Control c = (Control)sender; if (LocalColor(c, "ForeColor").IsEmpty) return; controls[c].Fore = c.ForeColor; PaintControl(c); }
        private void BackChanged(object sender, EventArgs e) { if (applying) return; Control c = (Control)sender; if (LocalColor(c, "BackColor").IsEmpty) return; controls[c].Back = c.BackColor; PaintControl(c); }
        private void ItemForeChanged(object sender, EventArgs e) { if (applying) return; ToolStripItem i = (ToolStripItem)sender; items[i] = LocalItemFore(i); PaintItem(i); }
        private void Added(object sender, ControlEventArgs e)
        {
            Register(e.Control);
            if (dark) {
                ApplyBranch(e.Control);
                if(e.Control.ContextMenuStrip != null) ApplyBranch(e.Control.ContextMenuStrip);
            }
        }
        private void ApplyBranch(Control root)
        {
            if (controls.ContainsKey(root)) PaintControl(root);
            foreach (Control child in root.Controls) ApplyBranch(child);
            root.Invalidate();
        }
        private void Removed(object sender, EventArgs e) { Unregister((Control)sender); }
        private void Unregister(Control c)
        {
            Snapshot s; if (!controls.TryGetValue(c, out s)) return;
            c.ForeColorChanged -= ForeChanged; c.BackColorChanged -= BackChanged; c.ControlAdded -= Added; c.ContextMenuStripChanged -= ContextMenuChanged; c.Disposed -= Removed;
            ComboBox combo = c as ComboBox; if (combo != null && s.Draw == DrawMode.Normal) combo.DrawItem -= DrawCombo;
            ListView list = c as ListView;
            if(list!=null) {list.MouseMove-=ListMouseMove;list.MouseLeave-=StripMouseLeave;stripTip.SetToolTip(list,"");if(!list.IsDisposed)list.ShowItemToolTips=s.ShowItemToolTips;}
            if (list != null && !s.OwnerDraw) { list.DrawColumnHeader -= DrawHeader; list.DrawItem -= DrawListItem; list.DrawSubItem -= DrawSubItem; }
            ToolStrip strip = c as ToolStrip; if (strip != null) {strip.ItemAdded -= StripItemAdded;strip.MouseMove-=StripMouseMove;strip.MouseLeave-=StripMouseLeave;stripTip.SetToolTip(strip,"");if(!strip.IsDisposed)strip.ShowItemToolTips=s.ShowItemToolTips;}
            controls.Remove(c);
        }
        private void DrawCombo(object sender, DrawItemEventArgs e)
        {
            ComboBox c = (ComboBox)sender;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (Brush brush = new SolidBrush(dark ? (selected ? Color.FromArgb(35, 78, 66) : Input) : e.BackColor)) e.Graphics.FillRectangle(brush, e.Bounds);
            string text = e.Index >= 0 ? c.GetItemText(c.Items[e.Index]) : c.Text;
            ThemeDrawing.DrawText(e.Graphics, text, e.Font, e.Bounds, c.Enabled ? (dark ? TextColor : e.ForeColor) : (dark ? Muted : SystemColors.GrayText), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            e.DrawFocusRectangle();
        }
        private void DrawHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            if (!dark) { e.DrawDefault = true; return; }
            using (Brush b = new SolidBrush(Surface)) e.Graphics.FillRectangle(b, e.Bounds);
            using (Pen p = new Pen(Border)) e.Graphics.DrawRectangle(p, e.Bounds.X, e.Bounds.Y, Math.Max(0,e.Bounds.Width-1), Math.Max(0,e.Bounds.Height-1));
            ThemeDrawing.DrawText(e.Graphics, e.Header.Text, ((ListView)sender).Font, Rectangle.Inflate(e.Bounds,-5,0), TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        private static bool MiddleFilename(ListView list)
        { var custom=list as ThemeListView;return custom!=null && custom.MiddleEllipsisFirstColumn; }
        private void DrawListItem(object sender, DrawListViewItemEventArgs e)
        {
            var list=(ListView)sender;
            if ((!dark && !MiddleFilename(list)) || list.View != View.Details) e.DrawDefault = true;
        }
        private void DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            ListView list = (ListView)sender;
            bool middle=MiddleFilename(list);
            if (!dark && !middle) { e.DrawDefault = true; return; }
#if FGS_COMPACT
            var themed=list as ThemeListView;
            Color back = dark ? (e.Item.Selected ? Color.FromArgb(35,78,66) : themed!=null&&themed.ImmersiveTimeline?Surface:Input) :
                e.Item.Selected ? (list.Focused ? SystemColors.Highlight : SystemColors.Control) : list.BackColor;
            Color ink = !list.Enabled ? (dark ? Muted : SystemColors.GrayText) : dark ? TextColor :
                e.Item.Selected && list.Focused ? SystemColors.HighlightText : list.ForeColor;
            if(dark&&list.Enabled&&!e.Item.Selected&&themed!=null&&themed.UseItemColors)
                ink=e.Item.ForeColor.ToArgb()==Color.FromArgb(30,100,175).ToArgb()?Color.FromArgb(116,183,255):Foreground(e.Item.ForeColor);
            using (Brush b = new SolidBrush(back)) e.Graphics.FillRectangle(b,e.Bounds);
            if(themed==null || !themed.SuppressItemGrid)
                using (Pen p = new Pen(dark ? Border : SystemColors.ControlLight)) { e.Graphics.DrawLine(p,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1); e.Graphics.DrawLine(p,e.Bounds.Right-1,e.Bounds.Top,e.Bounds.Right-1,e.Bounds.Bottom); }
#else
            Color back = dark ? (e.Item.Selected ? Color.FromArgb(35,78,66) : Input) :
                e.Item.Selected ? (list.Focused ? SystemColors.Highlight : SystemColors.Control) : list.BackColor;
            Color ink = !list.Enabled ? (dark ? Muted : SystemColors.GrayText) : dark ? TextColor :
                e.Item.Selected && list.Focused ? SystemColors.HighlightText : list.ForeColor;
            var themed=list as ThemeListView;
            if(dark&&list.Enabled&&!e.Item.Selected&&themed!=null&&themed.UseItemColors)
                ink=e.Item.ForeColor.ToArgb()==Color.FromArgb(30,100,175).ToArgb()?Color.FromArgb(116,183,255):Foreground(e.Item.ForeColor);
            using (Brush b = new SolidBrush(back)) e.Graphics.FillRectangle(b,e.Bounds);
            using (Pen p = new Pen(dark ? Border : SystemColors.ControlLight)) { e.Graphics.DrawLine(p,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1); e.Graphics.DrawLine(p,e.Bounds.Right-1,e.Bounds.Top,e.Bounds.Right-1,e.Bounds.Bottom); }
#endif
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            flags |= e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : e.Header.TextAlign == HorizontalAlignment.Center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
            Rectangle bounds=Rectangle.Inflate(e.Bounds,-4,0);string text=e.SubItem.Text;
            // Display only: keep the full item text, sort key, path Tag and tooltip untouched.
            if(middle && e.ColumnIndex==0) {
                using(var format=new StringFormat()) {
                    format.FormatFlags=StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                    text=FilenameEllipsisCore.Fit(text,bounds.Width,delegate(string value) {
                        return e.Graphics.MeasureString(value,list.Font,new SizeF(1000000f,1000000f),format).Width;
                    });
                }
                flags &= ~TextFormatFlags.EndEllipsis;
            }
            ThemeDrawing.DrawText(e.Graphics,text,list.Font,bounds,ink,flags);
            if (e.ColumnIndex == 0 && e.Item.Focused && list.Focused) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, ink,back);
        }
        internal void CorrectionState(Button button, bool enabled)
        {
            Snapshot s;
            if (!controls.TryGetValue(button, out s)) return;
            s.Back = button.BackColor;
            s.Fore = button.ForeColor;
            s.Flat = enabled ? FlatStyle.Flat : FlatStyle.Standard;
            s.Visual = !enabled;
            s.Edge = enabled ? Color.FromArgb(135,40,10) : SystemColors.ControlDark;
            PaintControl(button);
        }
        public void Dispose()
        {
            foreach (Control c in new List<Control>(nativeScrollControls)) RemoveNativeScrollbars(c);
            foreach (Control c in new List<Control>(controls.Keys)) Unregister(c);
            foreach (ToolStripItem i in new List<ToolStripItem>(items.Keys)) ItemDisposed(i, EventArgs.Empty);
            HideStatusTip();statusTipDelay.Dispose();
            items.Clear();stripTip.Dispose();
        }
        private sealed class ThemeTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Input; } }
            public override Color ImageMarginGradientBegin { get { return Input; } }
            public override Color ImageMarginGradientMiddle { get { return Input; } }
            public override Color ImageMarginGradientEnd { get { return Input; } }
            public override Color MenuItemSelected { get { return Color.FromArgb(35, 78, 66); } }
            public override Color MenuItemBorder { get { return Accent; } }
            public override Color MenuBorder { get { return Border; } }
        }
    }
    internal sealed partial class MainForm
    {
        private UiTheme uiTheme;
        private ToolStripButton themeButton;
        private bool selectedDarkTheme;
        private string selectedThemeMode = "SYSTEM";
        private bool themeClosing, systemThemeSubscribed, themeApplied;
        private string themeMenuAppliedMode;
        private int systemThemeCallbackPending;
        internal int themeApplyCount, systemThemeEventCount, systemThemeCallbackCount, systemThemeNoopCount;
        private ContextMenuStrip themeModes;
        private readonly Dictionary<Form, UiTheme> themedWindows = new Dictionary<Form, UiTheme>();
        internal static string NormalizeThemeMode(string value)
        {
            return string.Equals(value, "DARK", StringComparison.OrdinalIgnoreCase) ? "DARK" :
                string.Equals(value, "LIGHT", StringComparison.OrdinalIgnoreCase) ? "LIGHT" : "SYSTEM";
        }
        internal static bool ReadSystemDarkTheme()
        {
            try {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return value is int && (int)value == 0;
                }
            } catch { return false; } // Stable LIGHT fallback; never prevents startup.
        }
        // Resolve through the actual modal owner chain, including setup -> tool task.
        private static Form ThemeOwnerForm(IWin32Window owner)
        {
            Control control=owner as Control;
            if(control==null && owner!=null)control=Control.FromHandle(owner.Handle);
            return control==null?null:(control as Form ?? control.FindForm());
        }
        private static MainForm FindThemeMain(IWin32Window owner)
        {
            Form current=ThemeOwnerForm(owner) ?? Form.ActiveForm;
            var visited=new HashSet<Form>();
            while(current!=null && !current.IsDisposed && visited.Add(current)) {
                MainForm main=current as MainForm;
                if(main!=null && !main.themeClosing && !main.Disposing)return main;
                current=current.Owner;
            }
            // WinForms modal native ownership need not populate Form.Owner.
            // FGS has one main window per process.
            foreach(Form form in Application.OpenForms) {
                MainForm main=form as MainForm;
                if(main!=null && !main.IsDisposed && !main.Disposing && !main.themeClosing)return main;
            }
            return null;
        }
        internal static bool ResolvePopupDark(IWin32Window owner)
        {
            MainForm main=FindThemeMain(owner);
            if(main!=null) {
                if(main.themeApplied)return main.selectedDarkTheme;
                string mode=NormalizeThemeMode(main.config==null?null:main.config.Get("UI_THEME"));
                return mode=="DARK" || (mode=="SYSTEM" && ReadSystemDarkTheme());
            }
            Form window=ThemeOwnerForm(owner);
            return window!=null && !window.IsDisposed?window.BackColor.GetBrightness()<0.35f:ReadSystemDarkTheme();
        }
        internal static bool AttachOwnedTheme(Form window, IWin32Window owner, Control nativeScroll = null)
        {
            MainForm main=FindThemeMain(owner);
            if(main==null || !main.themeApplied)return false;
            main.AttachThemeWindow(window,nativeScroll);
            return main.themedWindows.ContainsKey(window);
        }
        private void AttachThemeWindow(Form window, Control nativeScroll = null)
        {
            if (themeClosing || window.IsDisposed || themedWindows.ContainsKey(window)) return;
            UiTheme engine = new UiTheme();
            if (nativeScroll != null) engine.EnableNativeScrollbars(nativeScroll);
            themedWindows.Add(window, engine);
            window.Disposed += ThemeWindowDisposed;
            engine.Apply(window, selectedDarkTheme);
        }
        private void ThemeWindowDisposed(object sender, EventArgs e)
        {
            Form window = (Form)sender; UiTheme engine;
            if (!themedWindows.TryGetValue(window, out engine)) return;
            window.Disposed -= ThemeWindowDisposed;
            themedWindows.Remove(window); engine.Dispose();
        }
        private void ApplySelectedTheme() { ApplySelectedTheme(false); }
        private void ApplySelectedTheme(bool force)
        {
            if (themeClosing || IsDisposed || Disposing) return;
            bool dark = selectedThemeMode == "DARK" || (selectedThemeMode == "SYSTEM" && ReadSystemDarkTheme());
            if (themeApplied && dark == selectedDarkTheme && !force) {
                ++systemThemeNoopCount;
                StartupTiming.Mark("theme.same.skipped", "mode=" + selectedThemeMode + " dark=" + dark);
                if (themeMenuAppliedMode != selectedThemeMode) {
                    UpdateThemeMenu(dark); themeMenuAppliedMode = selectedThemeMode;
                }
                return;
            }
            ++themeApplyCount;
            StartupTiming.Mark("theme.apply.begin", "mode=" + selectedThemeMode + " dark=" + dark + " force=" + force);
            uiTheme.Apply(this, dark);
            foreach (var pair in new List<KeyValuePair<Form, UiTheme>>(themedWindows))
                if (!pair.Key.IsDisposed && !pair.Key.Disposing) pair.Value.Apply(pair.Key, dark);
            UpdateThemeMenu(dark); themeMenuAppliedMode = selectedThemeMode;
            if (themeModes != null) uiTheme.Apply(themeModes, dark);
            themeApplied = true;
            StartupTiming.Mark("theme.apply.end", "count=" + themeApplyCount);
        }
        private void SystemThemeChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            // SystemEvents can arrive in bursts on a worker. Resolve mode on the UI thread.
            System.Threading.Interlocked.Increment(ref systemThemeEventCount);
            StartupTiming.Mark("theme.system.event", e == null ? "unknown" : e.Category.ToString());
            if (System.Threading.Interlocked.CompareExchange(ref systemThemeCallbackPending, 1, 0) != 0) return;
            try {
                if (themeClosing || IsDisposed || Disposing || !IsHandleCreated) {
                    System.Threading.Interlocked.Exchange(ref systemThemeCallbackPending, 0); return;
                }
                BeginInvoke((MethodInvoker)delegate {
                    System.Threading.Interlocked.Exchange(ref systemThemeCallbackPending, 0);
                    ++systemThemeCallbackCount;
                    StartupTiming.Mark("theme.system.callback", "mode=" + selectedThemeMode);
                    if (!themeClosing && !IsDisposed && !Disposing && selectedThemeMode == "SYSTEM") ApplySelectedTheme();
                });
            } catch (InvalidOperationException) {
                System.Threading.Interlocked.Exchange(ref systemThemeCallbackPending, 0);
            }
        }
        private void ReleaseThemeResources(object sender, EventArgs e)
        {
            if (themeClosing) return;
            themeClosing = true;
            if (systemThemeSubscribed) {
                Microsoft.Win32.SystemEvents.UserPreferenceChanged -= SystemThemeChanged;
                systemThemeSubscribed = false;
            }
            foreach (Form window in new List<Form>(themedWindows.Keys)) ThemeWindowDisposed(window, EventArgs.Empty);
            uiTheme.Dispose();
            themeButton.Image = null; themeModes.Dispose(); sunThemeIcon.Dispose(); moonThemeIcon.Dispose();
        }
        private Bitmap sunThemeIcon, moonThemeIcon;
        private static Bitmap CreateThemeIcon(bool sun)
        {
            Bitmap icon = new Bitmap(20, 20);
            using (Graphics g = Graphics.FromImage(icon)) {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(sun ? Color.FromArgb(245, 195, 75) : Color.FromArgb(65, 88, 125), 1.8f)) {
                    if (sun) {
                        g.DrawEllipse(pen, 6, 6, 8, 8);
                        for (int i=0; i<8; i++) {
                            double angle=i*Math.PI/4;
                            g.DrawLine(pen, (float)(10+6*Math.Cos(angle)), (float)(10+6*Math.Sin(angle)), (float)(10+9*Math.Cos(angle)), (float)(10+9*Math.Sin(angle)));
                        }
                    } else {
                        using (System.Drawing.Drawing2D.GraphicsPath crescent = new System.Drawing.Drawing2D.GraphicsPath()) {
                            crescent.AddArc(3,2,14,15,60,270);
                            crescent.AddArc(8,0,12,13,150,-180);
                            crescent.CloseFigure();
                            using (Brush brush=new SolidBrush(pen.Color)) g.FillPath(brush,crescent);
                        }
                    }
                }
            }
            return icon;
        }
        private void BuildThemeMenu(StatusStrip strip)
        {
            sunThemeIcon = CreateThemeIcon(true); moonThemeIcon = CreateThemeIcon(false);
            themeButton = new ToolStripButton();
            themeButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
            themeButton.ImageScaling = ToolStripItemImageScaling.SizeToFit;
            themeButton.AutoToolTip = false;
            themeButton.Click += delegate { SelectTheme(!selectedDarkTheme); };
            strip.Items.Add(themeButton);
            themeModes = new ContextMenuStrip();
            string[] modes = { "SYSTEM", "LIGHT", "DARK" };
            string[] labels = { UiText("跟随系统", "Follow system"), UiText("浅色", "Light"), UiText("暗色", "Dark") };
            for (int i = 0; i < modes.Length; i++) {
                string mode = modes[i];
                ToolStripMenuItem item = new ToolStripMenuItem(labels[i]); item.Tag = mode;
                item.Click += delegate { SelectThemeMode(mode); }; themeModes.Items.Add(item);
            }
            themeButton.MouseUp += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Right) themeModes.Show(Cursor.Position);
            };
        }
        private void InitializeTheme()
        {
            uiTheme = new UiTheme();
            uiTheme.EnableNativeScrollbars(listFiles);
            // Theme fallback only; the Compact timeline must remain chrome-free.
            uiTheme.EnableNativeScrollbars(log);
            foreach(string name in new[]{"COMPACT_MAIN_VIEWPORT","MAIN_MONITOR_VIEWPORT","MAIN_RESOURCE_VIEWPORT"})
                foreach(Control viewport in Controls.Find(name,true))uiTheme.EnableNativeScrollbars(viewport);
            selectedThemeMode = NormalizeThemeMode(config.Get("UI_THEME"));
            ApplySelectedTheme();
            try {
                Microsoft.Win32.SystemEvents.UserPreferenceChanged += SystemThemeChanged;
                systemThemeSubscribed = true;
            } catch { systemThemeSubscribed = false; }
            // Re-read after subscription to close the startup read/subscribe gap.
            ApplySelectedTheme();
            HandleCreated += delegate { if (!themeClosing && uiTheme != null) ApplySelectedTheme(true); };
            Disposed += ReleaseThemeResources;
        }
        private void UpdateThemeMenu(bool dark)
        {
            selectedDarkTheme = dark;
            themeButton.Image = dark ? sunThemeIcon : moonThemeIcon;
            themeButton.Text = dark ? UiText("切换为浅色", "Switch to light") : UiText("切换为暗色", "Switch to dark");
            themeButton.ToolTipText = themeButton.Text + UiText("；右键选择模式。当前：", "; right-click for mode. Current: ") +
                selectedThemeMode + (dark ? " / Dark" : " / Light") +
                (selectedThemeMode == "SYSTEM" && !systemThemeSubscribed ? UiText("（系统监听不可用，仅启动读取）", " (system listener unavailable; startup read only)") : "");
            foreach (ToolStripMenuItem item in themeModes.Items) item.Checked = (string)item.Tag == selectedThemeMode;
            themeButton.AccessibleName = themeButton.Text;
        }
        private void SelectTheme(bool dark)
        {
            SelectThemeMode(dark ? "DARK" : "LIGHT");
        }
        private void SelectThemeMode(string mode)
        {
            mode = NormalizeThemeMode(mode);
            try { config.SaveValue("UI_THEME", mode); }
            catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
            selectedThemeMode = mode; ApplySelectedTheme();
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal interface IThemeSurface { bool DarkTheme { get; set; } }
    // Shared by every explicit tooltip and ToolStrip hint. Resolve theme at display time.
    internal sealed class ThemeToolTip : ToolTip
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromDC(IntPtr dc);
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int count);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativeRect {public int Left,Top,Right,Bottom;}
        internal static Point NearPointer(Point pointer,Size size,Rectangle workingArea,float dpi)
        {
            int dx=Math.Max(12,(int)Math.Ceiling(12*dpi/96f));
            int dy=Math.Max(20,(int)Math.Ceiling(20*dpi/96f));
            int x=pointer.X+dx,y=pointer.Y+dy;
            if(x+size.Width>workingArea.Right)x=pointer.X-size.Width-dx;
            if(y+size.Height>workingArea.Bottom)y=pointer.Y-size.Height-dy;
            return new Point(Math.Max(workingArea.Left,Math.Min(x,workingArea.Right-size.Width)),
                Math.Max(workingArea.Top,Math.Min(y,workingArea.Bottom-size.Height)));
        }
        internal static bool NeedsCorrection(Point pointer,Rectangle popup,Rectangle area,float dpi)
        {
            Point expected=NearPointer(pointer,popup.Size,area,dpi);
            int tolerance=Math.Max(32,(int)Math.Ceiling(32*dpi/96f));
            return !area.Contains(popup)||Math.Abs(popup.Left-expected.X)>tolerance||Math.Abs(popup.Top-expected.Y)>tolerance;
        }
        internal static bool IsTooltipWindowClass(string name)
        {
            return string.Equals(name,"tooltips_class32",StringComparison.OrdinalIgnoreCase)||
                (name!=null&&name.StartsWith("WindowsForms10.tooltips_class32.app.",StringComparison.OrdinalIgnoreCase));
        }
        private static void PositionNativePopup(Graphics graphics)
        {
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return;
            IntPtr dc=graphics.GetHdc(),window;
            try {window=WindowFromDC(dc);}finally {graphics.ReleaseHdc(dc);}
            // Only move this draw event's tooltip, never its associated form or another popup.
            var name=new System.Text.StringBuilder(64);
            if(window==IntPtr.Zero||GetClassName(window,name,name.Capacity)==0||!IsTooltipWindowClass(name.ToString()))return;
            NativeRect rect;if(!GetWindowRect(window,out rect))return;
            Point pointer=Cursor.Position;
            Rectangle popup=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
            Rectangle area=Screen.FromPoint(pointer).WorkingArea;
            if(!NeedsCorrection(pointer,popup,area,graphics.DpiX))return;
            Point origin=NearPointer(pointer,popup.Size,area,graphics.DpiX);
            if(rect.Left!=origin.X||rect.Top!=origin.Y)
                SetWindowPos(window,IntPtr.Zero,origin.X,origin.Y,0,0,0x0001|0x0004|0x0010); // no size / z-order / activation change
        }
        internal static bool UsesDark(Control control)
        {
            if(control==null)return false;
            var menu=control as ContextMenuStrip;
            Form window=menu!=null&&menu.SourceControl!=null?menu.SourceControl.FindForm():control.FindForm();
            return (window!=null?window.BackColor:control.BackColor).GetBrightness()<0.35f;
        }
        internal static Size Measure(Graphics graphics,string text,Font font,int screenWidth)
        {
            int width=Math.Max(120,Math.Min((int)(520*graphics.DpiX/96f),screenWidth-32));
#if FGS_COMPACT
            var state=graphics.Save();
            try {
                graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                SizeF size=graphics.MeasureString(text??"",font,width-24,StringFormat.GenericDefault);
                return new Size(size.Height>font.Height*1.5?width:Math.Min(width,(int)Math.Ceiling(size.Width)+26),(int)Math.Ceiling(size.Height)+20);
            } finally {graphics.Restore(state);}
#else
            SizeF size=graphics.MeasureString(text??"",font,width-24,StringFormat.GenericDefault);
            return new Size(size.Height>font.Height*1.5?width:Math.Min(width,(int)Math.Ceiling(size.Width)+26),(int)Math.Ceiling(size.Height)+20);
#endif
        }
        internal static void Render(Graphics graphics,Rectangle bounds,string text,Font font,bool dark)
        {
            using(var brush=new SolidBrush(dark?UiTheme.Surface:SystemColors.Info))graphics.FillRectangle(brush,bounds);
            using(var pen=new Pen(dark?UiTheme.Border:SystemColors.InfoText))graphics.DrawRectangle(pen,bounds.X,bounds.Y,Math.Max(0,bounds.Width-1),Math.Max(0,bounds.Height-1));
#if FGS_COMPACT
            // The popup DC can default to unsmoothed text. Use the same opaque
            // antialiased text path as the dark labels, buttons and combos.
            ThemeDrawing.DrawNativeText(graphics,text??"",font,
                new Rectangle(bounds.X+12,bounds.Y+9,Math.Max(1,bounds.Width-24),Math.Max(1,bounds.Height-18)),
                dark?UiTheme.TextColor:SystemColors.InfoText,dark?UiTheme.Surface:SystemColors.Info,
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
#else
            using(var brush=new SolidBrush(dark?UiTheme.TextColor:SystemColors.InfoText))
                graphics.DrawString(text??"",font,brush,new RectangleF(bounds.X+12,bounds.Y+9,Math.Max(1,bounds.Width-24),Math.Max(1,bounds.Height-18)),StringFormat.GenericDefault);
#endif
        }
        internal ThemeToolTip()
        {
            OwnerDraw=true;IsBalloon=false;UseAnimation=false;UseFading=false;AutoPopDelay=20000;
            Popup+=delegate(object sender,PopupEventArgs e) {
                Control c=e.AssociatedControl;Font font=c!=null?c.Font:SystemFonts.MessageBoxFont;
                using(Graphics graphics=c!=null?c.CreateGraphics():Graphics.FromHwnd(IntPtr.Zero))
                    e.ToolTipSize=Measure(graphics,c!=null?GetToolTip(c):"",font,Screen.FromPoint(Cursor.Position).WorkingArea.Width);
            };
            Draw+=delegate(object sender,DrawToolTipEventArgs e) {
                PositionNativePopup(e.Graphics);
                Render(e.Graphics,e.Bounds,e.ToolTipText,e.AssociatedControl!=null?e.AssociatedControl.Font:SystemFonts.MessageBoxFont,UsesDark(e.AssociatedControl));
            };
        }
    }

    internal static class ThemeDrawing
    {
        // One GDI+ text path for parent-backed and buffered custom controls.
        internal static void DrawText(Graphics graphics, string text, Font font, Rectangle bounds, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0) return;
            // Keep all custom paint inside GDI+: no temporary HDC on parent-backed paint surfaces.
            using (StringFormat format = new StringFormat())
            using (Brush brush = new SolidBrush(color)) {
                format.Alignment = (flags & TextFormatFlags.Right) != 0 ? StringAlignment.Far :
                    (flags & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center : StringAlignment.Near;
                format.LineAlignment = (flags & TextFormatFlags.Bottom) != 0 ? StringAlignment.Far :
                    (flags & TextFormatFlags.VerticalCenter) != 0 ? StringAlignment.Center : StringAlignment.Near;
                if ((flags & TextFormatFlags.WordBreak) == 0) format.FormatFlags |= StringFormatFlags.NoWrap;
                format.Trimming = (flags & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisCharacter : StringTrimming.Character;
                format.HotkeyPrefix = (flags & TextFormatFlags.NoPrefix) != 0 ? System.Drawing.Text.HotkeyPrefix.None :
                    (flags & TextFormatFlags.HidePrefix) != 0 ? System.Drawing.Text.HotkeyPrefix.Hide : System.Drawing.Text.HotkeyPrefix.Show;
                System.Drawing.Drawing2D.GraphicsState saved = graphics.Save();
                try {
                    graphics.SetClip(bounds, System.Drawing.Drawing2D.CombineMode.Intersect);
#if FGS_COMPACT
                    graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    graphics.DrawString(text, font, brush, bounds, format);
                } finally { graphics.Restore(saved); }
            }
        }
        // Render on an opaque RGB bitmap, with explicit text smoothing, then
        // copy unscaled to the buffered surface. Do not change OS font settings.
        internal static void DrawNativeText(Graphics graphics,string text,Font font,Rectangle bounds,Color color,Color background,TextFormatFlags flags)
        {
            if(string.IsNullOrEmpty(text)||bounds.Width<=0||bounds.Height<=0)return;
            using(var bitmap=new Bitmap(bounds.Width,bounds.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb)) {
                bitmap.SetResolution(graphics.DpiX,graphics.DpiY);
                using(var buffer=Graphics.FromImage(bitmap)) {
                    buffer.Clear(background);
                    DrawText(buffer,text,font,new Rectangle(Point.Empty,bounds.Size),color,flags);
#else
                    graphics.DrawString(text, font, brush, bounds, format);
                } finally { graphics.Restore(saved); }
            }
        }
        // Match the native enabled controls' GDI text metrics. Never acquire an HDC
        // from parent-backed/buffered paint graphics: rasterize on an opaque bitmap,
        // then copy it through GDI+, preserving the existing flicker-free paint path.
        internal static void DrawNativeText(Graphics graphics,string text,Font font,Rectangle bounds,Color color,Color background,TextFormatFlags flags)
        {
            if(string.IsNullOrEmpty(text)||bounds.Width<=0||bounds.Height<=0)return;
            using(var bitmap=new Bitmap(bounds.Width,bounds.Height)) {
                bitmap.SetResolution(graphics.DpiX,graphics.DpiY);
                using(var buffer=Graphics.FromImage(bitmap)) {
                    buffer.Clear(background);
                    TextRenderer.DrawText(buffer,text,font,new Rectangle(Point.Empty,bounds.Size),color,background,flags);
#endif
                }
                graphics.DrawImageUnscaled(bitmap,bounds.Location);
            }
        }
        internal static TextFormatFlags TextFlags(ContentAlignment align, bool ellipsis)
        {
            TextFormatFlags f = TextFormatFlags.WordBreak;
            if (align == ContentAlignment.TopCenter || align == ContentAlignment.MiddleCenter || align == ContentAlignment.BottomCenter) f |= TextFormatFlags.HorizontalCenter;
            else if (align == ContentAlignment.TopRight || align == ContentAlignment.MiddleRight || align == ContentAlignment.BottomRight) f |= TextFormatFlags.Right;
            if (align == ContentAlignment.MiddleLeft || align == ContentAlignment.MiddleCenter || align == ContentAlignment.MiddleRight) f |= TextFormatFlags.VerticalCenter;
            else if (align == ContentAlignment.BottomLeft || align == ContentAlignment.BottomCenter || align == ContentAlignment.BottomRight) f |= TextFormatFlags.Bottom;
            if (ellipsis) f |= TextFormatFlags.EndEllipsis;
            return f;
        }
    }
    // Managed paint of the entire tab surface, retaining native tab layout and input.
    // No post-WM_PAINT overlay: the framework routes painting here in dark mode.
    internal sealed class ThemeTabControl : TabControl, IThemeSurface
    {
        private bool dark, oldUserPaint, oldAllPaint, oldBuffered;
        private TabDrawMode originalDrawMode;
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if (dark == value) return;
                if (value) {
                    originalDrawMode = DrawMode;
                    oldUserPaint = GetStyle(ControlStyles.UserPaint);
                    oldAllPaint = GetStyle(ControlStyles.AllPaintingInWmPaint);
                    oldBuffered = GetStyle(ControlStyles.OptimizedDoubleBuffer);
                }
                dark = value;
                DrawMode = dark ? TabDrawMode.OwnerDrawFixed : originalDrawMode;
                SetStyle(ControlStyles.UserPaint, dark || oldUserPaint);
                SetStyle(ControlStyles.AllPaintingInWmPaint, dark || oldAllPaint);
                SetStyle(ControlStyles.OptimizedDoubleBuffer, dark || oldBuffered);
                UpdateStyles(); Invalidate(true);
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!dark) { base.OnPaintBackground(e); return; }
            using (Brush brush = new SolidBrush(UiTheme.Surface)) e.Graphics.FillRectangle(brush,ClientRectangle);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!dark) { base.OnPaint(e); return; }
            if (IsDisposed || Disposing) return;
            Rectangle body = DisplayRectangle; body.Inflate(2,2);
            using (Pen pen = new Pen(UiTheme.Border))
                e.Graphics.DrawRectangle(pen,body.X,body.Y,Math.Max(0,body.Width-1),Math.Max(0,body.Height-1));
            for (int i=0; i<TabCount; i++) DrawHeader(e.Graphics,i,GetTabRect(i));
        }
        private void DrawHeader(Graphics graphics,int index,Rectangle bounds)
        {
            if (IsDisposed || Disposing || index < 0 || index >= TabPages.Count || bounds.Width <= 0 || bounds.Height <= 0) return;
            bool selected = index == SelectedIndex;
#if FGS_COMPACT
            Color background=selected?Color.FromArgb(20,115,69):UiTheme.Input;
            using (Brush brush = new SolidBrush(background)) graphics.FillRectangle(brush,bounds);
            using (Pen pen = new Pen(selected ? Color.FromArgb(31,137,84) : UiTheme.Border))
                graphics.DrawRectangle(pen,bounds.X,bounds.Y,Math.Max(0,bounds.Width-1),Math.Max(0,bounds.Height-1));
            ThemeDrawing.DrawText(graphics,TabPages[index].Text,Font,Rectangle.Inflate(bounds,-3,-2),
                Enabled && TabPages[index].Enabled ? (selected?Color.White:UiTheme.TextColor) : UiTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (selected && Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(graphics,Rectangle.Inflate(bounds,-3,-3),Color.White,background);
#else
            using (Brush brush = new SolidBrush(selected ? UiTheme.Input : UiTheme.Surface)) graphics.FillRectangle(brush,bounds);
            using (Pen pen = new Pen(selected ? UiTheme.FieldFocusBorder : UiTheme.Border))
                graphics.DrawRectangle(pen,bounds.X,bounds.Y,Math.Max(0,bounds.Width-1),Math.Max(0,bounds.Height-1));
            ThemeDrawing.DrawText(graphics,TabPages[index].Text,Font,Rectangle.Inflate(bounds,-3,-2),
                Enabled && TabPages[index].Enabled ? UiTheme.TextColor : UiTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (selected && Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(graphics,Rectangle.Inflate(bounds,-3,-3),UiTheme.TextColor,UiTheme.Input);
#endif
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (!dark) { base.OnDrawItem(e); return; }
            DrawHeader(e.Graphics,e.Index,e.Bounds);
        }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); if(dark) Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if(dark) Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if(dark) Invalidate(); }
    }
    // Single-line fields only. Keep the native edit/caret/selection, recolor its NC border.
    // Never attach this border painter to multi-line logs or scrollbar controls.
    internal sealed class ThemeTextBox : TextBox, IThemeSurface
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr window,IntPtr rect,IntPtr region,uint flags);
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window,string appName,string idList);
        private bool dark, hover;
        private BorderStyle originalBorder;
        private bool OwnsBorder { get { return dark && !Multiline && BorderStyle != BorderStyle.None; } }
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if (dark == value) return;
                if (value) originalBorder = BorderStyle;
                dark = value;
                // Preserve native edit metrics, caret and selection.
                if (!dark) BorderStyle = originalBorder;
                ApplyEditTheme();
                if(IsHandleCreated && !IsDisposed && !Disposing) {
                    Invalidate();
                    RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x401);
                }
            }
        }
        private void ApplyEditTheme()
        {
            if(!IsHandleCreated || IsDisposed || Disposing || Multiline)return;
            // Disable only this edit's native hover animation while its frame is ours.
            // NULL/NULL restores native Windows rendering in light mode.
            try { SetWindowTheme(Handle,dark ? "" : null,dark ? "" : null); }
            catch(DllNotFoundException) { }
            catch(EntryPointNotFoundException) { }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyEditTheme();
        }
        private bool PaintBorder()
        {
            if(!OwnsBorder || IsDisposed || Disposing || !IsHandleCreated)return false;
            IntPtr dc=IntPtr.Zero;
            try {
                dc=GetWindowDC(Handle);
                if(dc==IntPtr.Zero)return false;
                using(Graphics g=Graphics.FromHdc(dc))
                using(Pen pen=new Pen(!Enabled ? UiTheme.Border : Focused ? UiTheme.FieldFocusBorder : hover ? UiTheme.FieldHoverBorder : UiTheme.Border)) {
                    g.DrawRectangle(pen,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));
                    if(BorderStyle==BorderStyle.Fixed3D) {
                        using(Pen inner=new Pen(UiTheme.Input))
                            g.DrawRectangle(inner,1,1,Math.Max(0,Width-3),Math.Max(0,Height-3));
                    }
                }
                return true;
            } catch(DllNotFoundException) { return false; }
              catch(EntryPointNotFoundException) { return false; }
            finally { if(dc!=IntPtr.Zero)ReleaseDC(Handle,dc); }
        }
        protected override void WndProc(ref Message m)
        {
            // Do not draw a native light frame before covering it with our dark frame.
            if(m.Msg==0x85 && PaintBorder()) { m.Result=IntPtr.Zero; return; }
            base.WndProc(ref m);
            if(m.Msg==0xF)PaintBorder();
        }
        protected override void OnMouseEnter(EventArgs e) { hover=true; base.OnMouseEnter(e); PaintBorder(); }
        protected override void OnMouseLeave(EventArgs e) { hover=false; base.OnMouseLeave(e); PaintBorder(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); PaintBorder(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); PaintBorder(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); PaintBorder(); }
    }
    // Paint a client-area frame; never paint over native scrollbars or the RichEdit NC area.
    internal sealed class ThemeLogFrame : Panel, IThemeSurface
    {
        private readonly TextBoxBase edit;
        private readonly BorderStyle originalBorder;
        private bool dark;
        internal ThemeLogFrame(TextBoxBase control)
        {
            edit=control; originalBorder=control.BorderStyle;
            Dock=DockStyle.Fill; Margin=Padding.Empty;
            Controls.Add(control);
        }
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if(dark==value)return;
                dark=value;
                Padding=dark ? new Padding(1) : Padding.Empty;
                edit.BorderStyle=dark ? BorderStyle.None : originalBorder;
                Invalidate();
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(!dark || IsDisposed || Disposing)return;
            using(Pen pen=new Pen(UiTheme.Border))
                e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1));
        }
    }
    // Gallery UI only: preserve LightSteelBlue selection semantics through palette snapshots.
    internal sealed class ThemeSelectionPanel : Panel, IThemeSurface
    {
        private bool dark;
        private BorderStyle originalBorder;
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if(dark==value)return;
                if(value)originalBorder=BorderStyle;
                dark=value;BorderStyle=dark?BorderStyle.None:originalBorder;Invalidate();
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(!dark || IsDisposed || Disposing)return;
            using(Pen pen=new Pen(BackColor.ToArgb()==Color.FromArgb(35,78,66).ToArgb()?UiTheme.FieldFocusBorder:UiTheme.Border))
                e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1));
        }
    }
    // Semantic color swatch: its BackColor is data read by ColorDialog and subtitle state.
    // Keep native rendering and all explicit colors outside palette remapping.
    internal sealed class ThemeColorButton : Button { }
    internal sealed class ThemeLabel : Label, IThemeSurface
    {
        public ThemeLabel() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!DarkTheme) { base.OnPaintBackground(e); return; }
            using (Brush brush = new SolidBrush(BackColor)) e.Graphics.FillRectangle(brush,ClientRectangle);
        }

        public bool DarkTheme { get; set; }
        protected override void OnPaint(PaintEventArgs e)
        {
#if FGS_COMPACT
            if (!DarkTheme || Image != null || ImageList != null) { base.OnPaint(e); return; }
            Rectangle r = new Rectangle(Padding.Left, Padding.Top, Math.Max(0,ClientSize.Width-Padding.Horizontal),Math.Max(0,ClientSize.Height-Padding.Vertical));
            ThemeDrawing.DrawNativeText(e.Graphics,Text,Font,r,Enabled?ForeColor:UiTheme.Muted,BackColor,ThemeDrawing.TextFlags(TextAlign,AutoEllipsis) | (UseMnemonic ? (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix) : TextFormatFlags.NoPrefix));
#else
            if (!DarkTheme || Enabled || Image != null) { base.OnPaint(e); return; }
            Rectangle r = new Rectangle(Padding.Left, Padding.Top, Math.Max(0,ClientSize.Width-Padding.Horizontal),Math.Max(0,ClientSize.Height-Padding.Vertical));
            ThemeDrawing.DrawNativeText(e.Graphics,Text,Font,r,UiTheme.Muted,BackColor,ThemeDrawing.TextFlags(TextAlign,AutoEllipsis) | (UseMnemonic ? (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix) : TextFormatFlags.NoPrefix));
#endif
        }
    }
    // Confine descendant-window composition to the small grain surface, never the main Form.
    internal sealed class GrainLayoutPanel : TableLayoutPanel
    {
        private readonly bool composeChildren;
        internal GrainLayoutPanel() : this(true) { }
        internal GrainLayoutPanel(bool compose)
        {
            composeChildren=compose;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override CreateParams CreateParams
        {
            get { var p=base.CreateParams; if(composeChildren)p.ExStyle|=0x02000000; return p; }
        }
    }
    internal sealed class ThemeGroupBox : GroupBox, IThemeSurface
    {
        public ThemeGroupBox() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!DarkTheme) { base.OnPaintBackground(e); return; }
            using (Brush brush = new SolidBrush(BackColor)) e.Graphics.FillRectangle(brush,ClientRectangle);
        }

        public bool DarkTheme { get; set; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!DarkTheme) { base.OnPaint(e); return; }
            int gap = TextRenderer.MeasureText(" ",Font).Width;
            int y = Font.Height/2;
#if FGS_COMPACT
            using (Pen p = new Pen(Color.FromArgb(52,52,52))) e.Graphics.DrawLine(p,0,y,Math.Max(0,Width-1),y);
#else
            using (Pen p = new Pen(UiTheme.Border)) e.Graphics.DrawRectangle(p,0,y,Math.Max(0,Width-1),Math.Max(0,Height-y-1));
#endif
            Size size = TextRenderer.MeasureText(Text,Font);
            Rectangle r = new Rectangle(gap,0,Math.Min(size.Width,Math.Max(0,Width-2*gap)),Font.Height+2);
            using (Brush b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b,r);
            ThemeDrawing.DrawText(e.Graphics,Text,Font,r,Enabled ? ForeColor : UiTheme.Muted,TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
    }
    internal sealed class ThemeButton : Button, IThemeSurface
    {
        public bool DarkTheme { get; set; }
        private bool keyboardPressed;
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space)keyboardPressed=true;base.OnKeyDown(e);Invalidate();}
        protected override void OnKeyUp(KeyEventArgs e){if(e.KeyCode==Keys.Space)keyboardPressed=false;base.OnKeyUp(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){keyboardPressed=false;base.OnLostFocus(e);Invalidate();}
        protected override void OnEnabledChanged(EventArgs e){keyboardPressed=false;base.OnEnabledChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(!DarkTheme||Image!=null||ImageList!=null)return;
            // Keep the framework border and interaction; both text states share
            // the same rectangle, padding, renderer and mnemonic flags.
            bool hover=ClientRectangle.Contains(PointToClient(Cursor.Position));
            bool pressed=Enabled&&(keyboardPressed||(Capture&&hover&&(MouseButtons&MouseButtons.Left)!=0));
            Color background=!Enabled?UiTheme.Input:pressed?FlatAppearance.MouseDownBackColor:hover?FlatAppearance.MouseOverBackColor:BackColor;
            if(background.IsEmpty)background=BackColor;
            Rectangle interior=Rectangle.Inflate(ClientRectangle,-1,-1);
            using(Brush brush=new SolidBrush(background))e.Graphics.FillRectangle(brush,interior);
            if(!Enabled)using(Pen pen=new Pen(UiTheme.Border))e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));
            Rectangle text=Rectangle.FromLTRB(3+Padding.Left,2+Padding.Top,Math.Max(3+Padding.Left,Width-3-Padding.Right),Math.Max(2+Padding.Top,Height-2-Padding.Bottom));
            ThemeDrawing.DrawNativeText(e.Graphics,Text,Font,text,Enabled?ForeColor:UiTheme.Muted,background,ThemeDrawing.TextFlags(TextAlign,AutoEllipsis) | (UseMnemonic?(ShowKeyboardCues?0:TextFormatFlags.HidePrefix):TextFormatFlags.NoPrefix));
            if(Enabled&&Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-4,-4),ForeColor,background);
        }
    }
    // Keep framework interaction; use one dark glyph/text layout for both enabled states.
    internal sealed class ThemeCheckBox : CheckBox, IThemeSurface
    {
        private bool dark;
        private bool SingleLineText {get{return AutoSize&&Text.IndexOf('\n')<0&&Text.IndexOf('\r')<0;}}
        public override Size GetPreferredSize(Size proposedSize)
        {
            Size native=base.GetPreferredSize(proposedSize);
            if(!dark||!SingleLineText||Appearance!=Appearance.Normal||CheckAlign!=ContentAlignment.MiddleLeft||RightToLeft==RightToLeft.Yes||Image!=null||ImageList!=null)return native;
            int glyph=Math.Max(9,(int)Math.Round(13.0*DeviceDpi/96.0));
            Size text=TextRenderer.MeasureText(Text,Font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            // Match the custom glyph, gap and native text overhang; the framework's
            // flat-checkbox preferred width assumes a smaller native text gap.
            return new Size(Math.Max(native.Width,Padding.Horizontal+glyph+4+text.Width+2),Math.Max(native.Height,Padding.Vertical+Math.Max(glyph,text.Height)));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!dark || Appearance != Appearance.Normal || CheckAlign != ContentAlignment.MiddleLeft || RightToLeft == RightToLeft.Yes || Image!=null || ImageList!=null) return;
            // Remove the native glyph and text together so no fragments of the
            // enabled text survive beside the common custom text rectangle.
            using(Brush background=new SolidBrush(BackColor))e.Graphics.FillRectangle(background,ClientRectangle);
            // The flat adapter uses a pale disabled fill. Keep both states dark and
            // draw the mark explicitly so Checked and Indeterminate remain legible.
            int box = Math.Max(9, (int)Math.Round(13.0 * e.Graphics.DpiX / 96.0));
            Rectangle bounds = new Rectangle(Padding.Left, Padding.Top + Math.Max(0, (Height-Padding.Vertical-box)/2), box, box);
#if FGS_COMPACT
            Color glyphFill = Enabled && CheckState != CheckState.Unchecked ? Color.FromArgb(25,135,84) : UiTheme.Input;
            using (Brush fill = new SolidBrush(glyphFill)) e.Graphics.FillRectangle(fill,bounds);
#else
            using (Brush fill = new SolidBrush(UiTheme.Input)) e.Graphics.FillRectangle(fill,bounds);
#endif
            using (Pen border = new Pen(Enabled ? Color.FromArgb(160,165,172) : Color.FromArgb(105,110,118)))
                e.Graphics.DrawRectangle(border,bounds.X,bounds.Y,bounds.Width-1,bounds.Height-1);
            if (CheckState != CheckState.Unchecked) {
                Color mark = Enabled ? Color.White : Color.FromArgb(205,210,216);
                float unit = box / 13f;
                if (CheckState == CheckState.Indeterminate) {
                    using (Brush fill = new SolidBrush(mark))
                        e.Graphics.FillRectangle(fill,bounds.X+3*unit,bounds.Y+5*unit,7*unit,3*unit);
                } else {
                    using (Pen pen = new Pen(mark,Math.Max(2f,2f*unit))) {
                        pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                        e.Graphics.DrawLines(pen,new PointF[] {
                            new PointF(bounds.X+3*unit,bounds.Y+6*unit),
                            new PointF(bounds.X+5.5f*unit,bounds.Y+9*unit),
                            new PointF(bounds.X+10*unit,bounds.Y+3.5f*unit) });
                    }
                }
            }
            Rectangle r = new Rectangle(Padding.Left+box+4,Padding.Top,Math.Max(0,Width-Padding.Horizontal-box-4),Math.Max(0,Height-Padding.Vertical));
            TextFormatFlags flags=ThemeDrawing.TextFlags(TextAlign,AutoEllipsis);
            if(SingleLineText)flags=(flags&~TextFormatFlags.WordBreak)|TextFormatFlags.SingleLine;
            ThemeDrawing.DrawNativeText(e.Graphics,Text,Font,r,Enabled?ForeColor:UiTheme.Muted,BackColor,flags | (UseMnemonic ? (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix) : TextFormatFlags.NoPrefix));
            if(Enabled&&Focused&&ShowFocusCues&&r.Width>2&&r.Height>2)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(r,-1,-1),ForeColor,BackColor);
        }
        private FlatStyle originalStyle;
        private Color originalBorder, originalChecked, originalHover, originalDown;
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if (dark == value) return;
                if (value) {
                    originalStyle = FlatStyle;
                    originalBorder = FlatAppearance.BorderColor;
                    originalChecked = FlatAppearance.CheckedBackColor;
                    originalHover = FlatAppearance.MouseOverBackColor;
                    originalDown = FlatAppearance.MouseDownBackColor;
                }
                dark = value;
                FlatStyle = dark ? FlatStyle.Flat : originalStyle;
                FlatAppearance.BorderColor = dark ? UiTheme.Border : originalBorder;
                FlatAppearance.CheckedBackColor = dark ? UiTheme.Input : originalChecked;
                FlatAppearance.MouseOverBackColor = dark ? UiTheme.Input : originalHover;
                FlatAppearance.MouseDownBackColor = dark ? UiTheme.Input : originalDown;
                Invalidate();
            }
        }
    }
    internal sealed class ThemeListView : ListView, IThemeSurface
    {
        // Keep native painting enabled during background queue preparation.
        // Suppress only user input; programmatic selection and scrolling stay usable.
        internal bool PreparationInputLocked;
        private static bool IsPreparationInput(int message)
        {
            return (message>=0x0100&&message<=0x0109) || // keyboard
                   (message>=0x0201&&message<=0x0209) || // mouse buttons
                   (message>=0x020B&&message<=0x020D) || // X buttons
                   message==0x007B; // context menu
        }
        private Form restoreOwner;
        private bool restorePaintPending;
        internal bool MiddleEllipsisFirstColumn;
        internal bool UseItemColors;
        internal bool SuppressEmptyColumnLines;
#if FGS_COMPACT
        internal bool SuppressItemGrid;
        internal bool ImmersiveTimeline;
        private bool hidingTimelineBars;
        private bool timelineResizePending;
        private int timelineWheelRemainder;
        internal ThemeListView() { DoubleBuffered=true; }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowScrollBar(IntPtr hwnd,int bar,bool show);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongW")]
        private static extern int TimelineWindowStyle(IntPtr hwnd,int index);
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (!ImmersiveTimeline || hidingTimelineBars || timelineResizePending ||
                !IsHandleCreated || IsDisposed || Disposing) return;
            timelineResizePending = true;
            BeginInvoke((MethodInvoker)delegate {
                timelineResizePending = false;
                // Column sizing and the native resize must finish before hiding both bars.
                HideTimelineScrollbars(afterLayout: true);
            });
        }
        // Native WM_MOUSEWHEEL depends on WS_VSCROLL; the immersive list
        // deliberately has no scrollbar style. Scroll its native viewport directly.
        private void ScrollTimelineWheel(ref Message m)
        {
            m.Result=IntPtr.Zero;
            if(IsDisposed||Disposing||!IsHandleCreated)return;
            int lines=SystemInformation.MouseWheelScrollLines;
            if(lines==0){timelineWheelRemainder=0;return;}
            int delta=timelineWheelRemainder+(short)((m.WParam.ToInt64()>>16)&0xffff);
            int steps=delta/120;
            timelineWheelRemainder=delta%120;
            if(steps==0)return;
            IntPtr hwnd=m.HWnd;
            int count=SendMessage(hwnd,0x1004,IntPtr.Zero,IntPtr.Zero).ToInt32(); // LVM_GETITEMCOUNT
            int page=Math.Max(1,SendMessage(hwnd,0x1028,IntPtr.Zero,IntPtr.Zero).ToInt32()); // LVM_GETCOUNTPERPAGE
            int top=SendMessage(hwnd,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32(); // LVM_GETTOPINDEX
            if(count<=page||top<0||top>=count)return;
            int target=(int)Math.Max(0L,Math.Min((long)count-page,top-(long)steps*(lines<0?page:lines)));
            if(target==top)return;
            NativeRect row=new NativeRect();
            if(SendRect(hwnd,0x100E,new IntPtr(top),ref row)!=IntPtr.Zero&&row.Bottom>row.Top)
            {
                long pixels=(long)(target-top)*(row.Bottom-row.Top);
                SendMessage(hwnd,0x1014,IntPtr.Zero,new IntPtr((int)Math.Max(int.MinValue,Math.Min(int.MaxValue,pixels)))); // LVM_SCROLL
            }
            // Some native versions also require scrollbar styles for LVM_SCROLL.
            // Ensure the appropriate edge row is visible without changing selection.
            int actual=SendMessage(hwnd,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32();
            if(actual!=target)
                SendMessage(hwnd,0x1013,new IntPtr(target<actual?target:Math.Min(count-1,target+page-1)),IntPtr.Zero); // LVM_ENSUREVISIBLE
            HideTimelineScrollbars();
        }
        private void HideTimelineScrollbars(bool afterLayout = false)
        {
            if(!ImmersiveTimeline||hidingTimelineBars||!IsHandleCreated||IsDisposed||Disposing)return;
            if(!afterLayout&&(TimelineWindowStyle(Handle,-16)&0x00300000)==0)return;
            hidingTimelineBars=true;
            try {ShowScrollBar(Handle,3,false);}
            finally {hidingTimelineBars=false;}
        }
#else
        internal ThemeListView() { DoubleBuffered=true; }
#endif
        protected override void OnColumnWidthChanged(ColumnWidthChangedEventArgs e)
        { base.OnColumnWidthChanged(e);if(MiddleEllipsisFirstColumn)Invalidate(); }
        private void BindRestoreOwner()
        {
            Form owner=FindForm();if(restoreOwner==owner)return;
            UnbindRestoreOwner();restoreOwner=owner;
            if(owner!=null){owner.Activated+=RestoreOwnerChanged;owner.Resize+=RestoreOwnerChanged;
#if FGS_COMPACT
                if(ImmersiveTimeline){owner.Move+=RestoreOwnerChanged;owner.ResizeEnd+=RestoreOwnerChanged;}
#endif
            }
        }
        private void UnbindRestoreOwner()
        {if(restoreOwner!=null){restoreOwner.Activated-=RestoreOwnerChanged;restoreOwner.Resize-=RestoreOwnerChanged;
#if FGS_COMPACT
            restoreOwner.Move-=RestoreOwnerChanged;restoreOwner.ResizeEnd-=RestoreOwnerChanged;
#endif
            restoreOwner=null;}}
        private void RestoreOwnerChanged(object sender,EventArgs e) { QueueRestorePaint(); }
        protected override void OnVisibleChanged(EventArgs e) {base.OnVisibleChanged(e);if(Visible)QueueRestorePaint();}
        private void QueueRestorePaint()
        {
            if(restorePaintPending||!IsHandleCreated||IsDisposed||Disposing||!Visible||
                (restoreOwner!=null&&restoreOwner.WindowState==FormWindowState.Minimized))return;
            restorePaintPending=true;
            try {BeginInvoke(new Action(delegate {
                restorePaintPending=false;
                if(IsDisposed||Disposing||!IsHandleCreated||!Visible||ClientSize.Height<1||
                    (restoreOwner!=null&&restoreOwner.WindowState==FormWindowState.Minimized))return;
                // EnsureVisible on a minimized native list can leave a positive row-origin gap.
                // Repair only that impossible gap; preserve a legitimate scrolled viewport.
                if(View==View.Details&&Items.Count>0&&header!=null) {
                    NativeRect rect;
                    if(GetClientRect(header.Handle,out rect)) {
                        int gap=Items[0].Bounds.Top-(rect.Bottom-rect.Top);
                        if(gap>2)SendMessage(Handle,0x1014,IntPtr.Zero,new IntPtr(gap)); // LVM_SCROLL
                    }
                    SendMessage(Handle,0x1015,IntPtr.Zero,new IntPtr(Items.Count-1)); // LVM_REDRAWITEMS
                }
#if FGS_COMPACT
                HideTimelineScrollbars(afterLayout:true);
#endif
                Invalidate(true);
                if(header!=null)InvalidateRect(header.Handle,IntPtr.Zero,true);
            }));}catch(InvalidOperationException){restorePaintPending=false;}
        }
        private bool dark;
        private HeaderTailWindow header;
        internal event ColumnClickEventHandler ColumnHeaderDoubleClick;
        private void HeaderDoubleClick(IntPtr position)
        {
            int x=(short)(position.ToInt64()&0xffff),y=(short)((position.ToInt64()>>16)&0xffff);
            for(int i=0;i<Columns.Count;i++) {
                NativeRect rect=new NativeRect();
                if(SendRect(header.Handle,0x1207,new IntPtr(i),ref rect)==IntPtr.Zero)continue;
                // Leave divider double-click to native column auto-sizing.
                if(x>=rect.Left+4 && x<rect.Right-4 && y>=rect.Top && y<rect.Bottom) {
                    var handler=ColumnHeaderDoubleClick;if(handler!=null)handler(this,new ColumnClickEventArgs(i));return;
                }
            }
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativeRect { internal int Left,Top,Right,Bottom; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct TimelineNotifyHeader { internal IntPtr Window,Id; internal int Code; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct TimelineCustomDraw {
            internal TimelineNotifyHeader Header;
            internal uint Stage;
            internal IntPtr Hdc;
            internal NativeRect Bounds;
        }
        // Native ListView can leave column rules below the last owner-drawn
        // row even with gridlines disabled. Paint the unused client area in
        // the same native custom-draw pass, without a second WM_PAINT/GetDC.
        private void PaintTimelineEmptyArea(ref Message m)
        {
            if(!SuppressEmptyColumnLines||!dark||m.Msg!=0x204e||m.LParam==IntPtr.Zero||IsDisposed||Disposing||!IsHandleCreated)return;
            var header=(TimelineNotifyHeader)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam,typeof(TimelineNotifyHeader));
            if(header.Code!=-12||header.Window!=m.HWnd)return; // NM_CUSTOMDRAW
            var draw=(TimelineCustomDraw)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam,typeof(TimelineCustomDraw));
            if(draw.Stage==1){m.Result=new IntPtr(m.Result.ToInt64()|0x10);return;} // CDRF_NOTIFYPOSTPAINT
            if(draw.Stage!=2||draw.Hdc==IntPtr.Zero)return; // CDDS_POSTPAINT

            // A native paint may re-enter while ListView.Items is being inserted,
            // removed or cleared. Its managed item mapping is not yet stable.
            // Query the same native list for its actual row count and geometry.
            NativeRect client;
            if(!GetClientRect(header.Window,out client))return;
            int count=SendMessage(header.Window,0x1004,IntPtr.Zero,IntPtr.Zero).ToInt32(); // LVM_GETITEMCOUNT
            if(count<0)return;
            if(count>0){
                NativeRect last=new NativeRect(); // LVIR_BOUNDS = 0 in Left
                if(SendRect(header.Window,0x100E,new IntPtr(count-1),ref last)==IntPtr.Zero)return; // LVM_GETITEMRECT
                if(last.Bottom<=last.Top)return;
                client.Top=Math.Max(client.Top,last.Bottom);
            }
            if(client.Bottom<=client.Top||client.Right<=client.Left)return;
            Color color=BackColor;
            IntPtr brush=CreateTimelineBrush((uint)(color.R|(color.G<<8)|(color.B<<16)));
            if(brush==IntPtr.Zero)return;
            try{FillTimelineRect(draw.Hdc,ref client,brush);}
            finally{DeleteTimelineBrush(brush);}
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll",EntryPoint="CreateSolidBrush")]
        private static extern IntPtr CreateTimelineBrush(uint color);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="FillRect")]
        private static extern int FillTimelineRect(IntPtr hdc,ref NativeRect rect,IntPtr brush);
        [System.Runtime.InteropServices.DllImport("gdi32.dll",EntryPoint="DeleteObject")]
        private static extern bool DeleteTimelineBrush(IntPtr brush);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        private static extern IntPtr SendRect(IntPtr window,int message,IntPtr wParam,ref NativeRect rect);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window,out NativeRect rect);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr window,IntPtr rect,bool erase);
        public bool DarkTheme
        {
            get { return dark; }
            set { if(dark==value)return;dark=value;AttachHeader();if(header!=null)InvalidateRect(header.Handle,IntPtr.Zero,true); }
        }
        private void AttachHeader()
        {
            if(!IsHandleCreated || IsDisposed || Disposing)return;
            IntPtr handle=SendMessage(Handle,0x101F,IntPtr.Zero,IntPtr.Zero); // LVM_GETHEADER
            if(header!=null && header.Handle==handle)return;
            if(header!=null){header.ReleaseHandle();header=null;}
            if(handle!=IntPtr.Zero){header=new HeaderTailWindow(this);header.AssignHandle(handle);}
        }
#if FGS_COMPACT
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e);AttachHeader();BindRestoreOwner();HideTimelineScrollbars(); }
#else
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e);AttachHeader();BindRestoreOwner(); }
#endif
        protected override void OnHandleDestroyed(EventArgs e)
        { UnbindRestoreOwner();restorePaintPending=false;if(header!=null){header.ReleaseHandle();header=null;}base.OnHandleDestroyed(e); }
        protected override void WndProc(ref Message m)
        {
            if(PreparationInputLocked && IsPreparationInput(m.Msg))
            {m.Result=IntPtr.Zero;return;}

#if FGS_COMPACT
            if(ImmersiveTimeline)
            {
                // This list is intentionally borderless. Never reserve a native
                // scrollbar non-client strip, even when a row update races a live resize.
                if(m.Msg==0x020A) {ScrollTimelineWheel(ref m);return;} // WM_MOUSEWHEEL
                if(m.Msg==0x0083) {m.Result=IntPtr.Zero;return;} // WM_NCCALCSIZE
                if(m.Msg==0x0085) {HideTimelineScrollbars();m.Result=IntPtr.Zero;return;} // WM_NCPAINT
                if(m.Msg==0x0086) {m.Result=new IntPtr(1);return;} // WM_NCACTIVATE
                // Mask proposed style bits before the native ListView sees them.
                if(m.Msg==0x007C&&unchecked((int)m.WParam.ToInt64())==-16&&m.LParam!=IntPtr.Zero)
                {
                    int next=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4);
                    System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam,4,next&~0x00300000);
                }
            }
#endif
            base.WndProc(ref m);
            PaintTimelineEmptyArea(ref m);
            if(m.Msg==0x0005 || m.Msg==0x007D)AttachHeader(); // size / style changes
#if FGS_COMPACT
            // Native controls may restore scrollbars during live window movement/resize.
            // Reject only the scrollbar style bits before they become visible.
            if(ImmersiveTimeline && m.Msg==0x007C && unchecked((int)m.WParam.ToInt64())==-16 && m.LParam!=IntPtr.Zero)
            {
                int next=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4);
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam,4,next&~0x00300000);
            }
            // Retain normal list navigation, wheel, selection and EnsureVisible.
            if(m.Msg==0x0005||m.Msg==0x0047||m.Msg==0x007d||
                m.Msg==0x1007||m.Msg==0x104d||m.Msg==0x1008||m.Msg==0x1009||
                m.Msg==0x1013||m.Msg==0x1014||m.Msg==0x101e||m.Msg==0x020a||m.Msg==0x0100||
                m.Msg==0x0018||m.Msg==0x031a||m.Msg==0x031e)
                HideTimelineScrollbars();
#endif
        }
        private sealed class HeaderTailWindow : NativeWindow
        {
            private readonly ThemeListView owner;
            internal HeaderTailWindow(ThemeListView list){owner=list;}
            protected override void WndProc(ref Message m)
            {
                if(owner.PreparationInputLocked && IsPreparationInput(m.Msg))
                {m.Result=IntPtr.Zero;return;}
                int message=m.Msg;
                IntPtr position=m.LParam;
                base.WndProc(ref m);
                if(message==0x0203 && !owner.IsDisposed && !owner.Disposing)owner.HeaderDoubleClick(position);
                if(!owner.dark || owner.IsDisposed || owner.Disposing || Handle==IntPtr.Zero ||
                    (message!=0x000F && message!=0x0014))return;
                NativeRect client;
                if(!GetClientRect(Handle,out client))return;
                int right=client.Left;
                int count=SendMessage(Handle,0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32(); // HDM_GETITEMCOUNT
                if(count<0)return;
                for(int i=0;i<count;i++) {
                    NativeRect column=new NativeRect();
                    if(SendRect(Handle,0x1207,new IntPtr(i),ref column)==IntPtr.Zero)return;
                    right=Math.Max(right,column.Right);
                }
                right=Math.Max(client.Left,Math.Min(right,client.Right));
                if(right>=client.Right || client.Bottom<=client.Top)return;
                using(Graphics graphics=Graphics.FromHwnd(Handle))
                using(Brush brush=new SolidBrush(UiTheme.Surface))
                    graphics.FillRectangle(brush,right,client.Top,client.Right-right,client.Bottom-client.Top);
            }
        }
    }
    internal class ThemeComboBox : ComboBox, IThemeSurface
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ComboRect { internal int Left, Top, Right, Bottom; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ComboInfo {
            internal int Size; internal ComboRect Item, Button; internal int State;
            internal IntPtr Combo, Edit, List;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetComboBoxInfo(IntPtr hwnd, ref ComboInfo info);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);
        // Optional, only used by the Grain Table picker. Native popup rows are
        // not child Controls; hit-test the actual list without changing selection.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr window,ref Point point);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window,out ComboRect rect);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        private static extern IntPtr SendListRect(IntPtr window,int message,IntPtr index,ref ComboRect rect);
        private Func<int,string> popupItemHint;
        private Timer popupHintTimer;
        private ThemeToolTip popupHint;
        private int popupHintIndex=-1,popupHintSince;
        private bool popupHintShown;
        internal void SetPopupItemHint(Func<int,string> getText)
        {
            popupItemHint=getText;
            if(popupHintTimer!=null)return;
            popupHint=new ThemeToolTip{ShowAlways=true};
            popupHintTimer=new Timer{Interval=100};
            popupHintTimer.Tick+=delegate{UpdatePopupItemHint();};
        }
        internal int PopupItemAt(Point screenPoint)
        {
            if(!IsHandleCreated||!DroppedDown)return -1;
            var info=new ComboInfo{Size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(ComboInfo))};
            if(!GetComboBoxInfo(Handle,ref info)||info.List==IntPtr.Zero||!IsWindowVisible(info.List))return -1;
            Point p=screenPoint;ComboRect client;
            if(!ScreenToClient(info.List,ref p)||!GetClientRect(info.List,out client)||
                p.X<client.Left||p.X>=client.Right||p.Y<client.Top||p.Y>=client.Bottom)return -1;
            int hit=unchecked((int)SendMessage(info.List,0x01A9,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&0xffff))).ToInt64());
            int index=hit&0xffff;
            if((hit>>16)!=0||index>=Items.Count)return -1;
            var item=new ComboRect();
            if(SendListRect(info.List,0x0198,new IntPtr(index),ref item).ToInt64()==-1||
                p.X<item.Left||p.X>=item.Right||p.Y<item.Top||p.Y>=item.Bottom)return -1;
            return index;
        }
        private void ClearPopupItemHint()
        {
            if(popupHint!=null&&popupHintShown){popupHint.Hide(this);popupHint.SetToolTip(this,null);}
            popupHintIndex=-1;popupHintShown=false;
        }
        private void UpdatePopupItemHint()
        {
            if(!DroppedDown||popupItemHint==null||IsDisposed||Disposing){StopPopupItemHint();return;}
            int index=Control.MouseButtons==MouseButtons.None?PopupItemAt(Cursor.Position):-1;
            if(index!=popupHintIndex){ClearPopupItemHint();popupHintIndex=index;popupHintSince=Environment.TickCount;return;}
            if(index<0||popupHintShown||unchecked(Environment.TickCount-popupHintSince)<500)return;
            string text=popupItemHint(index);
            if(string.IsNullOrEmpty(text))return;
            Point p=PointToClient(Cursor.Position);
            popupHint.SetToolTip(this,text);
            popupHint.Show(text,this,p.X+16,p.Y+22,20000);
            popupHintShown=true;
        }
        private void StopPopupItemHint()
        {
            if(popupHintTimer!=null)popupHintTimer.Stop();
            ClearPopupItemHint();
        }
        private InactiveEditWindow editWindow;
        private bool clearingInactiveSelection;
        private void ClearInactiveSelection()
        {
            if (clearingInactiveSelection || DropDownStyle != ComboBoxStyle.DropDown ||
                ContainsFocus || DroppedDown || !IsHandleCreated || IsDisposed || Disposing) return;
            clearingInactiveSelection = true;
            try {
                if (editWindow != null && editWindow.Handle != IntPtr.Zero) {
                    long range=SendMessage(editWindow.Handle,0x00B0,IntPtr.Zero,IntPtr.Zero).ToInt64(); // EM_GETSEL
                    if((range & 0xffff) != ((range >> 16) & 0xffff))
                        SendMessage(editWindow.Handle, 0x00B1, IntPtr.Zero, IntPtr.Zero); // EM_SETSEL
                }
                else if (SelectionLength != 0) SelectionLength = 0;
            }
            finally { clearingInactiveSelection = false; }
        }
        private sealed class InactiveEditWindow : NativeWindow {
            private readonly ThemeComboBox owner;
            internal InactiveEditWindow(ThemeComboBox owner, IntPtr edit) { this.owner=owner; AssignHandle(edit); }
            protected override void WndProc(ref Message m) {
                int message=m.Msg;
                // The inner EDIT receives EM_SETSEL directly, bypassing ComboBox.WndProc.
                // Collapse before paint and after programmatic native selection updates.
                if(message==0x000F) owner.ClearInactiveSelection();
                base.WndProc(ref m);
                if(message==0x00B1 || message==0x000C || message==0x0008) owner.ClearInactiveSelection();
            }
        }
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            ApplyComboTheme();
            if(DropDownStyle==ComboBoxStyle.DropDown) {
                ComboInfo info=new ComboInfo();info.Size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(ComboInfo));
                if(GetComboBoxInfo(Handle,ref info) && info.Edit!=IntPtr.Zero)editWindow=new InactiveEditWindow(this,info.Edit);
            }
            ClearInactiveSelection();
        }
        private IntPtr disabledBrush;
        private bool pointerOver;
        private bool repairQueued;
        private void QueueResizeRepair()
        {
            if(repairQueued || !DarkTheme || DropDownStyle!=ComboBoxStyle.DropDown ||
                IsDisposed || Disposing || !IsHandleCreated)return;
            repairQueued=true;
            try {
                BeginInvoke((MethodInvoker)delegate {
                    repairQueued=false;
                    if(IsDisposed || Disposing || !IsHandleCreated || !DarkTheme || !Visible)return;
                    Invalidate();Update();
                });
            } catch(InvalidOperationException) { repairQueued=false; }
        }
        protected override void OnHandleDestroyed(EventArgs e) {
            repairQueued=false;
            StopPopupItemHint();
            if(editWindow!=null) {editWindow.ReleaseHandle();editWindow=null;}
            base.OnHandleDestroyed(e);
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window,string appName,string idList);
        internal bool ThemePopupScrollbars {get;set;}
        private void ApplyPopupTheme()
        {
            if(!ThemePopupScrollbars||!IsHandleCreated||IsDisposed||Disposing)return;
            var info=new ComboInfo{Size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(ComboInfo))};
            if(GetComboBoxInfo(Handle,ref info)&&info.List!=IntPtr.Zero)
                try{SetWindowTheme(info.List,DarkTheme?"DarkMode_Explorer":null,null);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        protected override void OnDropDown(EventArgs e){ApplyPopupTheme();base.OnDropDown(e);if(popupHintTimer!=null){ClearPopupItemHint();popupHintTimer.Start();}}
        private void ApplyComboTheme()
        {
            if(!IsHandleCreated || IsDisposed || Disposing)return;
            try { SetWindowTheme(Handle,DarkTheme ? "" : null,DarkTheme ? "" : null); }
            catch(DllNotFoundException) { }
            catch(EntryPointNotFoundException) { }
            ApplyPopupTheme();
        }
        protected override void OnMouseEnter(EventArgs e) { pointerOver=true; base.OnMouseEnter(e); PaintDarkChrome(); }
        protected override void OnMouseLeave(EventArgs e) { pointerOver=false; base.OnMouseLeave(e); PaintDarkChrome(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); PaintDarkChrome(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); ClearInactiveSelection(); PaintDarkChrome(); }
        protected override void OnDropDownClosed(EventArgs e) { StopPopupItemHint();base.OnDropDownClosed(e); PaintDarkChrome(); }
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(int color);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern int SetTextColor(IntPtr dc, int color);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern int SetBkColor(IntPtr dc, int color);
        private static int ColorRef(Color color) { return color.R | (color.G << 8) | (color.B << 16); }
        private bool darkTheme;
        private FlatStyle lightFlatStyle;
        public bool DarkTheme
        {
            get { return darkTheme; }
            set {
                if (darkTheme == value) return;
                if (value) lightFlatStyle = FlatStyle;
                darkTheme = value;
                // Editable combos have a native inner edit rim. Flat mode removes it
                // through WinForms rather than painting over the child edit/caret.
                if (DropDownStyle != ComboBoxStyle.Simple)
                    FlatStyle = value ? FlatStyle.Flat : lightFlatStyle;
                ApplyComboTheme();
                Invalidate();
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){StopPopupItemHint();if(popupHintTimer!=null){popupHintTimer.Dispose();popupHintTimer=null;}if(popupHint!=null){popupHint.Dispose();popupHint=null;}}
            if (disabledBrush != IntPtr.Zero) { DeleteObject(disabledBrush); disabledBrush = IntPtr.Zero; }
            base.Dispose(disposing);
        }
        protected override void WndProc(ref Message m)
        {
            if (DarkTheme && ((ThemePopupScrollbars && m.Msg==0x0134) || !Enabled && (m.Msg == 0x0138 || m.Msg == 0x0133))) {
                if (disabledBrush == IntPtr.Zero) disabledBrush = CreateSolidBrush(ColorRef(UiTheme.Input));
                if (disabledBrush != IntPtr.Zero) {
                    SetTextColor(m.WParam, ColorRef(Enabled?UiTheme.TextColor:UiTheme.Muted));
                    SetBkColor(m.WParam, ColorRef(UiTheme.Input));
                    m.Result = disabledBrush; return;
                }
            }
            int message=m.Msg;
            base.WndProc(ref m);
            // CB_SETEDITSEL / CB_SETCURSEL / WM_SETTEXT may leave a native edit
            // selection after programmatic value updates even without focus.
            if (message == 0x0142 || message == 0x014E || message == 0x000C) ClearInactiveSelection();
            if(message==0x0047 || message==0x0005)QueueResizeRepair();
            // Native frame/background painting can overwrite the editable arrow during resize.
            // Restore only the same established overlay; preserve child edit and native popup.
            if(message==0x000F || message==0x0085 || message==0x0014 || message==0x000A)PaintDarkChrome();
        }
        private void PaintDarkChrome()
        {
            if(!DarkTheme || DropDownStyle==ComboBoxStyle.Simple || IsDisposed || Disposing || !IsHandleCreated)return;
            using (Graphics g = Graphics.FromHwnd(Handle)) {
                int width = SystemInformation.VerticalScrollBarWidth;
                Rectangle arrow = new Rectangle(Math.Max(1,ClientSize.Width-width-1),1,width,Math.Max(0,ClientSize.Height-2));
                // Owner-drawn list combos already paint both states in DrawCombo.
                // A second disabled overlay changed the font and text rectangle.
                if (!Enabled && !(DropDownStyle==ComboBoxStyle.DropDownList&&DrawMode!=DrawMode.Normal)) {
                    Rectangle text = new Rectangle(2,1,Math.Max(0,arrow.Left-3),Math.Max(0,ClientSize.Height-2));
                    using (Brush b = new SolidBrush(UiTheme.Input)) g.FillRectangle(b,text);
                    ThemeDrawing.DrawNativeText(g,Text,Font,text,UiTheme.Muted,UiTheme.Input,TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                using (Brush b = new SolidBrush(UiTheme.Input)) {
                    g.FillRectangle(b,arrow);
                    // Include the native separator immediately to the left of the arrow.
                    g.FillRectangle(b,Math.Max(1,arrow.Left-2),2,2,Math.Max(0,ClientSize.Height-4));
                }
                // The native inner rim may occupy more than one pixel (DPI/theme).
                // Clear the chrome outside rcItem, preserving the owner-drawn text
                // and the editable child's area instead of covering the text again.
                if(ClientSize.Width>3&&ClientSize.Height>3) {
                    var info=new ComboInfo {Size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(ComboInfo))};
                    bool known=GetComboBoxInfo(Handle,ref info);
                    int left=known?info.Item.Left:2,top=known?info.Item.Top:2;
                    int right=known?info.Item.Right:arrow.Left,bottom=known?info.Item.Bottom:ClientSize.Height-2;
                    left=Math.Max(1,Math.Min(ClientSize.Width-1,left));right=Math.Max(left,Math.Min(ClientSize.Width-1,right));
                    top=Math.Max(1,Math.Min(ClientSize.Height-1,top));bottom=Math.Max(top,Math.Min(ClientSize.Height-1,bottom));
                    using(var inner=new SolidBrush(UiTheme.Input)) {
                        g.FillRectangle(inner,1,1,ClientSize.Width-2,top-1);
                        g.FillRectangle(inner,1,bottom,ClientSize.Width-2,ClientSize.Height-1-bottom);
                        g.FillRectangle(inner,1,top,left-1,bottom-top);
                        g.FillRectangle(inner,right,top,ClientSize.Width-1-right,bottom-top);
                    }
                }
                Color edge = !Enabled ? UiTheme.Border : ContainsFocus || DroppedDown ? UiTheme.FieldFocusBorder : pointerOver ? UiTheme.FieldHoverBorder : UiTheme.Border;
                using (Pen p = new Pen(edge)) g.DrawRectangle(p,0,0,Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1));
                int x = arrow.Left+arrow.Width/2, y = arrow.Top+arrow.Height/2;
                using (Pen p = new Pen(Enabled ? UiTheme.TextColor : UiTheme.Muted)) g.DrawLines(p,new Point[]{new Point(x-3,y-1),new Point(x,y+2),new Point(x+3,y-1)});
            }
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal sealed class ThemeProgressBar : ProgressBar, IThemeSurface
    {
        private bool dark;
        private int phase;
        private readonly Timer animation = new Timer();
        public ThemeProgressBar()
        {
            animation.Interval = 80;
            animation.Tick += delegate { if (Style == ProgressBarStyle.Marquee && MarqueeAnimationSpeed > 0) { phase = (phase+7)%140; Invalidate(); } };
        }
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if (dark == value) return;
                dark = value;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, dark);
                UpdateStyles(); animation.Enabled = dark && Visible; Invalidate();
            }
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); animation.Enabled = dark && Visible; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!dark) { base.OnPaint(e); return; }
            using (Brush b = new SolidBrush(UiTheme.Input)) e.Graphics.FillRectangle(b,ClientRectangle);
            Rectangle inside = Rectangle.Inflate(ClientRectangle,-2,-2);
            if (inside.Width > 0 && inside.Height > 0) {
                Rectangle fill = inside;
                if (Style == ProgressBarStyle.Marquee) {
                    int left = inside.Left+(int)(inside.Width*(phase-35)/100.0);
                    fill = Rectangle.Intersect(inside,new Rectangle(left,inside.Top,Math.Max(8,inside.Width/3),inside.Height));
                } else fill.Width = (int)(inside.Width*Math.Max(0,Value-Minimum)/(double)Math.Max(1,Maximum-Minimum));
                if (fill.Width > 0 && fill.Height > 0) using (Brush b = new SolidBrush(UiTheme.Accent)) e.Graphics.FillRectangle(b,fill);
            }
            using (Pen p = new Pen(UiTheme.Border)) e.Graphics.DrawRectangle(p,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));
        }
        protected override void Dispose(bool disposing) { if (disposing) animation.Dispose(); base.Dispose(disposing); }
    }
}

namespace FilmGrainStudioPreview
{
    internal sealed class ThemeNumericUpDown : NumericUpDown, IThemeSurface
    {
        private bool darkTheme, pointerOver, focusWithin;
        private Control arrowButtons;
        private ArrowPaintWindow arrowWindow;
        // Intercept only drawing. Native mouse capture, repeat timer and value changes remain untouched.
        private sealed class ArrowPaintWindow : NativeWindow, IDisposable
        {
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct PaintRect { internal int Left,Top,Right,Bottom; }
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct PaintInfo {
                internal IntPtr DC; internal int Erase; internal PaintRect Rect;
                internal int Restore,IncUpdate;
                internal int R0,R1,R2,R3,R4,R5,R6,R7;
            }
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern IntPtr BeginPaint(IntPtr window,out PaintInfo info);
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool EndPaint(IntPtr window,ref PaintInfo info);
            private readonly ThemeNumericUpDown owner;
            private readonly Control buttons;
            internal ArrowPaintWindow(ThemeNumericUpDown owner,Control buttons)
            {
                this.owner=owner;this.buttons=buttons;
                buttons.HandleCreated+=Created;buttons.HandleDestroyed+=Destroyed;
                if(buttons.IsHandleCreated)AssignHandle(buttons.Handle);
            }
            private void Created(object sender,EventArgs e) {AssignHandle(buttons.Handle);}
            private void Destroyed(object sender,EventArgs e) {ReleaseHandle();}
            protected override void WndProc(ref Message m)
            {
                if(owner.DarkTheme && !owner.IsDisposed && !owner.Disposing) {
                    if(m.Msg==0x0014) {m.Result=new IntPtr(1);return;} // no visible background erase
                    if(m.Msg==0x000F) {
                        PaintInfo info;
                        IntPtr dc=BeginPaint(Handle,out info);
                        if(dc!=IntPtr.Zero) {
                            try {
                                int width=buttons.ClientSize.Width,height=buttons.ClientSize.Height;
                                if(width>0 && height>0) {
                                    using(Bitmap buffer=new Bitmap(width,height)) {
                                        using(Graphics g=Graphics.FromImage(buffer))owner.DrawArrows(g,new Rectangle(0,0,width,height));
                                        using(Graphics target=Graphics.FromHdc(dc))target.DrawImageUnscaled(buffer,0,0);
                                    }
                                }
                            } finally {EndPaint(Handle,ref info);}
                            m.Result=IntPtr.Zero;return;
                        }
                    }
                    if(m.Msg==0x0318 && m.WParam!=IntPtr.Zero) {
                        using(Graphics g=Graphics.FromHdc(m.WParam))owner.DrawArrows(g,buttons.ClientRectangle);
                        m.Result=IntPtr.Zero;return;
                    }
                }
                base.WndProc(ref m);
            }
            public void Dispose()
            {
                buttons.HandleCreated-=Created;buttons.HandleDestroyed-=Destroyed;
                ReleaseHandle();
            }
        }
        public bool DarkTheme {
            get { return darkTheme; }
            set {
                if(darkTheme==value)return;
                darkTheme=value;focusWithin=ContainsFocus;
                Invalidate();
                foreach(Control child in Controls)child.Invalidate();
            }
        }
        private Color BorderColor {
            get { return !Enabled ? UiTheme.Border : focusWithin ? UiTheme.FieldFocusBorder : pointerOver ? UiTheme.FieldHoverBorder : UiTheme.Border; }
        }
        private void DrawOuterBorder(Graphics g)
        {
            // UpDownBase is Opaque: replacing its OnPaint also owns the exposed
            // gap between the native edit and spin buttons (normally one pixel).
            // Exclude child bounds so we never cover edit text, selection or caret.
            using(Region exposed=new Region(ClientRectangle))
            using(Brush background=new SolidBrush(UiTheme.Input)) {
                foreach(Control child in Controls)if(child.Visible)exposed.Exclude(child.Bounds);
                g.FillRegion(background,exposed);
            }
            if(BorderStyle==BorderStyle.None)return;
            int w=ClientSize.Width,h=ClientSize.Height;
            if(w<3 || h<3)return;
            using(Pen inner=new Pen(UiTheme.Input))
                g.DrawRectangle(inner,1,1,w-3,h-3);
            using(Pen edge=new Pen(BorderColor))
                g.DrawRectangle(edge,0,0,w-1,h-1);
        }
        private void RefreshOuterBorder()
        {
            if(!DarkTheme || !IsHandleCreated || IsDisposed || Disposing)return;
            using(Graphics g=Graphics.FromHwnd(Handle))DrawOuterBorder(g);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(!DarkTheme) {base.OnPaint(e);return;}
            // UpDownBase paints its native bright frame in OnPaint; own only this frame.
            DrawOuterBorder(e.Graphics);
        }
        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            e.Control.MouseEnter+=ChildMouseEnter;
            e.Control.MouseLeave+=ChildMouseLeave;
            if (!(e.Control is TextBoxBase)) {
                if(arrowWindow!=null)arrowWindow.Dispose();
                arrowButtons=e.Control;arrowWindow=new ArrowPaintWindow(this,e.Control);
            }
        }
        protected override void OnControlRemoved(ControlEventArgs e)
        {
            e.Control.MouseEnter-=ChildMouseEnter;
            e.Control.MouseLeave-=ChildMouseLeave;
            if(e.Control==arrowButtons) {
                if(arrowWindow!=null)arrowWindow.Dispose();
                arrowWindow=null;arrowButtons=null;
            }
            base.OnControlRemoved(e);
        }
        private void ChildMouseEnter(object sender,EventArgs e) {pointerOver=true;RefreshOuterBorder();}
        private void ChildMouseLeave(object sender,EventArgs e) {UpdatePointer();}
        private void UpdatePointer()
        {
            pointerOver=IsHandleCreated && RectangleToScreen(ClientRectangle).Contains(Cursor.Position);
            RefreshOuterBorder();
        }
        protected override void OnMouseEnter(EventArgs e) {pointerOver=true;base.OnMouseEnter(e);RefreshOuterBorder();}
        protected override void OnMouseLeave(EventArgs e) {base.OnMouseLeave(e);UpdatePointer();}
        protected override void OnEnter(EventArgs e) {focusWithin=true;base.OnEnter(e);RefreshOuterBorder();}
        protected override void OnLeave(EventArgs e) {focusWithin=false;base.OnLeave(e);RefreshOuterBorder();}
        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);RefreshOuterBorder();
            if(DarkTheme)foreach(Control child in Controls)child.Invalidate();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && arrowWindow!=null) {arrowWindow.Dispose();arrowWindow=null;arrowButtons=null;}
            base.Dispose(disposing);
        }
        private void DrawArrows(Graphics graphics,Rectangle bounds)
        {
            int w=bounds.Width,h=bounds.Height;
            using (Brush b = new SolidBrush(UiTheme.Input)) graphics.FillRectangle(b,bounds);
            using (Pen p = new Pen(UiTheme.Border)) {
                graphics.DrawRectangle(p,0,0,Math.Max(0,w-1),Math.Max(0,h-1));
                graphics.DrawLine(p,0,h/2,w,h/2);
            }
            int rows=Math.Min(4,Math.Min(w/2,h/2));
            int upper=(h/2-rows)/2, lower=h/2+(h-h/2-rows)/2;
            using (Brush b = new SolidBrush(Enabled ? UiTheme.TextColor : UiTheme.Muted)) {
                // Identical integer-pixel glyphs, mirrored vertically (1/3/5/7 and 7/5/3/1).
                for(int row=0;row<rows;row++) {
                    int upWidth=1+row*2, downWidth=1+(rows-1-row)*2;
                    graphics.FillRectangle(b,w/2-upWidth/2,upper+row,upWidth,1);
                    graphics.FillRectangle(b,w/2-downWidth/2,lower+row,downWidth,1);
                }
            }
        }
    }
    internal sealed class ThemeTrackBar : TrackBar, IThemeSurface
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; public Rectangle Bounds { get { return Rectangle.FromLTRB(Left,Top,Right,Bottom); } } }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,ref NativeRect rect);
        private bool dark;
        public bool DarkTheme
        {
            get { return dark; }
            set {
                if(dark==value)return;
                dark=value;
                // Let WinForms buffer the whole dark slider instead of overpainting a native white frame.
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,
                    dark && Orientation==Orientation.Horizontal);
                Invalidate();
            }
        }
        // Only opt in for frame selection; ordinary parameter sliders retain native paging.
        internal bool JumpToClick { get; set; }
        private bool railDragging;
        private void SetRailValue(int x)
        {
            NativeRect channel = new NativeRect();
            SendMessage(Handle,0x041A,IntPtr.Zero,ref channel);
            int width=channel.Right-channel.Left;
            if(width<=0)return;
            double fraction=Math.Max(0,Math.Min(1,(x-channel.Left)/(double)width));
            if(RightToLeft==RightToLeft.Yes && RightToLeftLayout)fraction=1-fraction;
            int next=(int)Math.Round(Minimum+(Maximum-(double)Minimum)*fraction);
            if(next!=Value){Value=next;OnScroll(EventArgs.Empty);}
        }
        protected override void WndProc(ref Message m)
        {
            const int mouseMove=0x0200, leftDown=0x0201, leftUp=0x0202, leftDouble=0x0203, captureChanged=0x0215;
            int x=unchecked((short)(m.LParam.ToInt64()&0xffff));
            if(JumpToClick && Enabled && Orientation==Orientation.Horizontal && Minimum<Maximum &&
                (m.Msg==leftDown || m.Msg==leftDouble)) {
                NativeRect thumb=new NativeRect();
                SendMessage(Handle,0x0419,IntPtr.Zero,ref thumb);
                int y=unchecked((short)((m.LParam.ToInt64()>>16)&0xffff));
                // The native thumb keeps its normal drag offset and keyboard behavior.
                if(!thumb.Bounds.Contains(x,y)) {
                    Focus();railDragging=true;Capture=true;SetRailValue(x);m.Result=IntPtr.Zero;return;
                }
            }
            if(railDragging) {
                if(m.Msg==mouseMove) {
                    if(Capture && (m.WParam.ToInt64()&1)!=0)SetRailValue(x);
                    m.Result=IntPtr.Zero;return;
                }
                if(m.Msg==leftUp) {
                    if(Capture)SetRailValue(x);
                    railDragging=false;Capture=false;m.Result=IntPtr.Zero;return;
                }
                if(m.Msg==captureChanged)railDragging=false;
            }
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(!dark || Orientation!=Orientation.Horizontal) { base.OnPaint(e); return; }
            NativeRect channel = new NativeRect(), thumb = new NativeRect();
            SendMessage(Handle,0x041A,IntPtr.Zero,ref channel);
            SendMessage(Handle,0x0419,IntPtr.Zero,ref thumb);
            Rectangle track = channel.Bounds, handle = thumb.Bounds;
            if (track.Width <= 0 || handle.Width <= 0) return;
            Graphics g=e.Graphics;
            {
                using (Brush b = new SolidBrush(BackColor)) g.FillRectangle(b,ClientRectangle);
                int y = handle.Top+handle.Height/2;
                using (Pen p = new Pen(UiTheme.Border,3)) g.DrawLine(p,track.Left,y,track.Right,y);
                if (Enabled) using (Pen p = new Pen(UiTheme.Accent,3)) g.DrawLine(p,track.Left,y,handle.Left+handle.Width/2,y);
                using (Brush b = new SolidBrush(Enabled ? UiTheme.TextColor : UiTheme.Muted)) g.FillRectangle(b,handle);
                if (TickStyle != TickStyle.None) {
                    int intervals = Math.Max(1,(Maximum-Minimum)/Math.Max(1,TickFrequency));
                    intervals = Math.Min(intervals,100);
                    using (Pen p = new Pen(UiTheme.Border)) for (int i=0;i<=intervals;i++) {
                        int x = handle.Width/2+(ClientSize.Width-handle.Width)*i/intervals;
                        if (TickStyle == TickStyle.BottomRight || TickStyle == TickStyle.Both) g.DrawLine(p,x,Math.Min(Height-4,handle.Bottom+2),x,Math.Min(Height-2,handle.Bottom+4));
                        if (TickStyle == TickStyle.TopLeft || TickStyle == TickStyle.Both) g.DrawLine(p,x,Math.Max(1,handle.Top-4),x,Math.Max(3,handle.Top-2));
                    }
                }
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1),UiTheme.Muted,BackColor);
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(!dark) { base.OnPaintBackground(e); return; }
            using(Brush brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,ClientRectangle);
        }
        protected override void OnValueChanged(EventArgs e) { base.OnValueChanged(e); if(dark)Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if(dark)Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if(dark)Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if(dark)Invalidate(); }

    }
}

namespace FilmGrainStudioPreview
{
    // Editable presets retain the previous numeric ranges, including non-preset values.
    internal sealed class ThemeIntegerCombo : ThemeComboBox
    {
        private readonly int minimum,maximum;
        private readonly bool percent;
        private int committed;
        public event EventHandler ValueChanged;
        internal ThemeIntegerCombo(int min,int max,int initial,int[] presets,bool showPercent)
        {
            minimum=min;maximum=max;percent=showPercent;
            DropDownStyle=ComboBoxStyle.DropDown;
            foreach(int value in presets)Items.Add(FormatValue(value));
            Value=initial;
        }
        private string FormatValue(int value) { return value.ToString(System.Globalization.CultureInfo.InvariantCulture)+(percent ? "%" : ""); }
        internal bool TryGetValue(out int value)
        {
            string text=(Text ?? "").Trim();
            if(percent && (text.EndsWith("%") || text.EndsWith("％")))text=text.Substring(0,text.Length-1).Trim();
            return int.TryParse(text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out value) && value>=minimum && value<=maximum;
        }
        public decimal Value {
            get { int value; if(!TryGetValue(out value))throw new FormatException("Invalid numeric input"); return value; }
            set { if(value!=decimal.Truncate(value) || value<minimum || value>maximum)throw new ArgumentOutOfRangeException("value");Text=FormatValue((int)value); }
        }
        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            int value;
            if(TryGetValue(out value) && value!=committed) {committed=value; EventHandler handler=ValueChanged;if(handler!=null)handler(this,EventArgs.Empty);}
        }
        internal bool ValidateInput()
        {
            int value;
            if(TryGetValue(out value))return true;
            FgsMessageBox.Show(FindForm(),"请输入整数 / Enter an integer: "+minimum+"–"+maximum,"FilmGrain Studio",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            Text=FormatValue(committed);return false;
        }
        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            if(!Enabled)return;
            int value;
            if(ValidateInput() && TryGetValue(out value))Text=FormatValue(value);
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal static class FilenameEllipsisCore
    {
        // Keep ~40% of retained text elements at the front, ~60% at the end.
        // Measure with the same GDI+ paint surface/font; never acquire a paint HDC.
        internal static string Fit(string text,int width,Func<string,float> measure)
        {
            if(string.IsNullOrEmpty(text) || width<=0)return "";
            if(measure(text)<=width)return text;
            const string dots="...";if(measure(dots)>width)return "";
            int[] starts=System.Globalization.StringInfo.ParseCombiningCharacters(text);
            string best=dots;int low=1,high=starts.Length-1;
            while(low<=high) {
                int keep=low+(high-low)/2;
                int head=keep<2?0:Math.Max(1,keep*2/5),tail=keep-head;
                string candidate=text.Substring(0,head==0?0:starts[head])+dots+text.Substring(starts[starts.Length-tail]);
                if(measure(candidate)<=width){best=candidate;low=keep+1;}else high=keep-1;
            }
            return best;
        }
    }
}

namespace FilmGrainStudioPreview
{
    // Application prompts only. File/folder pickers remain native Windows dialogs.
    internal static class FgsMessageBox
    {
        internal static string LanguageCode=System.Globalization.CultureInfo.CurrentUICulture.Name;
        internal static DialogResult[] Results(MessageBoxButtons buttons)
        {
            switch(buttons) {
                case MessageBoxButtons.OKCancel:return new[]{DialogResult.OK,DialogResult.Cancel};
                case MessageBoxButtons.YesNo:return new[]{DialogResult.Yes,DialogResult.No};
                case MessageBoxButtons.YesNoCancel:return new[]{DialogResult.Yes,DialogResult.No,DialogResult.Cancel};
                case MessageBoxButtons.RetryCancel:return new[]{DialogResult.Retry,DialogResult.Cancel};
                case MessageBoxButtons.AbortRetryIgnore:return new[]{DialogResult.Abort,DialogResult.Retry,DialogResult.Ignore};
                default:return new[]{DialogResult.OK};
            }
        }
        internal static DialogResult CloseResult(MessageBoxButtons buttons)
        {
            if(buttons==MessageBoxButtons.OK)return DialogResult.OK;
            if(buttons==MessageBoxButtons.OKCancel||buttons==MessageBoxButtons.YesNoCancel||buttons==MessageBoxButtons.RetryCancel)return DialogResult.Cancel;
            return DialogResult.None;
        }
        internal static int DefaultIndex(MessageBoxDefaultButton button,int count)
        {return Math.Max(0,Math.Min(count-1,(int)button/256));}
        internal static string ButtonText(DialogResult result,bool chinese)
        {
            switch(result){
                case DialogResult.OK:return chinese?"确定(&O)":"&OK";
                case DialogResult.Cancel:return chinese?"取消(&C)":"&Cancel";
                case DialogResult.Yes:return chinese?"是(&Y)":"&Yes";
                case DialogResult.No:return chinese?"否(&N)":"&No";
                case DialogResult.Retry:return chinese?"重试(&R)":"&Retry";
                case DialogResult.Abort:return chinese?"中止(&A)":"&Abort";
                default:return chinese?"忽略(&I)":"&Ignore";
            }
        }
        internal static DialogResult Show(string text){return Show(null,text,"Film Grain Studio",MessageBoxButtons.OK,MessageBoxIcon.None,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(string text,string caption){return Show(null,text,caption,MessageBoxButtons.OK,MessageBoxIcon.None,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(string text,string caption,MessageBoxButtons buttons){return Show(null,text,caption,buttons,MessageBoxIcon.None,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(string text,string caption,MessageBoxButtons buttons,MessageBoxIcon icon){return Show(null,text,caption,buttons,icon,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(string text,string caption,MessageBoxButtons buttons,MessageBoxIcon icon,MessageBoxDefaultButton defaultButton){return Show(null,text,caption,buttons,icon,defaultButton);}
        internal static DialogResult Show(IWin32Window owner,string text){return Show(owner,text,"Film Grain Studio",MessageBoxButtons.OK,MessageBoxIcon.None,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(IWin32Window owner,string text,string caption){return Show(owner,text,caption,MessageBoxButtons.OK,MessageBoxIcon.None,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(IWin32Window owner,string text,string caption,MessageBoxButtons buttons){return Show(owner,text,caption,buttons,MessageBoxIcon.None,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(IWin32Window owner,string text,string caption,MessageBoxButtons buttons,MessageBoxIcon icon){return Show(owner,text,caption,buttons,icon,MessageBoxDefaultButton.Button1);}
        internal static DialogResult Show(IWin32Window owner,string text,string caption,MessageBoxButtons buttons,MessageBoxIcon icon,MessageBoxDefaultButton defaultButton, string confirmText = null)
        {
            Control control=owner as Control;
            if(control==null && owner!=null)control=Control.FromHandle(owner.Handle);
            if(control==null)control=Form.ActiveForm;
            if(control==null && Application.OpenForms.Count>0)control=Application.OpenForms[0];
            if(control!=null && !control.IsDisposed && control.IsHandleCreated && control.InvokeRequired)
                return (DialogResult)control.Invoke(new Func<DialogResult>(delegate{return Show(control,text,caption,buttons,icon,defaultButton,confirmText);}));
            if(control!=null && (control.IsDisposed||control.Disposing)){control=null;owner=null;}
            IWin32Window modalOwner=control??owner;
            using(var dialog=Create(text,caption,buttons,icon,defaultButton,modalOwner,confirmText)) {
                UiWindowIcon.Apply(dialog,AppDomain.CurrentDomain.BaseDirectory);
                Control body=null;
                foreach(Control child in dialog.Controls)
                    if(child is TextBoxBase){body=child;break;}
                // Registered prompts follow live SYSTEM changes, including nested dialogs.
                if(MainForm.AttachOwnedTheme(dialog,modalOwner,body))
                    return modalOwner==null?dialog.ShowDialog():dialog.ShowDialog(modalOwner);
                using(var theme=new UiTheme()) {
                    if(body!=null)theme.EnableNativeScrollbars(body);
                    theme.Apply(dialog,MainForm.ResolvePopupDark(modalOwner));
                    return modalOwner==null?dialog.ShowDialog():dialog.ShowDialog(modalOwner);
                }
            }
        }
        internal static Form Create(string text,string caption,MessageBoxButtons buttons,MessageBoxIcon icon,MessageBoxDefaultButton defaultButton,IWin32Window owner, string confirmText = null)
        {
            var dialog=new PromptForm(text??"",caption??"Film Grain Studio",MainForm.ResolvePopupDark(owner));
            dialog.Text=caption??"Film Grain Studio";
            dialog.FormBorderStyle=FormBorderStyle.FixedDialog;dialog.MaximizeBox=false;dialog.MinimizeBox=false;
            dialog.ShowInTaskbar=false;dialog.StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent;
            dialog.AutoScaleMode=AutoScaleMode.None;dialog.Font=SystemFonts.MessageBoxFont;dialog.KeyPreview=true;
            Rectangle area=owner==null?Screen.PrimaryScreen.WorkingArea:Screen.FromHandle(owner.Handle).WorkingArea;
            float scale=1;using(Graphics graphics=dialog.CreateGraphics())scale=Math.Max(1,graphics.DpiX/96f);
            int pad=(int)(20*scale),buttonWidth=(int)(94*scale),buttonHeight=(int)(32*scale),gap=(int)(10*scale);
            int iconSize=icon==MessageBoxIcon.None?0:(int)(36*scale);
            var results=Results(buttons);
            int width=Math.Min((int)(400*scale),area.Width-pad*2);
            int textWidth=Math.Max(80,width-pad*2-(iconSize>0?iconSize+pad:0));
            Size measured=TextRenderer.MeasureText(text??"",dialog.Font,new Size(textWidth,int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding|TextFormatFlags.TextBoxControl);
            int bodyHeight=Math.Max(Math.Max(iconSize,dialog.Font.Height*2),Math.Min(measured.Height+dialog.Font.Height,Math.Max(60,area.Height-(int)(160*scale))));
            dialog.ClientSize=new Size(width,bodyHeight+pad*3+buttonHeight);
            if(iconSize>0) {
                Icon glyph=icon==MessageBoxIcon.Error?SystemIcons.Error:icon==MessageBoxIcon.Warning?SystemIcons.Warning:icon==MessageBoxIcon.Question?SystemIcons.Question:SystemIcons.Information;
                var picture=new PictureBox {Location=new Point(pad,pad),Size=new Size(iconSize,iconSize),SizeMode=PictureBoxSizeMode.Zoom,Image=glyph.ToBitmap(),TabStop=false};
                dialog.Controls.Add(picture);dialog.Disposed+=delegate{if(picture.Image!=null)picture.Image.Dispose();};
            }
            var message=new ThemeTextBox {Text=text??"",Multiline=true,ReadOnly=true,WordWrap=true,BackColor=SystemColors.Control,ForeColor=SystemColors.ControlText,Tag="FgsPromptBody",ScrollBars=measured.Height>bodyHeight?ScrollBars.Vertical:ScrollBars.None,
                BorderStyle=BorderStyle.None,Location=new Point(pad+(iconSize>0?iconSize+pad:0),pad),Size=new Size(textWidth,bodyHeight),TabIndex=results.Length};
            dialog.Controls.Add(message);
            var actions=new ThemeButton[results.Length];bool chinese=(LanguageCode??"").StartsWith("zh",StringComparison.OrdinalIgnoreCase);
            int left=(width-results.Length*buttonWidth-(results.Length-1)*gap)/2;
            for(int i=0;i<results.Length;i++) {
                var result=results[i];var button=new ThemeButton {Text=result==DialogResult.OK && confirmText!=null ? confirmText : ButtonText(result,chinese),DialogResult=result,
                    Location=new Point(left+i*(buttonWidth+gap),bodyHeight+pad*2),Size=new Size(buttonWidth,buttonHeight),TabIndex=i};
                actions[i]=button;dialog.Controls.Add(button);
                if(result==DialogResult.Cancel)dialog.CancelButton=button;
            }
            DialogResult close=CloseResult(buttons);dialog.ControlBox=close!=DialogResult.None;
            if(buttons==MessageBoxButtons.OK)dialog.CancelButton=actions[0];
            int selected=DefaultIndex(defaultButton,actions.Length);dialog.AcceptButton=actions[selected];
            dialog.Shown+=delegate{actions[selected].Select();};
            dialog.FormClosing+=delegate(object sender,FormClosingEventArgs e){if(Array.IndexOf(results,dialog.DialogResult)<0){if(close==DialogResult.None)e.Cancel=true;else dialog.DialogResult=close;}};
            return dialog;
        }
        private sealed class PromptForm : SettingsDialogForm, IThemeSurface
        {
            readonly string message,caption;
            private bool darkTheme;
            public bool DarkTheme
            {
                get{return darkTheme;}
                set{if(darkTheme==value)return;darkTheme=value;if(IsHandleCreated)ApplyCaptionTheme();}
            }
            [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
            private static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
            internal PromptForm(string text,string title,bool dark){message=text;caption=title;darkTheme=dark;}
            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                ApplyCaptionTheme();
            }
            private void ApplyCaptionTheme()
            {
                try {
                    int dark=darkTheme?1:0;if(DwmSetWindowAttribute(Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(Handle,19,ref dark,4);
                    // DWMWA_COLOR_DEFAULT restores the native light caption and text.
                    int surface=darkTheme?(UiTheme.Surface.R|(UiTheme.Surface.G<<8)|(UiTheme.Surface.B<<16)):-1;
                    int text=darkTheme?(UiTheme.TextColor.R|(UiTheme.TextColor.G<<8)|(UiTheme.TextColor.B<<16)):-1;
                    DwmSetWindowAttribute(Handle,35,ref surface,4);DwmSetWindowAttribute(Handle,36,ref text,4);
                }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            }
            protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
            {
                if(keyData==(Keys.Control|Keys.C)){
                    try{Clipboard.SetText(caption+Environment.NewLine+Environment.NewLine+message);}catch(System.Runtime.InteropServices.ExternalException){}
                    return true;
                }
                return base.ProcessCmdKey(ref msg,keyData);
            }
        }
    }
}
