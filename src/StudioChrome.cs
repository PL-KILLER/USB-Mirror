using System.Drawing.Drawing2D;

sealed class StudioButton : Button {
    readonly bool primary;
    bool hover, pressed;
    public StudioButton(bool primary) {
        this.primary=primary;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        Padding=new Padding(10,0,10,0);
        AutoSize=true;
        MinimumSize=new Size(62,38);
        Margin=new Padding(3,4,3,4);
        Cursor=Cursors.Hand;
        RightToLeft=RightToLeft.Yes;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        g.Clear(Parent?.BackColor??Color.Black);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var area=new RectangleF(1,1,Width-3,Height-3);
        using var path=new GraphicsPath();
        path.AddRoundedRectangle(area,new SizeF(8,8));
        Color top=primary?Color.FromArgb(19,92,209):Color.FromArgb(27,39,60);
        Color bottom=primary?Color.FromArgb(6,46,122):Color.FromArgb(11,18,31);
        if(hover&&Enabled) top=Color.FromArgb(32,73,133);
        if(pressed) top=bottom;
        using var brush=new LinearGradientBrush(area,top,bottom,90);
        using var border=new Pen(Focused?Color.FromArgb(92,211,255):(primary?Color.FromArgb(70,111,180):Color.FromArgb(51,70,98)));
        g.FillPath(brush,path);
        g.DrawPath(border,path);
        var text=new Rectangle(8,0,Width-16,Height);
        if(Image!=null) {
            int size=Math.Min(22,Image.Width);
            g.DrawImage(Image,Width-size-9,(Height-size)/2,size,size);
            text.Width-=size+7;
        }
        TextRenderer.DrawText(g,Text,Font,text,Enabled?Color.FromArgb(235,243,255):Color.FromArgb(124,142,167),
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.RightToLeft);
    }
}
sealed class VideoSurface : Panel {
    public VideoSurface(){DoubleBuffered=true;BackColor=Color.FromArgb(3,6,12);}
    protected override void OnPaintBackground(PaintEventArgs e) {
        base.OnPaintBackground(e);
        if(Width<4||Height<4) return;
        using var shape=new GraphicsPath();
        shape.AddEllipse(new Rectangle(-Width/3,-Height/2,Width*4/3,Height*2));
        using var glow=new PathGradientBrush(shape){
            CenterColor=Color.FromArgb(18,44,87),SurroundColors=[BackColor]
        };
        e.Graphics.FillPath(glow,shape);
        using var rim=new Pen(Color.FromArgb(45,77,123));
        e.Graphics.DrawRectangle(rim,0,0,Width-1,Height-1);
    }
}
