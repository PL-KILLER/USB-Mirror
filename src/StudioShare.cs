using System.Net;

sealed partial class Studio {
    Form transferWindow;
    Func<Task> closeTransfer;
    Func<PhoneShare> getTransferService;
    Func<Task> stopTransfer;
    void TransferPanel() {
        if(transferWindow is {IsDisposed:false}) {
            transferWindow.Show();
            transferWindow.Activate();
            return;
        }
        var phone=ReadyPhone();
        if(phone==null){MessageBox.Show(this,"ابتدا گوشی را با کابل وصل و مجوز اتصال را تأیید کنید.");return;}
        OpenTransfer(phone);
    }

    void OpenTransfer(Phone phone) {
        var dialog=transferWindow=Dialog("فایل‌منیجر ویندوز",445);
        var cancel=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        PhoneShare service=null;
        Task operation=Task.CompletedTask;
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"USB Mirror");
        var address=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="آدرس شبکه"};
        var addresses=PhoneShare.LocalAddresses();
        foreach(var ip in addresses)address.Items.Add("شبکهٔ محلی  ·  "+ip);
        address.Items.Add("اتصال مستقیم یو‌اس‌بی");
        address.SelectedIndex=0;
        var port=new NumericUpDown{Minimum=0,Maximum=65535,Dock=DockStyle.Fill,AccessibleName="پورت سرور؛ صفر یعنی خودکار"};
        var link=new TextBox{ReadOnly=true,Dock=DockStyle.Fill,AccessibleName="نشانی موقت انتخاب فایل",RightToLeft=RightToLeft.No};
        var folderLabel=TextLabel(folder);
        folderLabel.AutoEllipsis=true;
        folderLabel.Dock=DockStyle.Fill;
        folderLabel.AutoSize=false;
        var status=TextLabel("خاموش");
        status.Dock=DockStyle.Fill;status.AutoSize=false;
        var controls=Row();
        var copy=Action("کپی نشانی",()=>{if(service?.IsRunning==true)Clipboard.SetText(service.Link.AbsoluteUri);});
        Button open=null,pick=null,toggle=null;
        open=Action("باز کردن در گوشی",()=>operation=OnPhone());
        pick=Action("انتخاب پوشه",()=>{
            using var select=new FolderBrowserDialog{Description="پوشهٔ دریافت فایل",UseDescriptionForTitle=true,
                SelectedPath=Directory.Exists(folder)?folder:Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)};
            if(select.ShowDialog(dialog)==DialogResult.OK){folder=select.SelectedPath;folderLabel.Text=folder;}
        });

        toggle=Action("روشن کردن فایل‌منیجر",()=>operation=ToggleServer(),true);
        var timer=new System.Windows.Forms.Timer{Interval=1000};
        timer.Tick+=(_,_)=>{if(operation.IsCompleted&&service!=null&&!service.IsRunning)operation=ToggleServer();};
        void Refresh(bool working=false) {
            if(dialog.IsDisposed||cancel.IsCancellationRequested)return;
            bool on=service?.IsRunning==true;
            address.Enabled=port.Enabled=pick.Enabled=!on&&!working;
            toggle.Enabled=!working;
            toggle.Text=on?"خاموش کردن فایل‌منیجر":"روشن کردن فایل‌منیجر";
            copy.Enabled=open.Enabled=on&&!working;
            link.Text=on?service.Link.AbsoluteUri:"";
        }
        async Task ToggleServer() {
            if(!operation.IsCompleted)return;
            Refresh(true);
            try {
                if(service!=null) {
                    var previous=service;
                    service=null;
                    await previous.DisposeAsync();
                    status.Text="خاموش";
                    return;
                }
                Directory.CreateDirectory(folder);
                IPAddress ip=address.SelectedIndex<addresses.Length?addresses[address.SelectedIndex]:IPAddress.Loopback;
                status.Text="در حال روشن کردن…";
                service=new PhoneShare(phone,folder,ip,(int)port.Value);
                await service.Start(cancel.Token);
                status.Text="روشن  ·  پورت "+service.Link.Port+"  ·  تا ۳۰ دقیقه";
            } catch(OperationCanceledException) when(cancel.IsCancellationRequested) {}
              catch(Exception e) {
                if(service!=null){await service.DisposeAsync();service=null;}
                if(!dialog.IsDisposed&&!cancel.IsCancellationRequested)
                    status.Text=e is System.Net.Sockets.SocketException?"روشن نشد. پورت دیگری یا حالت خودکار را انتخاب کن.":"روشن نشد. اتصال گوشی و دسترسی به پوشه را بررسی کن.";
                Storage.Log("Transfer setup: "+e.GetType().Name);
            } finally {Refresh();}
        }
        async Task OnPhone() {
            if(!operation.IsCompleted||service?.IsRunning!=true)return;
            Refresh(true);
            try {await service.OpenOnPhone(cancel.Token);}
            catch(Exception e) when(!cancel.IsCancellationRequested){status.Text="باز کردن خودکار ممکن نشد. نشانی را در مرورگر گوشی باز کن.";Storage.Log("Transfer open: "+e.GetType().Name);}
            catch(OperationCanceledException) when(cancel.IsCancellationRequested) {}
            finally {Refresh();}
        }
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Padding=new Padding(14),RightToLeft=RightToLeft.Yes};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,128));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        int row=0;
        void Add(string name,Control value) {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
            grid.Controls.Add(TextLabel(name),0,row);
            grid.Controls.Add(value,1,row++);
        }
        Add("آدرس شبکه",address);
        Add("پورت · ۰ خودکار",port);
        Add("پوشهٔ دریافت",folderLabel);
        Add("نشانی دسترسی",link);
        Add("وضعیت",status);
        controls.Dock=DockStyle.Bottom;
        controls.Controls.AddRange([toggle,open,copy,pick,Action("پورت‌های فعال",()=>PortsPanel(()=>service,()=>operation=ToggleServer())),Action("باز کردن پوشه",()=>{if(Directory.Exists(folder))Open(folder);})]);
        var top=Row();
        top.Controls.Add(Action("برگشت به برنامه",()=>dialog.Hide()));
        dialog.Controls.Add(grid);
        dialog.Controls.Add(controls);
        dialog.Controls.Add(top);
        dialog.FormClosing+=(_,e)=>{
            if(e.CloseReason==CloseReason.UserClosing&&!closing) {
                e.Cancel=true;
                dialog.Hide();
            }
        };
        getTransferService=()=>service;
        stopTransfer=async ()=>{
            await operation;
            if(service!=null)await (operation=ToggleServer());
        };
        closeTransfer=async ()=>{
            timer.Stop();
            cancel.Cancel();
            try {
                await operation;
                if(service!=null)await service.DisposeAsync();
            } catch(Exception e) {Storage.Log("Transfer close: "+e.GetType().Name);}
            finally {
                timer.Dispose();cancel.Dispose();dialog.Dispose();
                transferWindow=null;closeTransfer=null;getTransferService=null;stopTransfer=null;
            }
        };
        Refresh();
        timer.Start();
        dialog.Show(this);
    }
}
