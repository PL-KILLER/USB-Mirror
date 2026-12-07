using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Text.Json;

record Phone(string Id, string Model, string State, string Transport) {
    public override string ToString() => Model+" — "+State switch {
        _ => Model+"  ·  "+(State=="device"?"آماده":State=="unauthorized"?"نیاز به تأیید":"آفلاین")
    };
}
record Profile(int Size=1280,int Fps=60,int Rate=8,int Scale=100,int Audio=0,bool Clipboard=false,bool Reconnect=true,bool Top=false,bool PhysicalKeyboard=false);
static class Storage {
    public static readonly string Root=AppContext.BaseDirectory;
    public static string PathFor(string name)=>Path.Combine(Root,name);
    public static Profile Load() {
        try { return JsonSerializer.Deserialize<Profile>(File.ReadAllText(PathFor("settings.json"))) ?? new(); }
        catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    public static void Save(Profile p) {
        var path=PathFor("settings.json");
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(p,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(path+".tmp",path,true);
    }
    public static void Log(string message) {
        try {
            var path=PathFor("events.log");
            if(File.Exists(path)&&new FileInfo(path).Length>250000) File.Move(path,path+".old",true);
            File.AppendAllText(path,DateTimeOffset.Now.ToString("s")+" "+message+Environment.NewLine);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
static class Adb {
    public static ProcessStartInfo Info(string tool,params string[] args) {
        var path=Storage.PathFor("engine");
        var info=new ProcessStartInfo(Path.Combine(path,tool+".exe")){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=path
        };
        foreach(var arg in args) info.ArgumentList.Add(arg);
        return info;
    }
    public static Task<byte[]> Run(CancellationToken token,params string[] args)=>RunFor(token,TimeSpan.FromSeconds(8),args);
    public static Task<byte[]> RunFor(CancellationToken token,TimeSpan limit,params string[] args)=>RunTool(token,limit,"adb",args);
    public static async Task<byte[]> RunTool(CancellationToken token,TimeSpan limit,string tool,params string[] args) {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(limit);
        var info=Info(tool,args);
        if(tool=="scrcpy") info.Environment["ADB"]=Storage.PathFor(Path.Combine("engine","adb.exe"));
        info.RedirectStandardOutput=true;
        info.RedirectStandardError=true;
        using var p=Process.Start(info)!;
        using var output=new MemoryStream();
        try {
            var error=p.StandardError.ReadToEndAsync(timeout.Token);
            await Task.WhenAll(outputTask(),p.WaitForExitAsync(timeout.Token),error).ConfigureAwait(false);
            if(p.ExitCode!=0) throw new IOException("فرمان ADB ناموفق بود ("+p.ExitCode+").");
            return output.ToArray();
        } catch(OperationCanceledException) {
            if(!p.HasExited) { try { p.Kill(); } catch(InvalidOperationException) {} }
            throw;
        }
        async Task outputTask()=>await p.StandardOutput.BaseStream.CopyToAsync(output,timeout.Token);
    }
    public static async Task<Phone[]> Devices(CancellationToken token) {
        var raw=System.Text.Encoding.UTF8.GetString(await Run(token,"devices","-l"));
        return raw.Split('\n').Select(line=>Regex.Match(line.Trim(),@"^(\S+)\s+(device|unauthorized|offline)\b(.*)$"))
            .Where(m=>m.Success && !m.Groups[1].Value.Contains(':') && !m.Groups[1].Value.StartsWith("emulator-") && !m.Groups[1].Value.Contains("_adb"))
            .Select(m=>new Phone(m.Groups[1].Value,Field(m,"model","اندروید"),m.Groups[2].Value,Field(m,"transport_id",""))).ToArray();
    }
    static string Field(Match match,string key,string fallback) {
        var val=Regex.Match(match.Groups[3].Value,@"\b"+key+@":(\S+)");
        return val.Success?val.Groups[1].Value:fallback;
    }
    public static async Task Snapshot(Phone phone,string path,CancellationToken token) {
        var png=await Run(token,"-s",phone.Id,"exec-out","screencap","-p");
        using var stream=new MemoryStream(png);
        using var decoded=Image.FromStream(stream,true,true);
        decoded.Save(path,System.Drawing.Imaging.ImageFormat.Png);
    }
}
sealed class Session : IDisposable {
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child,IntPtr parent);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window,int index,int value);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr child);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr window,int x,int y,int w,int h,bool redraw);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
    readonly Process process;
    public IntPtr Window {get;private set;}
    public string Error {get;private set;}="";
    public string Resolution {get;private set;}="";
    public string Fps {get;private set;}="";
    public string Recording {get;}
    public bool Exited=>process.HasExited;
    public Session(Phone phone,Profile profile,string recording,int orientation=0) {
        Recording=recording;
        var args=new List<string>{"--serial",phone.Id,"--window-borderless","--render-driver=software","--print-fps",
            "--display-orientation="+orientation,"--max-size="+profile.Size,"--max-fps="+profile.Fps,"--video-bit-rate="+profile.Rate+"M"};
        if(profile.Audio==0) args.Add("--no-audio");
        else {
            args.Add("--require-audio");
            args.Add("--audio-codec=aac");
            if(profile.Audio==2) args.Add("--no-audio-playback");
        }
        if(profile.PhysicalKeyboard) args.Add("--keyboard=uhid");
        if(!profile.Clipboard) args.Add("--no-clipboard-autosync");
        if(recording!=null) { args.Add("--record"); args.Add(recording+".partial"); args.Add("--record-format=mp4"); }
        var info=Adb.Info("scrcpy",args.ToArray());
        info.RedirectStandardOutput=true;
        info.RedirectStandardError=true;
        info.Environment["ADB"]=Storage.PathFor(Path.Combine("engine","adb.exe"));
        process=new Process{StartInfo=info};
        void Read(string line) {
            if(line==null) return;
            var fps=Regex.Match(line,@"(\d+) fps");
            var texture=Regex.Match(line,@"Texture:\s*(\d+x\d+)",RegexOptions.IgnoreCase);
            if(texture.Success) Resolution=texture.Groups[1].Value;
            if(fps.Success) Fps=fps.Groups[1].Value;
            if(line.Contains("ERROR")) Error=line.Replace(phone.Id,"[USB]");
        }
        process.OutputDataReceived+=(_,e)=>Read(e.Data);
        process.ErrorDataReceived+=(_,e)=>Read(e.Data);
        try { process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine(); }
        catch { Dispose(); throw; }
    }
    public async Task Attach(Panel panel,CancellationToken token) {
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<15000 && !Exited) {
            token.ThrowIfCancellationRequested();
            process.Refresh();
            var window=process.MainWindowHandle;
            if(window!=IntPtr.Zero) {
                var style=GetWindowLong(window,-16);
                SetWindowLong(window,-16,(style & ~unchecked((int)0x80000000))|0x40000000);
                SetParent(window,panel.Handle);
                if(!IsChild(panel.Handle,window)) throw new IOException("جاسازی تصویر ناموفق بود.");
                Window=window;
                return;
            }
            await Task.Delay(100,token);
        }
        throw new IOException("نشست نمایش آماده نشد. گوشی را باز و مجوز USB را بررسی کنید. "+Error);
    }
    public void Place(Rectangle bounds) {
        if(Window!=IntPtr.Zero) MoveWindow(Window,bounds.X,bounds.Y,bounds.Width,bounds.Height,true);
    }
    public async Task Stop() {
        if(Exited) return;
        if(Window!=IntPtr.Zero) PostMessage(Window,0x10,IntPtr.Zero,IntPtr.Zero);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(Window==IntPtr.Zero?1:6));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch(OperationCanceledException) { Kill(); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
    }
    void Kill() {
        try { if(!process.HasExited) process.Kill(); } catch(InvalidOperationException) {}
    }
    public void Dispose() { Kill(); process.Dispose(); }
}
static class Recording {
    public static bool Finish(string path) {
        string partial=path+".partial";
        if(!File.Exists(partial)) return false;
        using(var stream=File.OpenRead(partial)) {
            Span<byte> header=stackalloc byte[8];
            bool movie=false, payload=false;
            while(stream.Position+8<=stream.Length) {
                stream.ReadExactly(header);
                long size=System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header);
                if(size<8 || size-8>stream.Length-stream.Position) return false;
                var type=System.Text.Encoding.ASCII.GetString(header[4..]);
                movie|=type=="moov"&&size>8;
                payload|=type=="mdat"&&size>8;
                stream.Seek(size-8,SeekOrigin.Current);
            }
            if(!movie||!payload||stream.Position!=stream.Length) return false;
        }
        File.Move(partial,path);
        return true;
    }
}
