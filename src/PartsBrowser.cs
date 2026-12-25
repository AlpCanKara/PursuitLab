using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private VisualCatalog visualCatalog;
    private string visualCatalogFile;

    private static byte[] ReadBun(string path)
    {
        const int limit=64*1024*1024;
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            if(file.Length<8 || file.Length>limit) throw new InvalidDataException("GLOBALB.BUN dosya boyutu desteklenmiyor.");
            byte[] bytes=new byte[(int)file.Length];
            int offset=0;
            while(offset<bytes.Length)
            {
                int length=file.Read(bytes,offset,bytes.Length-offset);
                if(length==0) throw new EndOfStreamException("GLOBALB.BUN tamamlanmadan dosya bitti.");
                offset+=length;
            }
            return bytes;
        }
    }

    private VisualCatalog ReadCatalog(string path)
    {
        byte[] data=ReadBun(path);
        var catalog=new VisualCatalog(data,Resource("visual-slots.tsv"));
        try { careerCatalog=new CareerCatalog(data); careerCatalogFile=path; }
        catch(InvalidDataException) {}
        return catalog;
    }

    private void OpenPartsCatalog()
    {
        int slot=visualTarget.SelectedIndex;
        if(!ReadyCar(slot)) return;
        uint model=working.Model(slot);
        using(var dialog=PanelDialog("Parça kataloğu",802,570))
        {
            Put(dialog,Caption("Görsel parça kataloğu",TextColor,subheading),21,17);
            Put(dialog,Caption(ModelName(model)+"   ·   Yuva "+(slot+1),AccentText,bold),24,53);
            var context=Caption("",Muted,regular);
            context.AutoSize=false;
            context.AutoEllipsis=true;
            context.Size=new Size(738,22);
            Put(dialog,context,24,83);
            var group=new ComboBox { AccessibleName="Parça grubu" };
            var positions=new ComboBox { AccessibleName="Parça yuvası" };
            SetupChoice(group,204);
            SetupChoice(positions,297);
            Put(dialog,Caption("Kategori",Muted,bold),24,117);
            Put(dialog,Caption("Parça yuvası",Muted,bold),242,117);
            Put(dialog,group,24,142);
            Put(dialog,positions,242,142);
            var search=new TextBox { Width=202, BackColor=Field, ForeColor=TextColor, AccessibleName="Parça ara" };
            Put(dialog,Caption("Parça ara",Muted,bold),557,117);
            SetSearchCue(search,search.AccessibleName);
            Put(dialog,search,557,146);
            uint installedHash=0;
            var choices=new ListBox { Size=new Size(498,260), BackColor=Field, ForeColor=TextColor,
                IntegralHeight=false, BorderStyle=BorderStyle.None, DrawMode=DrawMode.OwnerDrawFixed, ItemHeight=26, AccessibleName="Uyumlu parçalar" };
            choices.DrawItem+=(sender,args)=>{
                if(args.Index<0) return;
                var part=(VisualCatalog.Part)choices.Items[args.Index];
                bool on=(args.State&DrawItemState.Selected)!=0;
                using(var background=new SolidBrush(on?AccentDim:args.Index%2==0?Field:Card)) args.Graphics.FillRectangle(background,args.Bounds);
                var color=part.Swatch;
                if(!color.IsEmpty)
                    using(var swatch=new SolidBrush(color)) args.Graphics.FillRectangle(swatch,args.Bounds.X+8,args.Bounds.Y+5,16,16);
                TextRenderer.DrawText(args.Graphics,part.ToString(),args.Font,
                    new Rectangle(args.Bounds.X+33,args.Bounds.Y,args.Bounds.Width-126,args.Bounds.Height),
                    TextColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                if(part.Hash==installedHash)TextRenderer.DrawText(args.Graphics,"TAKILI",bold,
                    new Rectangle(args.Bounds.Right-88,args.Bounds.Y,76,args.Bounds.Height),Good,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.Right|TextFormatFlags.NoPrefix);
            };
            Put(dialog,choices,24,191);
            var preview=new EditorCard{BackColor=Card,Size=new Size(224,260),Corner=10};
            Put(dialog,preview,538,191);
            Put(preview,Caption("Renk önizlemesi",TextColor,bold),13,13);
            Put(preview,Caption("Takılı",Muted,regular),13,53);
            Put(preview,Caption("Seçili",Muted,regular),13,145);
            var oldColor=new Panel{Size=new Size(196,56),BackColor=Field};
            var newColor=new Panel{Size=new Size(196,56),BackColor=Field};
            Put(preview,oldColor,13,77);
            Put(preview,newColor,13,169);
            var colorHint=Caption("",Muted,Ink.Face(9,false));
            Put(preview,colorHint,13,233);
            Color fitted=Color.Empty;
            var noParts=ListPlaceholder();
            noParts.Bounds=choices.Bounds;
            dialog.Controls.Add(noParts);
            noParts.BringToFront();
            var current=Caption("",Muted,regular);
            current.AutoSize=false;
            current.AutoEllipsis=true;
            current.Size=new Size(738,24);
            Put(dialog,current,24,473);
            Button apply=null;
            Action refreshButton=()=>{
                var position=positions.SelectedItem as VisualCatalog.Slot;
                var part=choices.SelectedItem as VisualCatalog.Part;
                apply.Enabled=position!=null && part!=null && working.ReadVisual(slot)[position.Index]!=part.Hash;
                Color candidate=part==null?Color.Empty:part.Swatch;
                oldColor.BackColor=fitted.IsEmpty?Field:fitted;
                newColor.BackColor=candidate.IsEmpty?Field:candidate;
                colorHint.Text=candidate.IsEmpty?"Bu parçada renk örneği yok.":
                    string.Format("#{0:X2}{1:X2}{2:X2}",candidate.R,candidate.G,candidate.B);
            };
            Action showParts=()=>{
                fitted=Color.Empty;
                choices.BeginUpdate();
                choices.Items.Clear();
                var position=positions.SelectedItem as VisualCatalog.Slot;
                if(position!=null && visualCatalog!=null)
                {
                    uint[] installed=working.ReadVisual(slot);
                    var options=visualCatalog.Selectable(model,position.Index).ToArray();
                    installedHash=installed[position.Index];
                    var used=options.FirstOrDefault(part=>part.Hash==installedHash);
                    fitted=used==null?Color.Empty:used.Swatch;
                    bool hidden=visualCatalog.Hidden(model,installed,position.Index);
                    current.Text=hidden?"Takılı parçalar bu yuvayı kapatıyor.":
                        "Takılı  ·  "+(used==null?(installed[position.Index]==0?"Boş":installed[position.Index].ToString("X8")):used.ToString());
                    if(!hidden)
                        choices.Items.AddRange(options.Where(part=>part.Name.Replace('_',' ').IndexOf(search.Text.Trim(),
                            StringComparison.CurrentCultureIgnoreCase)>=0).OrderBy(part=>part.Name).Cast<object>().ToArray());
                    if(used!=null && choices.Items.Contains(used)) choices.SelectedItem=used;
                }
                else current.Text="Uyumlu seçenekleri görmek için oyun kataloğunu aç.";
                choices.EndUpdate();
                noParts.Text=visualCatalog==null?"Oyun kataloğunu aç.":"Gösterilecek uyumlu parça yok.";
                noParts.Visible=choices.Items.Count==0;
                refreshButton();
            };
            Action showSlots=()=>{
                positions.Items.Clear();
                string selected=group.SelectedItem as string;
                if(selected!=null && visualCatalog!=null)
                    positions.Items.AddRange(visualCatalog.EditableSlots.Where(item=>item.Group==selected &&
                        visualCatalog.Selectable(model,item.Index).Any()).Cast<object>().ToArray());
                if(positions.Items.Count>0) positions.SelectedIndex=0;
                else showParts();
            };
            Action syncCatalog=()=>{
                group.Items.Clear();
                if(visualCatalog!=null)
                    group.Items.AddRange(visualCatalog.EditableSlots.Where(item=>visualCatalog.Selectable(model,item.Index).Any())
                        .Select(item=>item.Group).Distinct().Cast<object>().ToArray());
                context.Text=visualCatalog==null?"Oyun klasöründeki GLOBAL\u005cGLOBALB.BUN dosyasını seç.":
                    visualCatalog.PartCount.ToString("N0",CultureInfo.CurrentCulture)+" katalog kaydı  ·  "+Path.GetFileName(visualCatalogFile);
                if(group.Items.Count>0) group.SelectedIndex=0;
                else
                {
                    showSlots();
                    if(visualCatalog!=null) current.Text="Bu araç için katalogda uyumlu parça bulunamadı.";
                }
            };
            apply=ActionButton("Parçayı hazırla",173,()=>{
                var position=(VisualCatalog.Slot)positions.SelectedItem;
                var part=(VisualCatalog.Part)choices.SelectedItem;
                visualCatalog.Apply(working,slot,position.Index,part.Hash);
                RefreshState();
                showParts();
                current.Text="Hazırlandı  ·  "+part.ToString();
            },true);
            Put(dialog,apply,24,516);
            var load=ActionButton("Oyun kataloğu aç…",181,()=>{
                using(var picker=new OpenFileDialog { Title="Underground 2 parça kataloğu", CheckFileExists=true,
                    Filter="Underground 2 oyun kataloğu|GLOBALB.BUN|BUN dosyaları|*.bun" })
                {
                    if(!string.IsNullOrEmpty(visualCatalogFile)) picker.InitialDirectory=Path.GetDirectoryName(visualCatalogFile);
                    if(picker.ShowDialog(dialog)!=DialogResult.OK) return;
                    visualCatalog=ReadCatalog(picker.FileName);
                    visualCatalogFile=picker.FileName;
                    visualCatalogFile=RememberAsset(picker.FileName,"GLOBALB.BUN");
                    if(careerCatalogFile==picker.FileName)careerCatalogFile=visualCatalogFile;
                    RefreshSections();
                    syncCatalog();
                }
            });
            Put(dialog,load,217,516);
            var close=ActionButton("Kapat",116,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,646,516);
            group.SelectedIndexChanged+=(s,e)=>showSlots();
            positions.SelectedIndexChanged+=(s,e)=>showParts();
            search.TextChanged+=(s,e)=>showParts();
            choices.SelectedIndexChanged+=(s,e)=>refreshButton();
            syncCatalog();
            dialog.ShowDialog(this);
        }
    }
}
