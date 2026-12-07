using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using NAudio.Wave;

sealed class PcAudio : IAsyncDisposable {
    readonly Phone phone;
    readonly TcpListener server=new(IPAddress.Loopback,0);
    readonly CancellationTokenSource stop=new();
    readonly string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(18));
    readonly WasapiLoopbackCapture capture=new();
    readonly Channel<byte[]> audio=Channel.CreateBounded<byte[]>(new BoundedChannelOptions(12){FullMode=BoundedChannelFullMode.DropOldest});
    Task serving=Task.CompletedTask;
    string port;
    bool mapped,disposed;
    public string ActiveEndpoint=>!disposed&&mapped&&!serving.IsCompleted?"127.0.0.1:"+port[4..]:null;
    public string DeviceId=>phone.Id;
    public PcAudio(Phone phone){this.phone=phone;}

    public async Task Start(CancellationToken token) {
        if(capture.WaveFormat.BitsPerSample!=32)
            throw new IOException("خروجی صوتی فعلی ویندوز، قالب ۳۲ بیتی موردنیاز را ندارد.");
        server.Start();
        port="tcp:"+((IPEndPoint)server.LocalEndpoint).Port;
        await Adb.Run(token,"-s",phone.Id,"reverse","--no-rebind",port,port);
        mapped=true;
        capture.DataAvailable+=(_,e)=>{if(e.BytesRecorded>0) audio.Writer.TryWrite(e.Buffer.AsSpan(0,e.BytesRecorded).ToArray());};
        capture.StartRecording();
        serving=Serve();
        string url="http://127.0.0.1:"+port[4..]+"/"+key;
        await Adb.Run(token,"-s",phone.Id,"shell","am","start","-a","android.intent.action.VIEW","-d",url);
    }
    async Task Serve() {
        try {
            while(!stop.IsCancellationRequested) {
                var client=await server.AcceptTcpClientAsync(stop.Token);
                await Handle(client);
            }
        } catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
          catch(SocketException) when(stop.IsCancellationRequested) {}
    }
    async Task Handle(TcpClient client) {
        using(client) {
            var stream=client.GetStream();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            try {
                byte[] buffer=new byte[1];
                var request=new StringBuilder();
                while(request.Length<8192 && await stream.ReadAsync(buffer,timeout.Token)>0) {
                    request.Append((char)buffer[0]);
                    if(request.Length>=4&&request.ToString(request.Length-4,4)=="\r\n\r\n") break;
                }
                string route=request.ToString().Split(' ').ElementAtOrDefault(1);
                if(route=="/"+key) {
                    string page=File.ReadAllText(Storage.PathFor("assets/receiver.html"))
                        .Replace("__RATE__",capture.WaveFormat.SampleRate.ToString())
                        .Replace("__CHANNELS__",capture.WaveFormat.Channels.ToString());
                    byte[] content=Encoding.UTF8.GetBytes(page);
                    await Header("text/html; charset=utf-8","Content-Length: "+content.Length+"\r\n");
                    await stream.WriteAsync(content,timeout.Token);
                } else if(route=="/"+key+"/pcm") {
                    await Header("application/octet-stream","");
                    while(audio.Reader.TryRead(out _)) {}
                    await foreach(var data in audio.Reader.ReadAllAsync(stop.Token)) {
                        using var write=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                        write.CancelAfter(TimeSpan.FromSeconds(3));
                        await stream.WriteAsync(data,write.Token);
                    }
                } else {
                    await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"u8.ToArray(),timeout.Token);
                }
            } catch(Exception e) when(e is IOException or OperationCanceledException or SocketException) {}
            async Task Header(string type,string rest)=>await stream.WriteAsync(Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Type: "+type+"\r\n"+rest+"\r\n"),timeout.Token);
        }
    }
    public async ValueTask DisposeAsync() {
        if(disposed) return;
        disposed=true;
        stop.Cancel();
        server.Stop();
        capture.Dispose();
        await serving;
        if(mapped) try {await Adb.Run(CancellationToken.None,"-s",phone.Id,"reverse","--remove",port);} catch(Exception e) {Storage.Log("Audio cleanup: "+e.GetType().Name);}
        stop.Dispose();
    }
}
