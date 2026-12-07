using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

sealed partial class Studio : Form {
    static readonly Color Navy=Color.FromArgb(9,14,25), Card=Color.FromArgb(19,29,47),
        Blue=Color.FromArgb(69,133,255), Ink=Color.FromArgb(232,241,255), Muted=Color.FromArgb(160,180,210);
    static readonly PrivateFontCollection Fonts=new();
    readonly Panel stage=new VideoSurface(){Dock=DockStyle.Fill};
    readonly FlowLayoutPanel toolbar=Row(), footer=Row();
    readonly Panel sidebar=new(){Dock=DockStyle.Left,Width=310,BackColor=Card,AutoScroll=true};
    readonly Label deviceCard=TextLabel("");
    readonly FlowLayoutPanel compactBar=Row();
    readonly Button controlsToggle;
    bool controlsOpen, sizing;
    string lastVideoShape="";
    readonly Label status=TextLabel("در حال بررسی USB…"), stats=TextLabel(""), empty=TextLabel("گوشی را با کابل داده وصل کنید و اشکال‌زدایی USB را فعال کنید.");
    readonly ComboBox phones=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=190,RightToLeft=RightToLeft.Yes};
    readonly ToolTip details=new();
    readonly CancellationTokenSource life=new();
    readonly System.Windows.Forms.Timer pulse=new(){Interval=350};
    readonly Button connect,record,snapshot,rotate,pin;
    int orientation;
    readonly Stopwatch elapsed=new();
    PcAudio pcAudio;
    MirrorInput mirrorInput;
    Profile profile=Storage.Load();
    Session session;
    Phone active;
    string wanted;
    bool busy, polling, closing, closed, full;
    long nextScan;
    Rectangle oldBounds;
    FormWindowState oldState;

    [STAThread] static void Main() {
        using var instance=new Mutex(true,"Local\\KILLER.USBMirror.v3",out var first);
        if(!first) return;
        ApplicationConfiguration.Initialize();
        var font=Storage.PathFor("assets/Vazirmatn.ttf");
        if(File.Exists(font)) try { Fonts.AddFontFile(font); } catch(ArgumentException) {}
        using var startup=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.CenterScreen,
            BackColor=Navy,ForeColor=Ink,Size=new Size(360,420),ShowInTaskbar=false};
        using var art=Image.FromFile(Storage.PathFor("assets/brand.png"));
        startup.Controls.Add(new Label{Dock=DockStyle.Bottom,Height=92,TextAlign=ContentAlignment.MiddleCenter,
            Text="USB Mirror   ·   3.8.1\nA KILLER Production\nDesigned & Developed by KILLER"});
        startup.Controls.Add(new PictureBox{Dock=DockStyle.Fill,Image=art,SizeMode=PictureBoxSizeMode.Zoom});
        using var timer=new System.Windows.Forms.Timer{Interval=30};
        var clock=Stopwatch.StartNew();
        startup.Opacity=0;
        timer.Tick+=(_,_)=>{
            startup.Opacity=Math.Min(1,clock.Elapsed.TotalMilliseconds/180);
            if(clock.ElapsedMilliseconds>=600){timer.Stop();startup.Close();}
        };
        timer.Start();
        startup.ShowDialog();
        Application.Run(new Studio());
    }
    static FlowLayoutPanel Row()=>new(){Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
        FlowDirection=FlowDirection.RightToLeft,WrapContents=true,Padding=new Padding(10,5,10,5),BackColor=Card};
    static FlowLayoutPanel Side(DockStyle dock,int width)=>new(){Dock=dock,Width=width,AutoScroll=true,
        FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(8,12,8,8),BackColor=Card};
    static Label TextLabel(string text)=>new(){Text=text,AutoSize=true,ForeColor=Muted,Margin=new Padding(9,13,9,6),RightToLeft=RightToLeft.Yes};
    static Button Action(string text,Action click,bool primary=false,string glyph=null) {
        var b=new StudioButton(primary);
        if(glyph!=null) {
            b.Image=Artwork.ToolbarIcon(glyph);
            b.TextImageRelation=TextImageRelation.ImageBeforeText;
        }
        b.Text=text;
        b.Click+=(_,_)=>click();
        return b;
    }
    Studio() {
        Text="USB Mirror 3.8.1   |   KILLER";
        Icon=new Icon(Storage.PathFor("assets/brand.ico"));
        Font=new Font(Fonts.Families.FirstOrDefault()??new FontFamily("Segoe UI"),11);
        BackColor=Navy; ForeColor=Ink; MinimumSize=new Size(168,240);
        Size=new Size(312,690); StartPosition=FormStartPosition.CenterScreen; TopMost=profile.Top; KeyPreview=true;




        phones.BackColor=Navy; phones.ForeColor=Ink; phones.Margin=new Padding(5,10,5,0); phones.AccessibleName="انتخاب دستگاه";

        connect=Action("شروع نمایش",()=>_ = Toggle(),true);
        snapshot=Action("عکس PNG",()=>_ = CaptureImage(),glyph:"photo");
        record=Action("ضبط MP4",()=>_ = ToggleRecording(),glyph:"record");
        rotate=Action("چرخش",()=>_ = RotatePreview(),glyph:"rotate");
        pin=Action(profile.Top?"سنجاق فعال":"سنجاق",TogglePin,glyph:"pin");
        toolbar.Controls.AddRange([connect,snapshot,record,Action("تمام‌صفحه",Fullscreen,glyph:"full"),rotate,
            Action("کیفیت",()=>Preferences("کیفیت تصویر"),glyph:"settings"),
            Action("صدا",AudioPanel,glyph:"sound"),pin,
            Action("تنظیمات",()=>Preferences(),glyph:"settings"),Action("رسانه‌ها",Gallery,glyph:"gallery"),Action("دربارهٔ برنامه",About)]);
        phones.SelectedIndexChanged+=(_,_)=>DeviceStatus();
        footer.Dock=DockStyle.Bottom;
        footer.Controls.AddRange([status,stats,Action("خروج از تمام‌صفحه",Fullscreen)]); footer.Controls[2].Visible=false;
        empty.AutoSize=false; empty.Dock=DockStyle.Fill; empty.Height=88; empty.TextAlign=ContentAlignment.MiddleCenter;

        var welcome=new Panel{Dock=DockStyle.Fill,Padding=new Padding(48,42,48,22)};

        welcome.Controls.Add(empty);
        stage.Controls.Add(welcome);
        stage.Tag=welcome;

        controlsToggle=Action("کنترل‌ها",ToggleControls,glyph:"settings");
        compactBar.Controls.Add(controlsToggle);
        compactBar.Padding=new Padding(3,0,3,0);
        BuildControls();

        Controls.Add(stage); Controls.Add(sidebar);
        Controls.Add(footer); Controls.Add(compactBar);
        ResizeEnd+=(_,_)=>FitPhoneWindow();
        ApplyLayout();
        stage.Resize+=(_,_)=>FitVideo();
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.F11 || (full&&e.KeyCode==Keys.Escape)) Fullscreen();};
        FormClosing+=async (_,e)=>{
            if(closed) return;
            e.Cancel=true;
            if(closing) return;
            closing=true; life.Cancel(); pulse.Stop(); mirrorInput?.Dispose();
            while(busy) await Task.Delay(50);
            await End();
            if(closeTransfer!=null) await closeTransfer();
            if(pcAudio!=null) await pcAudio.DisposeAsync();
            closed=true; Close();
        };
        Shown+=(_,_)=>{mirrorInput=new MirrorInput(this,()=>session?.Window??IntPtr.Zero);pulse.Start(); _=RefreshPhones();};
        pulse.Tick+=(_,_)=>Tick();
        UpdateButtons();
    }
    protected override void WndProc(ref Message message) {
        base.WndProc(ref message);
        if(message.Msg==0x210&&(message.WParam.ToInt64()&0xffff)==0x201&&mirrorInput!=null&&!closing)
            BeginInvoke((Action)mirrorInput.FocusFromPointer);
    }

    int DisplayScale => full||!controlsOpen?100:profile.Scale;

    void ToggleControls() {
        controlsOpen=!controlsOpen;
        controlsToggle.Text=controlsOpen?"جمع کردن کنترل‌ها":"کنترل‌ها";
        ApplyLayout();
        FitPhoneWindow();
    }

    void ApplyLayout() {
        SuspendLayout();
        bool expanded=controlsOpen&&!full;
        sidebar.Visible=expanded;
        compactBar.Visible=!full;
        footer.Visible=full;
        footer.Controls[0].Visible=full;
        ResumeLayout(true);
        FitVideo();
    }

    double VideoRatio() {
        var parts=session?.Resolution.Split('x');
        if(parts?.Length==2&&int.TryParse(parts[0],out int width)&&int.TryParse(parts[1],out int height)&&height>0) {
            return orientation%180==0?(double)width/height:(double)height/width;
        }
        return orientation%180==0?9d/19.5:19.5/9d;
    }

    void FitPhoneWindow() {
        if(sizing||full||WindowState!=FormWindowState.Normal) return;
        sizing=true;
        try {
            var area=Screen.FromControl(this).WorkingArea;
            int borderW=Width-ClientSize.Width, borderH=Height-ClientSize.Height;
            var ratio=VideoRatio();
            int preferredHeight=Math.Max(240,Math.Min(ClientSize.Height,area.Height-borderH));
            int bar=compactBar.Height;
            int videoH=Math.Max(1,preferredHeight-bar);
            int controlsWidth=controlsOpen?sidebar.Width:0;
            int maxVideoWidth=Math.Max(1,area.Width-borderW-controlsWidth);
            if(videoH*ratio>maxVideoWidth) videoH=Math.Max(1,(int)(maxVideoWidth/ratio));
            ClientSize=new Size(controlsWidth+Math.Max(1,(int)Math.Round(videoH*ratio)),videoH+bar);
            Left=Math.Max(area.Left,Math.Min(Left,area.Right-Width));
            Top=Math.Max(area.Top,Math.Min(Top,area.Bottom-Height));
        } finally { sizing=false; }
    }

    void FitVideo() {
        if(session==null||stage.Width<1||stage.Height<1) return;
        var ratio=VideoRatio();
        int height=Math.Max(1,(int)Math.Min(stage.Height,stage.Width/ratio)*DisplayScale/100);
        int width=Math.Clamp((int)Math.Round(height*ratio),1,stage.Width);
        int x=controlsOpen&&!full?stage.Width-width:(stage.Width-width)/2;
        session.Place(new Rectangle(x,(stage.Height-height)/2,width,height));
    }

    void BuildControls() {
        var picker=Row();
        picker.Controls.Add(phones);
        var heading=TextLabel("دستگاه USB");
        heading.Dock=DockStyle.Top;
        deviceCard.Dock=DockStyle.Top;
        deviceCard.MaximumSize=new Size(280,0);
        status.Dock=DockStyle.Top;
        stats.Dock=DockStyle.Top;
        footer.Controls.Remove(status);
        footer.Controls.Remove(stats);
        sidebar.Controls.Add(stats);
        sidebar.Controls.Add(status);
        sidebar.Controls.Add(deviceCard);
        var sections=Row();
        sections.BackColor=Color.FromArgb(11,20,35);
        sections.Padding=new Padding(8,7,8,7);
        var quick=Row();
        quick.BackColor=sections.BackColor;
        quick.Controls.AddRange([Action("فایل‌منیجر",TransferPanel,glyph:"gallery"),Action("صدا",AudioPanel,glyph:"sound"),
            Action("کیبورد فارسی",()=>_ = Keyboard(),glyph:"settings"),Action("پورت‌های فعال",()=>PortsPanel())]);
        var phoneTab=Action("گوشی",()=>{toolbar.Visible=true;quick.Visible=false;},true);
        var toolsTab=Action("ویندوز",()=>{toolbar.Visible=false;quick.Visible=true;});
        sections.Controls.AddRange([phoneTab,toolsTab]);
        quick.Visible=false;
        sidebar.Controls.Add(toolbar);
        sidebar.Controls.Add(quick);
        sidebar.Controls.Add(sections);
        sidebar.Controls.Add(picker);
        sidebar.Controls.Add(heading);
        toolbar.Padding=new Padding(8);
        UpdateInspector();
    }

    void UpdateInspector() {
        var phone=active??phones.SelectedItem as Phone;
        string size=session?.Resolution??"";
        deviceCard.Text=phone==null?"دستگاهی شناسایی نشده":
            "ADB · "+(phone.State=="device"?"آماده":phone.State=="unauthorized"?"نیاز به تأیید":"آفلاین")+
            (size.Length>0?"   |   "+size:"");
        details.SetToolTip(deviceCard,phone?.Id??"");
    }

    void DeviceStatus() {
        if(session!=null || busy) return;
        var phone=phones.SelectedItem as Phone;
        status.Text=phone==null?"USB · دستگاهی پیدا نشد":phone.ToString()+" · USB";
        status.AccessibleDescription=phone?.Id; details.SetToolTip(status,phone?.Id??"");
        SetConnectionHint(phone);
        UpdateButtons();
    }
    void SetConnectionHint(Phone phone) {
        empty.Text=phone?.State=="unauthorized"?"قفل گوشی را باز کنید و پیام Allow USB debugging را تأیید کنید.":
            phone?.State=="device"?"گوشی آماده است. «شروع نمایش» را بزنید.":
            "گوشی را با کابل داده وصل کنید و اشکال‌زدایی USB را فعال کنید.";
    }
    async Task RefreshPhones() {
        if(polling||closing) return;
        polling=true;
        try {
            var found=await Adb.Devices(life.Token);
            if(closing) return;
            if(!busy && pcAudio!=null && !found.Any(phone=>phone.Id==pcAudio.DeviceId&&phone.State=="device")) {
                var old=pcAudio;
                pcAudio=null;
                await old.DisposeAsync();
                if(closing) return;
            }
            var existing=phones.Items.Cast<Phone>().ToArray();
            if(!found.SequenceEqual(existing)) {
                var selected=(phones.SelectedItem as Phone)?.Id;
                phones.BeginUpdate();
                phones.Items.Clear();
                phones.Items.AddRange(found);
                var index=Array.FindIndex(found,p=>p.Id==(wanted??selected));
                if(found.Length>0) phones.SelectedIndex=index>=0?index:0;
                phones.EndUpdate();
                DeviceStatus();
            } else if(session==null&&!busy&&status.Text=="در حال بررسی USB…") DeviceStatus();
            if(!busy&&session==null&&profile.Reconnect&&wanted!=null) {
                var phone=found.FirstOrDefault(p=>p.Id==wanted&&p.State=="device");
                if(phone!=null) { wanted=null; await Change(phone,null); }
            }
        } catch(Exception e) {
            if(!closing&&session==null&&!busy) status.Text="خطای بررسی ADB · اتصال و درایور USB را بررسی کنید.";
            if(!closing) Storage.Log("ADB discovery: "+e.GetType().Name);
        } finally {polling=false; nextScan=Environment.TickCount64+2200;}
    }
    async void Tick() {
        if(closing) return;
        if(Environment.TickCount64>=nextScan) _=RefreshPhones();
        if(session!=null&&!busy&&session.Exited) {
            var phone=active;
            var error=session.Error;
            busy=true;
            await End();
            wanted=profile.Reconnect?phone?.Id:null;
            busy=false;
            status.Text="نشست پایان یافت · اتصال USB را بررسی کنید.";
            if(error.Length>0) Storage.Log(error);
            UpdateButtons();
        }
        string shape=session?.Resolution??"";
        if(shape!=lastVideoShape) {lastVideoShape=shape; FitPhoneWindow();}
        UpdateInspector();
        stats.Text=(session?.Fps is {Length:>0} fps?fps+" FPS   ·   ":"")+
            (session?.Recording!=null?"● ضبط "+elapsed.Elapsed.ToString(@"hh\:mm\:ss"):"");
    }
    void UpdateButtons() {
        connect.Enabled=!busy;
        connect.Text=session==null?"شروع نمایش":"توقف نمایش";
        snapshot.Enabled=!busy&&session!=null;
        record.Enabled=!busy&&session!=null;
        rotate.Enabled=!busy&&session!=null&&session.Recording==null;
        record.Text=session?.Recording==null?"ضبط MP4":"توقف ضبط";
        phones.Enabled=!busy&&session==null;
    }
    async Task Toggle() {
        if(busy) return;
        wanted=null;
        if(session!=null) {
            busy=true; UpdateButtons(); await End(); busy=false; DeviceStatus();
        } else if(phones.SelectedItem is Phone {State:"device"} phone) await Change(phone,null);
        else { nextScan=0; await RefreshPhones(); DeviceStatus(); }
    }
    async Task Change(Phone phone,string path) {
        if(busy||closing) return;
        busy=true; UpdateButtons();
        try {
            status.Text=session==null?"در حال شروع نمایش…":"در حال راه‌اندازی مجدد نشست…";
            await End();
            if(closing) return;
            active=phone;
            session=new Session(phone,profile,path,orientation);
            await session.Attach(stage,life.Token);
            ((Control)stage.Tag).Visible=false;
            FitPhoneWindow();
            FitVideo();
            if(path!=null) elapsed.Restart();
            status.Text=phone.Model+" · USB   |   "+AudioName(profile.Audio);
            status.AccessibleDescription=phone.Id; details.SetToolTip(status,phone.Id);
            Storage.Log(path==null?"Mirroring started":"Recording started");
        } catch(Exception e) {
            await End();
            if(!closing) { status.Text="شروع نمایش ناموفق بود. جزئیات در گزارش رویدادهاست."; empty.Text=e.Message.Replace(phone.Id,"[USB]"); Storage.Log(empty.Text); }
        } finally {busy=false; UpdateButtons();}
    }
    async Task End() {
        mirrorInput?.Release();
        var current=session;
        if(current==null) return;
        session=null;
        try {
            await current.Stop();
            if(current.Recording!=null) {
                bool finalized=Recording.Finish(current.Recording);
                Storage.Log(finalized?"MP4 container finalized":"Recording incomplete; partial retained");
                if(!finalized&&!closing) MessageBox.Show(this,"ضبط کامل نشد. فایل موقت در مسیر انتخابی باقی ماند.","وضعیت ضبط");
            }
        } catch(Exception e) { Storage.Log("Session cleanup: "+e.GetType().Name); }
        finally { current.Dispose(); elapsed.Reset(); ((Control)stage.Tag).Visible=true; }
    }
    static string AudioName(int i)=>i switch {1=>"پخش روی کامپیوتر",2=>"خروجی کامپیوتر بی‌صدا",_=>"گوشی / بلوتوث"};
    static string MediaDir(bool video) {
        var path=Storage.PathFor(video?"رسانه/ویدئو":"رسانه/تصاویر");
        Directory.CreateDirectory(path);
        return path;
    }
    async Task ToggleRecording() {
        if(busy||session==null) return;
        var phone=active;
        if(session.Recording!=null) { await Change(phone,null); return; }
        using var file=new SaveFileDialog{Filter="MP4|*.mp4",InitialDirectory=MediaDir(true),FileName=NameFor("mp4"),RestoreDirectory=true};
        if(file.ShowDialog(this)!=DialogResult.OK) return;
        if(File.Exists(file.FileName)||File.Exists(file.FileName+".partial")) { MessageBox.Show(this,"برای ضبط یک نام تازه انتخاب کنید."); return; }
        await Change(phone,file.FileName);
    }
    static string NameFor(string extension)=>"USB-Mirror-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"."+extension;
    async Task CaptureImage() {
        if(session==null||busy) return;
        var phone=active;
        using var file=new SaveFileDialog{Filter="PNG|*.png",InitialDirectory=MediaDir(false),FileName=NameFor("png"),RestoreDirectory=true};
        if(file.ShowDialog(this)!=DialogResult.OK) return;
        snapshot.Enabled=false;
        try { await Adb.Snapshot(phone,file.FileName,life.Token); Preview(file.FileName); }
        catch(Exception e) { if(!closing) MessageBox.Show(this,"ذخیره عکس انجام نشد. اتصال گوشی را بررسی کنید."); Storage.Log("Snapshot: "+e.GetType().Name); }
        finally { if(!closing) UpdateButtons(); }
    }
    void Fullscreen() {
        if(!full) {
            oldState=WindowState; oldBounds=RestoreBounds;
            var bounds=Screen.FromControl(this).Bounds;
            WindowState=FormWindowState.Normal; FormBorderStyle=FormBorderStyle.None; Bounds=bounds;
        } else { FormBorderStyle=FormBorderStyle.Sizable; Bounds=oldBounds; WindowState=oldState; }
        full=!full;
        stage.Dock=DockStyle.Fill;
        ApplyLayout();
        footer.Controls[0].Visible=full;
        FitVideo();
    }
    Form Dialog(string title,int h)=>new(){Text=title,Width=520,Height=h,StartPosition=FormStartPosition.CenterParent,
        BackColor=Navy,ForeColor=Ink,Font=Font,RightToLeft=RightToLeft.Yes,MinimizeBox=false,Icon=Icon};
    void About() {
        using var dialog=Dialog("دربارهٔ USB Mirror",575);
        var art=new PictureBox{Dock=DockStyle.Top,Height=235,SizeMode=PictureBoxSizeMode.Zoom,Image=Image.FromFile(Storage.PathFor("assets/brand.png"))};
        var copy=new Label{Dock=DockStyle.Top,Height=150,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Ink,RightToLeft=RightToLeft.No,
            Text="KILLER\nSoftware Developer & Product Creator\nCreator of USB Mirror\n\nDesigned & Developed by KILLER\nA KILLER Production"};
        var actions=Row(); actions.Dock=DockStyle.Bottom;
        actions.Controls.AddRange([Action("Telegram @itrel",()=>Open("https://t.me/itrel"),true),Action("مجوزها",()=>Open(Storage.PathFor("مجوزها.txt"))),Action("گزارش رویدادها",()=>{if(File.Exists(Storage.PathFor("events.log"))) Open(Storage.PathFor("events.log"));})]);
        var versions=new Label{Dock=DockStyle.Bottom,Height=40,TextAlign=ContentAlignment.MiddleCenter,Text="USB Mirror 3.8.1   /   scrcpy 5.0.1   /   ADB 37.0.1"};
        dialog.Controls.Add(copy); dialog.Controls.Add(art); dialog.Controls.Add(versions); dialog.Controls.Add(actions);
        dialog.ShowDialog(this);
    }
    static void Open(string path) { try { Process.Start(new ProcessStartInfo(path){UseShellExecute=true}); } catch(Exception e) { Storage.Log("Open file: "+e.GetType().Name); } }
    void Gallery() {
        using var dialog=Dialog("رسانه‌ها",480);
        var list=new ListBox{Dock=DockStyle.Fill,BackColor=Card,ForeColor=Ink};
        var files=Directory.EnumerateFiles(MediaDir(false),"*.png").Concat(Directory.EnumerateFiles(MediaDir(true),"*.mp4")).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        list.Items.AddRange(files.Select(Path.GetFileName).ToArray());
        void ShowItem() {if(list.SelectedIndex>=0) {var file=files[list.SelectedIndex]; if(file.EndsWith(".png",StringComparison.OrdinalIgnoreCase)) Preview(file); else Open(file);}}
        list.DoubleClick+=(_,_)=>ShowItem();
        var actions=Row(); actions.Dock=DockStyle.Bottom;
        actions.Controls.AddRange([Action("باز کردن",ShowItem,true),Action("پوشهٔ تصاویر",()=>Open(MediaDir(false))),Action("پوشهٔ ویدئو",()=>Open(MediaDir(true)))]);
        dialog.Controls.Add(list); dialog.Controls.Add(actions); dialog.ShowDialog(this);
    }
    void Preview(string file) {
        using var dialog=Dialog("پیش‌نمایش عکس",650);
        using var image=Image.FromFile(file);
        dialog.Controls.Add(new PictureBox{Dock=DockStyle.Fill,Image=image,SizeMode=PictureBoxSizeMode.Zoom});
        dialog.ShowDialog(this);
    }
    async Task RotatePreview() {
        if(busy||session==null||session.Recording!=null) return;
        orientation=(orientation+90)%360;
        await Change(active,null);
    }

    void TogglePin() {
        try {
            var next=profile with { Top=!profile.Top };
            Storage.Save(next);
            profile=next;
            TopMost=profile.Top;
            pin.Text=profile.Top?"سنجاق فعال":"سنجاق";
        } catch(Exception e) {
            Storage.Log("Topmost: "+e.GetType().Name);
            MessageBox.Show(this,"ذخیرهٔ وضعیت سنجاق ناموفق بود.");
        }
    }

    async void Preferences(string section=null) {
        if(busy) return;
        using var dialog=Dialog(section??"تنظیمات عمومی",section=="کیفیت تصویر"?360:265);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Padding=new Padding(16),AutoScroll=true};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));
        int row=0;
        void Add(string label,Control input) {
            bool quality=label is "رزولوشن" or "سقف FPS" or "نرخ بیت · مگابیت بر ثانیه" or "مقیاس نمایش · درصد";
            bool sound=label=="خروجی صدا";
            if(section=="کیفیت تصویر"?!quality:section=="خروجی صدا"?!sound:quality||sound) return;
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
            input.Dock=DockStyle.Fill; input.Margin=new Padding(4,8,4,5);
            grid.Controls.Add(TextLabel(label),0,row); grid.Controls.Add(input,1,row++);
        }
        ComboBox Choose(string title,string[] values,int index) {
            var menu=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=title};
            menu.Items.AddRange(values); menu.SelectedIndex=Math.Clamp(index,0,values.Length-1); Add(title,menu); return menu;
        }
        NumericUpDown Value(string title,int min,int max,int value) {
            var input=new NumericUpDown{Minimum=min,Maximum=max,Value=Math.Clamp(value,min,max),AccessibleName=title};
            Add(title,input); return input;
        }
        CheckBox Check(string title,bool value) {
            var input=new CheckBox{Checked=value,AccessibleName=title}; Add(title,input); return input;
        }
        int[] sizes=[720,1280,1920,0];
        var resolution=Choose("رزولوشن",["۷۲۰","۱۲۸۰","۱۹۲۰","اصلی"],Array.IndexOf(sizes,profile.Size));
        var fps=Value("سقف FPS",15,120,profile.Fps);
        var rate=Value("نرخ بیت · مگابیت بر ثانیه",1,32,profile.Rate);
        var scale=Value("مقیاس نمایش · درصد",25,100,profile.Scale);
        var audio=Choose("خروجی صدا",Enumerable.Range(0,3).Select(AudioName).ToArray(),profile.Audio);
        var clipboard=Check("همگام‌سازی کلیپ‌بورد",profile.Clipboard);
        var reconnect=Check("اتصال مجدد خودکار",profile.Reconnect);
        var top=Check("همیشه روی پنجره‌ها",profile.Top);
        var hint=TextLabel("تغییر کیفیت یا صدا نشست فعال را دوباره راه‌اندازی می‌کند.");
        grid.Controls.Add(hint,0,row++); grid.SetColumnSpan(hint,2);
        var save=Action("اعمال تنظیمات",()=>dialog.DialogResult=DialogResult.OK,true);
        grid.Controls.Add(save,0,row);
        dialog.Controls.Add(grid);
        dialog.Shown+=(_,_)=>{if(section=="خروجی صدا") audio.Focus(); else if(section=="کیفیت تصویر") resolution.Focus(); else clipboard.Focus();};
        if(dialog.ShowDialog(this)!=DialogResult.OK||closing||busy) return;
        var previous=profile;
        var next=new Profile(sizes[resolution.SelectedIndex],(int)fps.Value,(int)rate.Value,(int)scale.Value,audio.SelectedIndex,clipboard.Checked,reconnect.Checked,top.Checked,profile.PhysicalKeyboard);
        if(pcAudio!=null&&next.Audio!=0) {
            MessageBox.Show(this,"پیش از انتقال صدای گوشی، پخش صدای کامپیوتر را قطع کنید.");
            return;
        }
        bool restart=previous.Size!=next.Size||previous.Fps!=next.Fps||previous.Rate!=next.Rate||previous.Audio!=next.Audio||previous.Clipboard!=next.Clipboard;
        if(restart&&session?.Recording!=null) { MessageBox.Show(this,"برای تغییر کیفیت یا صدا ابتدا ضبط را متوقف کنید."); return; }
        try { Storage.Save(next); }
        catch(Exception e) { MessageBox.Show(this,"ذخیره تنظیمات ناموفق بود."); Storage.Log("Settings: "+e.GetType().Name); return; }
        profile=next; TopMost=profile.Top; pin.Text=profile.Top?"سنجاق فعال":"سنجاق";
        if(restart&&session!=null) await Change(active,null);
        else FitVideo();
    }
}
