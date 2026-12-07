using System.Text;
using System.Text.RegularExpressions;

record PhoneItem(string Name,string Path,bool Folder=false) {
    public override string ToString()=>Folder?"پوشه  ·  "+Name:Name;
}

static class PhoneTransfer {
    public const string Root="/sdcard";
    public static async Task<PhoneItem[]> List(Phone phone,string path,CancellationToken token) {
        string quoted="'"+(path+"/").Replace("'","'\''")+"'";
        async Task<string[]> Find(string type) {
            var bytes=await Adb.Run(token,"-s",phone.Id,"shell",
                "find "+quoted+" -mindepth 1 -maxdepth 1 -type "+type+" -print0");
            return Encoding.UTF8.GetString(bytes).Split('\0',StringSplitOptions.RemoveEmptyEntries);
        }
        var directories=Find("d");
        var files=Find("f");
        await Task.WhenAll(directories,files);
        var prefix=path+"/";
        return directories.Result.Select(item=>(item,true)).Concat(files.Result.Select(item=>(item,false)))
            .Where(item=>item.Item1.StartsWith(prefix,StringComparison.Ordinal))
            .Select(item=>(Name:item.Item1[prefix.Length..].TrimStart('/'),Folder:item.Item2))
            .Where(item=>item.Name.Length>0&&!item.Name.Contains('/'))
            .Select(item=>new PhoneItem(item.Name,prefix+item.Name,item.Folder))
            .OrderByDescending(item=>item.Folder).ThenBy(item=>item.Name).ToArray();
    }
    public static async Task<PhoneItem[]> Apps(Phone phone,CancellationToken token) {
        var raw=Encoding.UTF8.GetString(await Adb.Run(token,"-s",phone.Id,"shell","pm","list","packages","-3"));
        return raw.Split('\n').Select(x=>x.Trim()).Where(x=>Regex.IsMatch(x,@"^package:[A-Za-z0-9._]+$"))
            .Select(x=>new PhoneItem(x[8..],x[8..])).OrderBy(x=>x.Name).ToArray();
    }
    public static async Task ExportApp(Phone phone,PhoneItem app,string folder,CancellationToken token) {
        var raw=Encoding.UTF8.GetString(await Adb.Run(token,"-s",phone.Id,"shell","pm","path",app.Path));
        var paths=raw.Split('\n').Select(x=>x.Trim())
            .Where(x=>x.StartsWith("package:/")&&x.EndsWith(".apk",StringComparison.Ordinal)).Select(x=>x[8..]).ToArray();
        if(paths.Length==0) throw new IOException("فایل نصب این برنامه پیدا نشد.");
        string destination=Path.Combine(folder,app.Name+"-"+Guid.NewGuid().ToString("N")[..8]);
        string pending=destination+".partial";
        Directory.CreateDirectory(pending);
        foreach(var path in paths) await Pull(phone,path,Path.Combine(pending,Path.GetFileName(path)),token);
        Directory.Move(pending,destination);
    }
    public static async Task Pull(Phone phone,string path,string destination,CancellationToken token) {
        string pending=destination+"."+Guid.NewGuid().ToString("N")+".partial";
        try {
            await Adb.RunFor(token,TimeSpan.FromMinutes(30),"-s",phone.Id,"pull",path,pending);
            File.Move(pending,destination,true);
        } finally { if(File.Exists(pending))File.Delete(pending); }
    }
}
