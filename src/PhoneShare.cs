using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed class PhoneShare : IAsyncDisposable {
    const long MaxFileBytes=2L*1024*1024*1024;
    readonly Phone phone;
    readonly string destination;
    readonly IPAddress bindAddress;
    readonly TcpListener listener;
    readonly CancellationTokenSource stop=new();
    readonly string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(18));
    readonly Dictionary<string,PhoneItem> applications=new(StringComparer.Ordinal);
    Task server=Task.CompletedTask;
    string port;
    bool mapped, disposed;
    public Uri Link {get;private set;}
    public bool IsRunning=>Link!=null&&!stop.IsCancellationRequested&&!disposed&&!server.IsCompleted;
    public PhoneShare(Phone phone,string destination,IPAddress address,int requestedPort=0) {
        this.phone=phone;
        this.destination=destination;
        bindAddress=address;
        listener=new TcpListener(address,requestedPort);
    }
    public static IPAddress[] LocalAddresses()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
        .Select(n=>n.Address).Where(x=>x.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(x)).Distinct().ToArray();
    public async Task Start(CancellationToken token) {
        var items=await PhoneTransfer.Apps(phone,token);
        var labels=new Dictionary<string,string>(StringComparer.Ordinal);
        try {
            var raw=Encoding.UTF8.GetString(await Adb.RunTool(token,TimeSpan.FromSeconds(25),"scrcpy","--serial",phone.Id,"--list-apps"));
            foreach(Match match in Regex.Matches(raw,@"(?m)^\s*[+*]\s+(.+?)\s+([a-zA-Z0-9._]+)\s*$"))
                labels.TryAdd(match.Groups[2].Value,match.Groups[1].Value.Trim());
        } catch(Exception e) when(!token.IsCancellationRequested) { Storage.Log("App names: "+e.GetType().Name); }
        foreach(var item in items)applications[item.Path]=item with {Name=labels.GetValueOrDefault(item.Path,item.Name)};
        foreach(var (id,label) in labels)applications.TryAdd(id,new PhoneItem(label,id));
        listener.Start();
        int number=((IPEndPoint)listener.LocalEndpoint).Port;
        port="tcp:"+number;
        if(IPAddress.IsLoopback(bindAddress)) {
            await Adb.Run(token,"-s",phone.Id,"reverse","--no-rebind",port,port);
            mapped=true;
        }
        Link=new Uri($"http://{bindAddress}:{number}/{key}/");
        stop.CancelAfter(TimeSpan.FromMinutes(30));
        server=Task.Run(Serve);
    }
    public Task OpenOnPhone(CancellationToken token)=>Adb.Run(token,"-s",phone.Id,"shell","am","start","-a","android.intent.action.VIEW","-d",Link.AbsoluteUri);
    async Task Serve() {
        var clients=new List<Task>();
        try {
            while(!stop.IsCancellationRequested) {
                clients.RemoveAll(task=>task.IsCompletedSuccessfully);
                if(clients.Count>=8) {
                    var finished=await Task.WhenAny(clients);
                    clients.Remove(finished);
                    await finished;
                }
                var socket=await listener.AcceptTcpClientAsync(stop.Token);
                clients.Add(Handle(socket));
            }
        } catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
          catch(SocketException) when(stop.IsCancellationRequested) {}
        finally {
            listener.Stop();
            await Task.WhenAll(clients);
        }
    }
    async Task Handle(TcpClient socket) {
        using(socket)
        using(var limits=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) {
            var stream=socket.GetStream();
            limits.CancelAfter(TimeSpan.FromSeconds(4));
            var token=limits.Token;
            async Task Reply(int code,string mime,string text) {
                var body=Encoding.UTF8.GetBytes(text);
                var reason=code==200?"OK":code==400?"Bad Request":code==404?"Not Found":code==413?"Payload Too Large":"Transfer Failed";
                var headers=Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {reason}\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nContent-Type: {mime}\r\nContent-Length: {body.Length}\r\n\r\n");
                await stream.WriteAsync(headers,token);
                await stream.WriteAsync(body,token);
            }
            try {
                using var head=new MemoryStream();
                byte[] byteBuffer=new byte[1];
                int end=0;
                while(head.Length<8192 && await stream.ReadAsync(byteBuffer,token)>0) {
                    var value=byteBuffer[0];
                    head.WriteByte(value);
                    end=(end,value) switch {(0,13)=>1,(1,10)=>2,(2,13)=>3,(3,10)=>4,(_,13)=>1,_=>0};
                    if(end==4)break;
                }
                if(end!=4)return;
                string[] lines=Encoding.ASCII.GetString(head.ToArray()).Split("\r\n");
                var request=lines[0].Split(' ');
                if(request.Length<3)return;
                string Header(string name)=>lines.Skip(1).FirstOrDefault(line=>line.StartsWith(name+":",StringComparison.OrdinalIgnoreCase))?.Split(':',2)[1].Trim();
                string path=request[1].Split('?')[0], root="/"+key+"/";
                if(Header("Host")!=Link.Authority || !path.StartsWith(root,StringComparison.Ordinal)) {
                    await Reply(404,"text/plain","Not Found");return;
                }
                if(request[0]=="GET"&&path==root) {
                    await Reply(200,"text/html; charset=utf-8",File.ReadAllText(Storage.PathFor("assets/transfer.html")));return;
                }
                if(request[0]=="GET"&&path==root+"apps") {
                    await Reply(200,"application/json",JsonSerializer.Serialize(applications.Values.OrderBy(x=>x.Name)));return;
                }
                if(request[0]!="POST"){await Reply(404,"text/plain","Not Found");return;}
                if(Header("Origin") is string origin&&origin!=Link.GetLeftPart(UriPartial.Authority)) {
                    await Reply(400,"text/plain","Invalid origin");return;
                }
                limits.CancelAfter(TimeSpan.FromMinutes(15));
                if(path.StartsWith(root+"app/",StringComparison.Ordinal)) {
                    if(!applications.TryGetValue(path[(root.Length+4)..],out var app)){await Reply(404,"text/plain","App not found");return;}
                    await PhoneTransfer.ExportApp(phone,app,destination,token);
                } else if(path==root+"file") {
                    if(!long.TryParse(Header("Content-Length"),out long length)||length<0||length>MaxFileBytes) {
                        await Reply(413,"text/plain","Invalid file size");return;
                    }
                    var filename=Uri.UnescapeDataString(Header("X-File-Name")??"");
                    if(filename.Length is 0 or >180||filename is "." or ".."||filename.EndsWith('.')||filename.EndsWith(' ')||
                       filename.IndexOfAny(Path.GetInvalidFileNameChars())>=0||filename.Contains('/')||filename.Contains('\\')||
                       Regex.IsMatch(filename,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])([.]|$)",RegexOptions.IgnoreCase)) {
                        await Reply(400,"text/plain","Invalid file name");return;
                    }
                    if(string.Equals(Header("Expect"),"100-continue",StringComparison.OrdinalIgnoreCase))
                        await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(),token);
                    await Save(stream,filename,length,token);
                } else {await Reply(404,"text/plain","Not Found");return;}
                await Reply(200,"text/plain","ذخیره شد");
            } catch(OperationCanceledException) {}
              catch(Exception e) when(e is IOException or SocketException or UnauthorizedAccessException or ArgumentException) {
                Storage.Log("Phone transfer: "+e.GetType().Name);
                try {await Reply(500,"text/plain","ذخیره انجام نشد.");} catch(Exception) {}
            }
        }
    }
    async Task Save(NetworkStream stream,string name,long remaining,CancellationToken token) {
        string final=Path.Combine(destination,name);
        string temporary=Path.Combine(destination,".usbmirror-"+Guid.NewGuid().ToString("N")+".partial");
        try {
            await using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,262144,true)) {
                byte[] buffer=new byte[262144];
                using var idle=CancellationTokenSource.CreateLinkedTokenSource(token);
                while(remaining>0) {
                    idle.CancelAfter(TimeSpan.FromSeconds(25));
                    int read=await stream.ReadAsync(buffer.AsMemory(0,(int)Math.Min(remaining,buffer.Length)),idle.Token);
                    if(read==0) throw new IOException("Incomplete transfer");
                    await file.WriteAsync(buffer.AsMemory(0,read),token);
                    remaining-=read;
                }
            }
            for(int n=1;;n++) {
                try {File.Move(temporary,final);break;}
                catch(IOException) when(File.Exists(final)&&n<=1000) {
                    final=Path.Combine(destination,Path.GetFileNameWithoutExtension(name)+" ("+n+")"+Path.GetExtension(name));
                }
            }
        } finally {if(File.Exists(temporary))File.Delete(temporary);}
    }
    public async ValueTask DisposeAsync() {
        if(disposed)return;
        disposed=true;
        stop.Cancel();
        listener.Stop();
        await server;
        if(mapped)try {await Adb.Run(default,"-s",phone.Id,"reverse","--remove",port);} catch(Exception e) {Storage.Log("Transfer cleanup: "+e.GetType().Name);}
        stop.Dispose();
    }
}
