sealed partial class Studio {
    Phone ReadyPhone()=>active is {State:"device"}&&session!=null?active:phones.SelectedItem is Phone {State:"device"} found?found:null;

    async Task Keyboard() {
        var phone=ReadyPhone();
        if(phone==null||busy) {MessageBox.Show(this,"اول گوشی را وصل و تأیید کنید.");return;}
        if(session?.Recording!=null) {MessageBox.Show(this,"ابتدا ضبط را متوقف کنید.");return;}
        try {
            var next=profile with {PhysicalKeyboard=!profile.PhysicalKeyboard};
            Storage.Save(next);
            profile=next;
            if(session!=null||next.PhysicalKeyboard) await Change(phone,null);
            if(next.PhysicalKeyboard&&session!=null) {
                await Adb.Run(life.Token,"-s",phone.Id,"shell","am","start","-a","android.settings.HARD_KEYBOARD_SETTINGS");
                MessageBox.Show(this,"در تنظیمات کیبورد فیزیکی گوشی، چیدمان فارسی را اضافه کنید. برای برگشت به حالت قبلی، دوباره «کیبورد فارسی» را بزنید.","کیبورد فیزیکی");
            }
        } catch(Exception e) when(!closing) {MessageBox.Show(this,e.Message,"کیبورد فارسی");}
    }

    void AudioPanel() {
        using var dialog=Dialog("مسیر صدا",280);
        var text=TextLabel("برای شنیدن صدای ویندوز، صفحهٔ گیرنده روی گوشی باز می‌شود. در همان صفحه «شروع پخش» را بزنید.");
        text.MaximumSize=new Size(440,0);
        text.Dock=DockStyle.Top;
        var actions=Row();
        var reverse=Action(pcAudio==null?"پخش ویندوز روی گوشی":"قطع پخش ویندوز",async ()=>{
            if(busy) return;
            if(pcAudio!=null) {
                var old=pcAudio;
                pcAudio=null;
                await old.DisposeAsync();
                dialog.Close();
                return;
            }
            var phone=ReadyPhone();
            if(phone==null){text.Text="برای پخش، ابتدا گوشی را وصل و تأیید کنید.";return;}
            if(session!=null&&profile.Audio!=0){text.Text="قبل از شروع، خروجی صدای اندروید را روی «گوشی / بلوتوث» بگذارید تا صدا دور نگیرد.";return;}
            busy=true;
            actions.Enabled=false;
            try {
                pcAudio=new PcAudio(phone);
                await pcAudio.Start(life.Token);
                if(!dialog.IsDisposed) dialog.Close();
            } catch(Exception e) {
                if(pcAudio!=null) await pcAudio.DisposeAsync();
                pcAudio=null;
                if(!dialog.IsDisposed) text.Text="پخش شروع نشد. "+e.GetType().Name;
            } finally {busy=false;}
        },true,glyph:"sound");
        actions.Controls.AddRange([reverse,Action("خروجی صدای گوشی",()=>{dialog.Close();Preferences("خروجی صدا");})]);
        dialog.Controls.Add(actions);
        dialog.Controls.Add(text);
        dialog.ShowDialog(this);
    }

    void LegacyTransferPanel() {
        var phone=ReadyPhone();
        if(phone==null){MessageBox.Show(this,"ابتدا گوشی را وصل و مجوز اتصال را تأیید کنید.");return;}
        using var dialog=Dialog("انتقال از گوشی",600);
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        bool inFlight=false,apps=false;
        string folder=PhoneTransfer.Root;
        PhoneItem[] entries=[];
        var content=new ListBox {Dock=DockStyle.Fill,BackColor=Card,ForeColor=Ink,BorderStyle=BorderStyle.None,
            IntegralHeight=false,RightToLeft=RightToLeft.Yes};
        var status=TextLabel("");
        var search=new TextBox{Dock=DockStyle.Top,PlaceholderText="جست‌وجو در نام‌ها",BackColor=Navy,ForeColor=Ink,RightToLeft=RightToLeft.Yes};
        var controls=Row();
        var footer=Row();
        footer.Dock=DockStyle.Bottom;
        footer.Controls.Add(status);
        async Task Work(Func<Task> task) {
            if(inFlight)return;
            inFlight=true;controls.Enabled=false;content.Enabled=false;
            try {await task();}
            catch(OperationCanceledException) {if(!dialog.IsDisposed)status.Text="عملیات لغو شد یا گوشی پاسخ نداد.";}
            catch(Exception) {if(!dialog.IsDisposed)status.Text="عملیات انجام نشد. اتصال و دسترسی فایل را بررسی کنید.";}
            finally {inFlight=false;if(!dialog.IsDisposed){controls.Enabled=true;content.Enabled=true;}}
        }
        async Task LoadItems(string path,bool showApps) {
            status.Text="در حال خواندن گوشی…";
            var found=showApps?await PhoneTransfer.Apps(phone,cancel.Token):await PhoneTransfer.List(phone,path,cancel.Token);
            if(dialog.IsDisposed)return;
            apps=showApps;folder=path;entries=found;search.Clear(); RenderItems();
        }
        void RenderItems() {
            content.Items.Clear();
            if(!apps&&folder!=PhoneTransfer.Root)content.Items.Add(new PhoneItem("پوشهٔ بالاتر",folder[..folder.LastIndexOf('/')],true));
            content.Items.AddRange(entries.Where(item=>item.Name.Contains(search.Text,StringComparison.CurrentCultureIgnoreCase)).ToArray());
            status.Text=(apps?"بسته‌های نصب‌شده":"فایل‌های "+folder)+"  ·  "+entries.Length;
        }
        async Task CopySelection() {
            if(content.SelectedItem is not PhoneItem item)return;
            if(item.Folder){await LoadItems(item.Path,false);return;}
            if(apps) {
                using var pick=new FolderBrowserDialog{Description="محل ذخیرهٔ بستهٔ نصب",UseDescriptionForTitle=true};
                if(pick.ShowDialog(dialog)!=DialogResult.OK)return;
                status.Text="در حال کپی فایل‌های نصب…";
                await PhoneTransfer.ExportApp(phone,item,pick.SelectedPath,cancel.Token);
            } else {
                using var pick=new SaveFileDialog {FileName=string.Concat(item.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c)),
                    Filter="همهٔ فایل‌ها|*.*",RestoreDirectory=true};
                if(pick.ShowDialog(dialog)!=DialogResult.OK)return;
                status.Text="در حال کپی فایل…";
                await PhoneTransfer.Pull(phone,item.Path,pick.FileName,cancel.Token);
            }
            if(!dialog.IsDisposed)status.Text="کپی کامل شد.";
        }
        controls.Controls.AddRange([Action("فایل‌ها",()=>_ = Work(()=>LoadItems(PhoneTransfer.Root,false))),
            Action("عکس‌های دوربین",()=>_ = Work(()=>LoadItems("/sdcard/DCIM/Camera",false))),
            Action("برنامه‌های نصب‌شده",()=>_ = Work(()=>LoadItems(PhoneTransfer.Root,true))),
            Action("باز کردن / کپی",()=>_ = Work(CopySelection),true)]);
        content.DoubleClick+=(_,_)=>_ = Work(CopySelection);
        search.TextChanged+=(_,_)=>RenderItems();
        dialog.Controls.Add(content);
        dialog.Controls.Add(search);
        dialog.Controls.Add(controls);
        dialog.Controls.Add(footer);
        dialog.FormClosing+=(_,_)=>cancel.Cancel();
        dialog.Shown+=(_,_)=>_ = Work(()=>LoadItems(PhoneTransfer.Root,false));
        dialog.ShowDialog(this);
    }
}
