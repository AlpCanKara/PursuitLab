using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private ListBox inbox;
    private ComboBox inboxFilter;
    private Label inboxCount,inboxHint,noInboxRows;
    private Button toggleMessage,readAll,viewMessage;
    private SmsLanguage smsLanguage;
    private string smsLanguageFile;
    private bool syncingInbox;

    private void BuildInboxSection(Panel page)
    {
        var card=new EditorCard { BackColor=Card, Corner=10,Size=new Size(846,333)};
        Put(page,card,24,PageContentTop);
        inboxCount=Caption("",AccentText,bold);
        inboxHint=Caption("",Muted,regular);
        Put(card,inboxCount,19,17);
        Put(card,inboxHint,21,48);
        var load=ActionButton("Oyun kataloğu aç…",168,ChooseCareerCatalog);
        GiveIcon(load,"open",18);
        Put(card,load,651,11);
        inboxFilter=new ComboBox{AccessibleName="Mesaj filtresi"};
        SetupChoice(inboxFilter,205);
        inboxFilter.Items.AddRange(new object[]{"Tüm mesajlar","Okunmamış","Okunmuş"});
        inboxFilter.SelectedIndex=0;
        Put(card,inboxFilter,21,77);
        inbox=new ListBox{Size=new Size(802,161),BackColor=Field,ForeColor=TextColor,IntegralHeight=false,BorderStyle=BorderStyle.None,
            DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=27,AccessibleName="SMS kutusu"};
        var glyphs=ListIcons(inbox,24,int.MaxValue,"mail");
        inbox.DrawItem+=(s,e)=>{
            if(e.Index<0)return;
            var item=(SmsInbox.Message)inbox.Items[e.Index];
            var bounds=e.Bounds;
            using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?AccentDim:e.Index%2==0?Field:Card))
                e.Graphics.FillRectangle(brush,bounds);
            var glyph=glyphs["mail"];
            e.Graphics.DrawImageUnscaled(glyph,bounds.X+9,bounds.Y+(bounds.Height-glyph.Height)/2);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics,item.Title,item.Unread?bold:regular,
                new Rectangle(bounds.X+45,bounds.Y,bounds.Width-221,bounds.Height),TextColor,flags);
            string state=item.Actioned?"İşlendi":item.Read?"Okundu":"Okunmadı";
            TextRenderer.DrawText(e.Graphics,state,regular,
                new Rectangle(bounds.Right-161,bounds.Y,146,bounds.Height),item.Unread?AccentText:Muted,flags|TextFormatFlags.Right);
            if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
        };
        Put(card,inbox,21,111);
        noInboxRows=ListPlaceholder();
        Put(card,noInboxRows,21,111);
        noInboxRows.BringToFront();
        toggleMessage=ActionButton("Okundu işaretle",191,()=>{
            var message=inbox.SelectedItem as SmsInbox.Message;
            if(message==null)return;
            working.ApplyCareerData(SmsInbox.SetRead(working.Career,careerCatalog.SmsNames,message.Index,!message.Read));
            RefreshAfterInboxEdit();
        },true);
        readAll=ActionButton("Tümünü okundu işaretle",211,()=>{
            working.ApplyCareerData(SmsInbox.SetRead(working.Career,careerCatalog.SmsNames,null,true));
            RefreshState();
        });
        Put(card,toggleMessage,21,284);
        Put(card,readAll,225,284);
        viewMessage=ActionButton("Mesajı aç…",144,OpenSmsMessage);
        Put(card,viewMessage,449,284);
        var language=ActionButton("Dil dosyası…",146,ChooseSmsLanguage);
        Put(card,language,605,284);
        inbox.DoubleClick+=(s,e)=>Run(OpenSmsMessage);
        inbox.KeyDown+=(s,e)=>{
            if(e.KeyCode==Keys.Enter&&viewMessage.Enabled){e.SuppressKeyPress=true;Run(OpenSmsMessage);}
        };
        inboxFilter.SelectedIndexChanged+=(s,e)=>{if(!syncingInbox)RefreshInbox(false);};
        inbox.SelectedIndexChanged+=(s,e)=>{if(!syncingInbox)SyncSmsButton();};
        Action layout=()=>{
            card.Width=Math.Max(846,page.ClientSize.Width-48);
            inbox.Width=card.Width-44;
            noInboxRows.Bounds=inbox.Bounds;
            load.Left=card.Width-load.Width-23;
        };
        page.SizeChanged+=(s,e)=>layout();
        layout();
    }

    private void ChooseSmsLanguage()
    {
        using(var picker=new OpenFileDialog{Title="Underground 2 · LANGUAGES dil dosyasını seç",
            Filter="Oyun dil dosyaları|*.bin",CheckFileExists=true})
        {
            string game=careerCatalogFile??visualCatalogFile;
            if(File.Exists(game))
            {
                string languages=Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(game)),"LANGUAGES");
                if(Directory.Exists(languages))picker.InitialDirectory=languages;
            }
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            smsLanguage=new SmsLanguage(picker.FileName);
            smsLanguageFile=RememberAsset(picker.FileName,"English.bin");
            RefreshInbox();
        }
    }

    private void OpenSmsMessage()
    {
        var message=inbox.SelectedItem as SmsInbox.Message;
        if(message==null||message.Key==null)return;
        if(smsLanguage==null)
        {
            ChooseSmsLanguage();
            if(smsLanguage==null)return;
        }
        string subject=smsLanguage.Lookup(message.Key,"_SUBJECT")??message.Title;
        string body=smsLanguage.Lookup(message.Key,"_BODY");
        using(var dialog=PanelDialog("Oyun mesajı",650,370))
        {
            var heading=Caption(subject,TextColor,subheading);
            heading.AutoSize=false;
            heading.Size=new Size(595,58);
            Put(dialog,heading,23,17);
            var messageText=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
                BackColor=Field,ForeColor=TextColor,Size=new Size(600,210),
                Text=body==null?"Bu mesajın metni seçili dil dosyasında bulunamadı.":body.Replace("\r\n","\n").Replace("\n",Environment.NewLine)};
            Put(dialog,messageText,23,82);
            var close=ActionButton("Kapat",112,()=>dialog.Close());
            close.DialogResult=DialogResult.Cancel;
            dialog.CancelButton=close;
            Put(dialog,close,511,314);
            dialog.ShowDialog(this);
        }
    }

    private void SyncSmsButton()
    {
        var item=inbox.SelectedItem as SmsInbox.Message;
        viewMessage.Enabled=item!=null&&item.Key!=null;
        toggleMessage.Enabled=Editable&&item!=null&&item.Editable;
        toggleMessage.Text=item!=null&&item.Read?"Okunmadı işaretle":"Okundu işaretle";
        toggleMessage.AccessibleName=toggleMessage.Text;
        toggleMessage.Invalidate();
    }

    private void RefreshAfterInboxEdit()
    {
        RefreshDraftState();
        RefreshOverviewProgress();
        RefreshInbox();
    }

    private void RefreshInbox(bool preserveScroll=true)
    {
        if(inbox==null)return;
        var selected=preserveScroll?inbox.SelectedItem as SmsInbox.Message:null;
        int top=preserveScroll?inbox.TopIndex:0;
        syncingInbox=true;
        inbox.BeginUpdate();
        try
        {
            inbox.Items.Clear();
            readAll.Enabled=false;
            inboxFilter.Enabled=working!=null;
            inboxCount.Text="Kariyer kaydını aç";
            inboxHint.Text="";
            if(working==null)return;
            try
            {
                var messages=SmsInbox.Read(working.Career,careerCatalog==null?null:careerCatalog.SmsNames);
                inboxCount.Text=messages.Length+" mesaj   ·   "+messages.Count(item=>item.Unread)+" okunmamış";
                if(careerCatalog==null)inboxHint.Text="Mesaj adları ve düzenleme için GLOBALB.BUN dosyasını aç.";
                if(smsLanguage!=null)
                {
                    inboxHint.Text="Mesaj dili  ·  "+Path.GetFileName(smsLanguageFile);
                    foreach(var message in messages)message.Title=smsLanguage.Lookup(message.Key,"_SUBJECT")??message.Title;
                }
                var shown=messages.Where(item=>inboxFilter.SelectedIndex==0||
                    (inboxFilter.SelectedIndex==1?item.Unread:!item.Unread)).Reverse().ToArray();
                inbox.Items.AddRange(shown.Cast<object>().ToArray());
                if(selected!=null)inbox.SelectedItem=shown.FirstOrDefault(item=>item.Index==selected.Index);
                if(inbox.SelectedIndex<0&&shown.Length>0)inbox.SelectedIndex=Math.Min(top,shown.Length-1);
                if(shown.Length>0)inbox.TopIndex=Math.Min(top,shown.Length-1);
                readAll.Enabled=Editable&&messages.Any(item=>item.Unread&&item.Editable);
            }
            catch(InvalidDataException error){inboxHint.Text=error.Message;}
        }
        finally
        {
            syncingInbox=false;
            inbox.EndUpdate();
            noInboxRows.Text=inboxFilter.SelectedIndex==1?"Okunmamış mesaj yok.":
                inboxFilter.SelectedIndex==2?"Okunmuş mesaj yok.":"Bu kayıtta görüntülenecek mesaj yok.";
            noInboxRows.Visible=inbox.Items.Count==0;
            SyncSmsButton();
        }
    }

    private void AddInboxReview(UndergroundSave before,UndergroundSave after,List<string> lines)
    {
        try
        {
            var a=SmsInbox.Read(before.Career,null);
            var b=SmsInbox.Read(after.Career,null);
            int changed=a.Zip(b,(old,next)=>old.Read!=next.Read).Count(value=>value);
            if(changed>0)lines.Add(changed+" mesajın okunma durumu değişti");
        }
        catch(InvalidDataException){}
    }
}
