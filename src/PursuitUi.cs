using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private static readonly Color Line=Ink.Line, Good=Ink.Good;
    private static Color AccentText { get { return Ink.AccentLit; } }
    private static Color AccentDim { get { return Ink.AccentDim; } }

    // The game's icons are not in the public source. There they come from the player's own game
    // (GameArt); a button without its picture shows text only.
    private static bool HasIcon(string key) { return HasResource("icon."+key+".png")||GameArt.Has(key); }

    // What fills each icon in again when the player's game folder is chosen while the app is open.
    private static readonly Dictionary<Control,Action> iconUsers=new Dictionary<Control,Action>();

    private static void UseIcon(Control user,Action fill,Action release)
    {
        if(!iconUsers.ContainsKey(user))user.Disposed+=(s,e)=>{iconUsers.Remove(user);release();};
        iconUsers[user]=fill;
        fill();
    }

    private static void RefreshIcons()
    {
        foreach(var icon in nativeIcons.Values)icon.Dispose();
        nativeIcons.Clear();
        foreach(var fill in iconUsers.Values.ToArray())fill();
    }

    private static void GiveIcon(Button button,string key,int size)
    {
        UseIcon(button,()=>{
            if(!HasIcon(key))return;
            var old=button.Image;
            button.Image=NativeIcon(key,size);
            if(old!=null)old.Dispose();
        },()=>{if(button.Image!=null)button.Image.Dispose();});
    }

    // Icons an owner-drawn list paints itself, by key.
    private static Dictionary<string,Bitmap> ListIcons(ListBox list,int size,int tallest,params string[] keys)
    {
        var icons=new Dictionary<string,Bitmap>();
        Action release=()=>{foreach(var icon in icons.Values)icon.Dispose();icons.Clear();};
        UseIcon(list,()=>{
            release();
            foreach(string key in keys)icons.Add(key,NativeIcon(key,size,tallest));
            list.Invalidate();
        },release);
        return icons;
    }

    private static void RefreshPrimaryButtons(Control root)
    {
        foreach(Control child in root.Controls)
        {
            var button=child as EditorButton;
            if(button!=null&&object.Equals(button.Tag,true))
            {
                button.BackColor=Ink.Accent;
                button.FlatAppearance.MouseOverBackColor=Ink.AccentLit;
            }
            RefreshPrimaryButtons(child);
        }
    }

    private static PictureBox IconPicture(string key,int size)
    {
        var image=new PictureBox{Size=new Size(size,size),SizeMode=PictureBoxSizeMode.CenterImage,
            BackColor=Color.Transparent};
        UseIcon(image,()=>{var old=image.Image;image.Image=NativeIcon(key,size);if(old!=null)old.Dispose();},
            ()=>image.Image.Dispose());
        return image;
    }

    private static readonly Dictionary<string,Bitmap> nativeIcons=new Dictionary<string,Bitmap>();
    // tallest: limit on the drawn height, for list rows that are lower than the icon is wide.
    private static Bitmap NativeIcon(string key,int size,int tallest=int.MaxValue)
    {
        string cacheKey=key+":"+size+":"+tallest;
        Bitmap icon;
        if(!nativeIcons.TryGetValue(cacheKey,out icon))
        {
            icon=CreateNativeIcon(key,size,tallest);
            nativeIcons.Add(cacheKey,icon);
        }
        return (Bitmap)icon.Clone();
    }

    private static Bitmap CreateNativeIcon(string key,int size,int tallest)
    {
        if(!HasIcon(key))return GameIcons.Placeholder(size);
        using(var stream=Resource("icon."+key+".png")??GameArt.Open(key))
        using(var source=new Bitmap(stream))
        {
            int left=source.Width,top=source.Height,right=0,bottom=0;
            for(int y=0;y<source.Height;y++)
                for(int x=0;x<source.Width;x++)
                {
                    var color=source.GetPixel(x,y);
                    if(color.A<32)continue;
                    left=Math.Min(left,x);top=Math.Min(top,y);
                    right=Math.Max(right,x+1);bottom=Math.Max(bottom,y+1);
                }
            if(right<=left||bottom<=top)throw new InvalidDataException("Boş oyun ikonu: "+key);
            var crop=Rectangle.FromLTRB(left,top,right,bottom);
            float scale=Math.Min((float)(size-2)/Math.Max(crop.Width,crop.Height),(float)tallest/crop.Height);
            int width=Math.Max(1,(int)Math.Round(crop.Width*scale)),height=Math.Max(1,(int)Math.Round(crop.Height*scale));
            var image=new Bitmap(size,size,PixelFormat.Format32bppArgb);
            using(var g=Graphics.FromImage(image))
            using(var attributes=new ImageAttributes())
            {
                g.CompositingMode=CompositingMode.SourceCopy;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source,new Rectangle((size-width)/2,(size-height)/2,width,height),
                    crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,attributes);
            }
            // Bring out the icon against Pursuit Lab's asphalt while retaining the original shading.
            for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                {
                    var color=image.GetPixel(x,y);
                    if(color.A==0)continue;
                    int tone=(77*color.R+150*color.G+29*color.B+128)/256;
                    tone=188+tone*67/255;
                    image.SetPixel(x,y,Color.FromArgb(Math.Min(255,color.A*6/5),tone,tone,tone));
                }
            return image;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr handle,string name,string id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr value,string text);

    private static void SetSearchCue(TextBox field,string text)
    {
        GameIcons.MarkSearch(field);
        Action apply=()=>SendMessage(field.Handle,0x1501,IntPtr.Zero,text);
        field.HandleCreated+=(s,e)=>apply();
        if(field.IsHandleCreated)apply();
    }

    private static void StyleDetailsTable(ListView table)
    {
        table.OwnerDraw=true;
        table.DrawColumnHeader+=(s,e)=>{
            using(var fill=new SolidBrush(Ink.Sunken))e.Graphics.FillRectangle(fill,e.Bounds);
            TextRenderer.DrawText(e.Graphics,e.Header.Text,Ink.Face(9,true),Rectangle.Inflate(e.Bounds,-8,0),Muted,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        table.DrawSubItem+=(s,e)=>{
            bool selected=e.Item.Selected;
            using(var fill=new SolidBrush(selected?AccentDim:e.ItemIndex%2==0?Field:Card))
                e.Graphics.FillRectangle(fill,e.Bounds);
            TextRenderer.DrawText(e.Graphics,e.SubItem.Text,table.Font,Rectangle.Inflate(e.Bounds,-8,0),TextColor,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
    }

    private static Label ListPlaceholder()
    {
        return new Label{AutoSize=false,TextAlign=ContentAlignment.MiddleCenter,
            BackColor=Ink.Sunken,ForeColor=Muted,Font=Ink.Face(10,false),UseMnemonic=false};
    }

    private static int ColorRef(Color c){return c.R|(c.G<<8)|(c.B<<16);}
    private static void BindWindowChrome(Control control)
    {
        if(control is SaveWindow)return;
        control.HandleCreated+=(s,e)=>ApplyNativeTheme(control);
        control.ControlAdded+=(s,e)=>BindWindowChrome(e.Control);
        if(control.IsHandleCreated)ApplyNativeTheme(control);
        foreach(Control child in control.Controls)BindWindowChrome(child);
    }

    private static void ApplyNativeTheme(Control control)
    {
        try
        {
            var window=control as Form;
            if(window!=null&&window.TopLevel)
            {
                int dark=1,caption=ColorRef(Canvas),border=ColorRef(Line),text=ColorRef(Muted);
                if(DwmSetWindowAttribute(window.Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(window.Handle,19,ref dark,4);
                DwmSetWindowAttribute(window.Handle,35,ref caption,4);
                DwmSetWindowAttribute(window.Handle,36,ref text,4);
                DwmSetWindowAttribute(window.Handle,34,ref border,4);
            }
            else if(control is ListBox||control is ListView||control is ComboBox||control is TextBoxBase||
                control is ScrollableControl&&((ScrollableControl)control).AutoScroll)
                SetWindowTheme(control.Handle,"DarkMode_Explorer",null);
        }
        catch(DllNotFoundException){}
        catch(EntryPointNotFoundException){}
    }

    private sealed class DarkCheckBox : CheckBox
    {
        // 0 = empty, 1 = filled; ticking fills the box and fades the mark in (160 ms).
        private float filled=-1f;

        internal DarkCheckBox()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            float to=Checked?1f:0f;
            if(filled<0f||!StudioMotion.Enabled||!Visible||!IsHandleCreated){Motion.Finish(this);filled=to;}
            else
            {
                float from=filled;
                Motion.Finish(this);
                Motion.Run(this,0,160,Motion.OutCubic,t=>{filled=from+(to-from)*t;if(!IsDisposed)Invalidate();},null);
            }
            base.OnCheckedChanged(e);
        }

        protected override void Dispose(bool disposing){if(disposing)Motion.Finish(this);base.Dispose(disposing);}

        public override Size GetPreferredSize(Size proposedSize)
        {
            var label=TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.NoPadding);
            return new Size(label.Width+26,Math.Max(20,label.Height+4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Parent==null?Card:Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var glyph=new Rectangle(1,(Height-14)/2,14,14);
            float amount=filled<0f?(Checked?1f:0f):filled;
            using(var shape=EditorCard.Round(glyph,3))
            using(var fill=new SolidBrush(Enabled?Ink.Mix(Ink.Sunken,Blue,amount):Ink.Sunken))
            using(var edge=new Pen(Focused&&ShowFocusCues?AccentText:Enabled?Line:Ink.LineSoft))
            {
                g.FillPath(fill,shape);
                g.DrawPath(edge,shape);
            }
            if(amount>0.01f)
                using(var check=new Pen(Ink.Alpha(Enabled?Ink.OnAccent:Muted,amount),1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                    g.DrawLines(check,new[]{new Point(4,glyph.Top+7),new Point(7,glyph.Top+10),new Point(12,glyph.Top+4)});
            TextRenderer.DrawText(g,Text,Font,new Rectangle(22,0,Math.Max(0,Width-22),Height),
                Enabled?TextColor:Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1));
        }
    }

}
