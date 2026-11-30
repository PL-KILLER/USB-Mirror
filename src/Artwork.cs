using System.Drawing.Drawing2D;
using System.Globalization;
using System.Xml.Linq;

static class Artwork {
    public static Bitmap ToolbarIcon(string name) {
        var xml=XDocument.Load(Storage.PathFor("assets/toolbar.svg"));
        var symbol=xml.Descendants().First(x=>(string)x.Attribute("id")==name);
        var image=new Bitmap(20,20);
        using var graphics=Graphics.FromImage(image);
        graphics.SmoothingMode=SmoothingMode.AntiAlias;
        graphics.ScaleTransform(20f/24,20f/24);
        using var pen=new Pen(Color.FromArgb(157,193,255),1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        foreach(var item in symbol.Elements()) {
            float N(string key)=>float.Parse(item.Attribute(key)!.Value,CultureInfo.InvariantCulture);
            if(item.Name.LocalName=="rect") graphics.DrawRectangle(pen,N("x"),N("y"),N("width"),N("height"));
            else if(item.Name.LocalName=="circle") graphics.DrawEllipse(pen,N("cx")-N("r"),N("cy")-N("r"),2*N("r"),2*N("r"));
            else {
                var points=item.Attribute("points")!.Value.Split(' ').Select(pair=>pair.Split(',')).Select(p=>new PointF(float.Parse(p[0],CultureInfo.InvariantCulture),float.Parse(p[1],CultureInfo.InvariantCulture))).ToArray();
                graphics.DrawLines(pen,points);
            }
        }
        return image;
    }
}
