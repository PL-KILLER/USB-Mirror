using System.Runtime.InteropServices;

sealed class MirrorInput : IDisposable, IMessageFilter {
    [StructLayout(LayoutKind.Sequential)] struct GuiThreadInfo {
        public uint Size,Flags;
        public IntPtr Active,Focus,Capture,MenuOwner,MoveSize,Caret;
        public Rectangle CaretRectangle;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,IntPtr process);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint caller,uint target,bool attach);
    [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiThreadInfo info);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr wparam,IntPtr lparam);
    readonly Form host;
    readonly Func<IntPtr> mirror;
    readonly System.Windows.Forms.Timer timer=new(){Interval=25};
    bool down, armed;
    uint attachedThread;
    public MirrorInput(Form host,Func<IntPtr> mirror) {
        this.host=host;
        this.mirror=mirror;
        timer.Tick+=(_,_)=>CheckClick();
        host.Deactivate+=OnDeactivate;
        Application.AddMessageFilter(this);
        timer.Start();
    }
    void CheckClick() {
        bool pressed=(GetAsyncKeyState(1)&0x8000)!=0;
        bool click=pressed&&!down;
        down=pressed;
        if(!click||!host.IsHandleCreated)return;
        if(GetForegroundWindow()!=host.Handle){Release();return;}
        FocusFromPointer();
    }
    public void FocusFromPointer() {
        var target=mirror();
        if(target==IntPtr.Zero||WindowFromPoint(Cursor.Position)!=target){Release();return;}
        armed=true;
        uint caller=GetCurrentThreadId(), thread=GetWindowThreadProcessId(target,IntPtr.Zero);
        if(thread==0)return;
        if(attachedThread!=0&&attachedThread!=thread)Detach();
        if(thread!=caller&&attachedThread==0&&AttachThreadInput(caller,thread,true))attachedThread=thread;
        var info=new GuiThreadInfo{Size=(uint)Marshal.SizeOf<GuiThreadInfo>()};
        if(!GetGUIThreadInfo(0,ref info)||info.Focus!=target)SetFocus(target);
    }
    void OnDeactivate(object sender,EventArgs args)=>Release();
    public void Release() {
        armed=false;
        Detach();
    }
    void Detach() {
        if(attachedThread==0)return;
        AttachThreadInput(GetCurrentThreadId(),attachedThread,false);
        attachedThread=0;
    }
    public bool PreFilterMessage(ref Message message) {
        if(!armed||message.Msg is not (0x100 or 0x101)||GetForegroundWindow()!=host.Handle)return false;
        // Only bridge messages which actually landed in the WinForms window.
        // Leave text inputs, keyboard navigation, and dialogs with their native handlers.
        if(Control.FromChildHandle(message.HWnd)?.FindForm()!=host || (Control.ModifierKeys&Keys.Alt)!=0 || message.WParam.ToInt32() is (int)Keys.F11)return false;
        IntPtr target=mirror();
        return target!=IntPtr.Zero&&PostMessage(target,(uint)message.Msg,message.WParam,message.LParam);
    }
    public void Dispose() {
        Release();
        host.Deactivate-=OnDeactivate;
        Application.RemoveMessageFilter(this);
        timer.Dispose();
    }
}
