sealed partial class Studio {
    void PortsPanel(Func<PhoneShare> currentShare=null,Func<Task> stopShare=null) {
        currentShare??=getTransferService;
        stopShare??=stopTransfer;
        using var dialog=Dialog("پورت‌های فعال برنامه",370);
        var list=new ListBox{Dock=DockStyle.Fill,BackColor=Card,ForeColor=Ink,BorderStyle=BorderStyle.None,IntegralHeight=false};
        var status=TextLabel("");
        status.Dock=DockStyle.Bottom;
        var bar=Row();bar.Dock=DockStyle.Bottom;
        var rows=new List<(string Name,string Address,Func<Task> Stop)>();
        bool closingPort=false;
        Button closePort=null;
        closePort=Action("بستن پورت انتخاب‌شده",async ()=>{
            if(closingPort||list.SelectedIndex<0)return;
            closingPort=true;
            var target=rows[list.SelectedIndex];
            try {await target.Stop(); if(!dialog.IsDisposed)status.Text="پورت بسته شد.";}
            catch(Exception e) {if(!dialog.IsDisposed)status.Text="بستن پورت انجام نشد.";Storage.Log("Port stop: "+e.GetType().Name);}
            finally {closingPort=false;if(!dialog.IsDisposed)Refresh();}
        },true);
        async Task StopAudio() {
            if(pcAudio==null)return;
            var previous=pcAudio;
            pcAudio=null;
            await previous.DisposeAsync();
        }
        void Refresh() {
            if(closingPort)return;
            var share=currentShare?.Invoke();
            var updated=new List<(string Name,string Address,Func<Task> Stop)>();
            if(share?.IsRunning==true&&stopShare!=null)updated.Add(("فایل‌منیجر",share.Link.Authority,stopShare));
            if(pcAudio?.ActiveEndpoint is string endpoint)updated.Add(("صدای ویندوز",endpoint,StopAudio));
            var selected=list.SelectedIndex>=0?rows[list.SelectedIndex].Name:"";
            if(!rows.Select(r=>(r.Name,r.Address)).SequenceEqual(updated.Select(r=>(r.Name,r.Address)))) {
                rows=updated;
                list.Items.Clear();
                list.Items.AddRange(rows.Select(r=>r.Name+"   |   "+r.Address).ToArray());
                int next=rows.FindIndex(r=>r.Name==selected);
                if(rows.Count>0)list.SelectedIndex=Math.Max(0,next);
            }
            closePort.Enabled=list.SelectedIndex>=0;
            if(rows.Count==0&&status.Text.Length==0)status.Text="هیچ پورتی از این برنامه باز نیست.";
            else if(rows.Count>0&&status.Text=="هیچ پورتی از این برنامه باز نیست.")status.Text="";
        }
        list.SelectedIndexChanged+=(_,_)=>closePort.Enabled=list.SelectedIndex>=0&&!closingPort;
        bar.Controls.AddRange([closePort,Action("تازه‌سازی",Refresh)]);
        dialog.Controls.Add(list);
        dialog.Controls.Add(status);
        dialog.Controls.Add(bar);
        using var timer=new System.Windows.Forms.Timer{Interval=800};
        timer.Tick+=(_,_)=>Refresh();
        Refresh();timer.Start();dialog.ShowDialog(this);
    }
}
