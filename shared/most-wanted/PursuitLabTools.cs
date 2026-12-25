using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

internal sealed partial class SaveWindow
{
    private void InitializeLabTools()
    {
        var integrity = Button(UiText.Get("Kayıt sağlığı / Checksums"), 237);
        Put(panels[3],integrity,24,258);
        integrity.Click += (s,e)=>Run(OpenIntegrity);
        var library = Button(UiText.Get("Bonus ve özel araç kütüphanesi"), 310);
        library.Name = "bonusLibrary";
        library.Height=43;
        library.BackColor=Ink.Accent; library.ForeColor=Ink.OnAccent;
        Put(panels[4],library,24,266);
        library.Click += (s,e)=>Run(OpenBonusLibrary);
        hints.SetToolTip(library,"BMW M3 Street, Corvette C6.R, özel sürümler ve karakter araçlarını incele.");
    }

    private void OpenIntegrity()
    {
        if(Selected==null) { Message(UiText.Get("Önce kontrol edilecek kaydı seç.")); return; }
        var original=LevelData.ReadShared(Selected.FilePath);
        var checks=SaveMoney.InspectIntegrity(original);
        using(var dialog=new Form {Text=UiText.Get("Pursuit Lab · Kayıt sağlığı"),Icon=Icon,ShowIcon=true,ClientSize=new Size(680,410),BackColor=Background,
            ForeColor=TextColor,Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false})
        {
            Put(dialog,Label(UiText.Get("KAYIT SAĞLIĞI"),TextColor,20,true),24,20);
            Put(dialog,Wrapped(UiText.Get("Dosya  ")+Path.GetFileName(Selected.FilePath)+"  ·  "+original.Length.ToString("N0")+UiText.Get(" bayt"),Muted,10,630,30),24,63);
            string[] names={"MD5","CRC 1",UiText.Get("Veri CRC"),"CRC 2"};
            for(int i=0;i<4;i++)
            {
                var card=new EditorCard {Width=148,Height=83,BackColor=Surface};
                Put(dialog,card,24+i*160,111);
                Put(card,Label(names[i],Muted,10,true),14,13);
                Put(card,Label(checks[i]?UiText.Get("DOĞRU"):UiText.Get("UYUŞMUYOR"),checks[i]?Green:Ink.Bad,11,true),14,43);
            }
            Put(dialog,Wrapped(UiText.Get("Bu kontroller dosyanın saklanan doğrulama değerleriyle içeriğini karşılaştırır. Kaydetme işlemi bu değerleri zaten yeniden hesaplar."),TextColor,11,624,65),24,216);
            Put(dialog,Wrapped(UiText.Get("Onarım yeni bir kopya üretir. Checksum düzeltmek, bozulmuş kariyer verisini kurtarmaz. Asıl kayıt aynı kalır."),Muted,10,624,55),24,285);
            var repair=Button(UiText.Get("Checksum düzeltilmiş kopya kaydet…"),350);
            repair.Enabled=checks.Any(value=>!value);
            Put(dialog,repair,24,357);
            repair.Click+=(s,e)=>Run(()=>{
                byte[] copy=(byte[])original.Clone(); SaveMoney.RefreshIntegrity(copy);
                using(var picker=new SaveFileDialog {Title=UiText.Get("Onarılmış kopyayı kaydet"),FileName=Selected.Name+"-checksum-fixed",OverwritePrompt=true})
                {
                    if(picker.ShowDialog(dialog)!=DialogResult.OK) return;
                    string path=Path.GetFullPath(picker.FileName);
                    if(string.Equals(path,Selected.FilePath,StringComparison.OrdinalIgnoreCase) || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new IOException(UiText.Get("Onarılmış kopya için tarayıcı depolaması dışında farklı bir dosya seç."));
                    File.WriteAllBytes(path,copy); Message(UiText.Get("Checksum düzeltilmiş kopya kaydedildi. Asıl kayıt korundu."),true);
                }
            });
            dialog.ShowDialog(DialogOwner);
        }
    }

    private static string BonusTitle(string resourceName)
    {
        return resourceName.Substring(6).Replace("car_build_snapshot_", "").Replace(".json", "")
            .Replace('_', ' ').Replace("(", " (");
    }

    private void OpenBonusLibrary()
    {
        var openedSnapshot = snapshot;
        var library = Assembly.GetExecutingAssembly();
        var templates = library.GetManifestResourceNames().Where(name => name.StartsWith("bonus.", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal).ToDictionary(name => name, name => {
                using (var stream = library.GetManifestResourceStream(name))
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
            });
        var selection = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

        using (var dialog = new Form {
            Text = UiText.Get("Pursuit Lab · Özel araç garajı"), Icon = Icon, ShowIcon = true,
            ClientSize = new Size(920, 640), BackColor = Background, ForeColor = TextColor,
            Font = Font, StartPosition = FormStartPosition.CenterParent, MinimumSize = new Size(850, 550)
        })
        {
            Put(dialog, Label(UiText.Get("ROCKPORT  /  GARAJ ENVANTERİ"), Accent, 9, true), 24, 17);
            Put(dialog, Label(UiText.Get("Bonus ve özel araçlar"), TextColor, 25, true), 23, 42);
            Put(dialog, Label(UiText.Get("Kutuları işaretle, hedefi seç ve araçları birlikte hazırla."), Muted, 10), 26, 91);
            var destination = new ComboBox();
            StyleCombo(destination, 222);
            destination.Items.AddRange(new object[] { UiText.Get("Kariyer garajı"), UiText.Get("Arabalarım") });
            destination.SelectedIndex = 0;
            Put(dialog, destination, 24, 130);

            var search = new TextBox { Width = 244, BackColor = Input, ForeColor = TextColor, AccessibleName = UiText.Get("Araç ara") };
            Put(dialog, search, 264, 131);
            Put(dialog, Label(UiText.Get("Araç ara"), Muted, 9), 516, 135);

            var available = new CheckedListBox {
                CheckOnClick = true, IntegralHeight = false, BackColor = Surface, ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle, AccessibleName = UiText.Get("Seçilebilir araçlar")
            };
            var queue = new ListBox {
                IntegralHeight = false, BackColor = Surface, ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle, AccessibleName = UiText.Get("Kaydetmeyi bekleyen araçlar")
            };
            var availableTitle = Label(UiText.Get("ARAÇ KÜTÜPHANESİ"), Muted, 9, true);
            var queueTitle = Label(UiText.Get("HAZIRLANAN ARAÇLAR"), Accent, 9, true);
            var status = Wrapped("", Muted, 10, 870, 42);
            var prepare = Button(UiText.Get("Seçilenleri hazırla"), 235);
            prepare.BackColor = Accent;
            prepare.ForeColor = Background;
            var remove = Button(UiText.Get("Sıradan çıkar"), 125);
            var close = Button(UiText.Get("Ana ekrana dön"), 150);
            close.DialogResult = DialogResult.Cancel;
            dialog.CancelButton = close;

            foreach (var control in new Control[] { availableTitle, queueTitle, available, queue, status, prepare, remove, close })
                dialog.Controls.Add(control);

            Action layout = () => {
                int width = dialog.ClientSize.Width;
                int height = dialog.ClientSize.Height;
                int split = width * 61 / 100;
                availableTitle.Location = new Point(24, 177);
                queueTitle.Location = new Point(split + 14, 177);
                available.SetBounds(24, 207, split - 30, height - 330);
                queue.SetBounds(split + 14, 207, width - split - 38, height - 330);
                status.SetBounds(24, height - 109, width - 48, 43);
                prepare.Location = new Point(24, height - 55);
                remove.Location = new Point(split + 14, height - 55);
                close.Location = new Point(width - 174, height - 55);
            };

            bool filtering = false;
            var visibleNames = new System.Collections.Generic.List<string>();
            Action updateButtons = () => {
                availableTitle.Text = UiText.Get("ARAÇ KÜTÜPHANESİ  /  ") + selection.Count + UiText.Get(" SEÇİLİ");
                prepare.Enabled = Editable && snapshot == openedSnapshot && selection.Count > 0;
                prepare.Text = selection.Count == 0 ? UiText.Get("Araç seç") : selection.Count + UiText.Get(" aracı hazırla");
                remove.Enabled = snapshot == openedSnapshot && queue.SelectedIndex >= 0 &&
                    queue.SelectedIndex < pendingBuilds.Count;
            };
            Action renderQueue = () => {
                queue.Items.Clear();
                foreach (var build in pendingBuilds)
                    queue.Items.Add(build.Name + "  /  " + (build.Career ? UiText.Get("Kariyer") : UiText.Get("Arabalarım")));
                queueTitle.Text = UiText.Get("HAZIRLANAN ARAÇLAR  /  ") + pendingBuilds.Count;
                updateButtons();
            };
            Action renderLibrary = () => {
                filtering = true;
                available.BeginUpdate();
                try
                {
                    visibleNames.Clear();
                    available.Items.Clear();
                    foreach (var name in templates.Keys.OrderBy(value => value, StringComparer.Ordinal))
                    {
                        var title = BonusTitle(name);
                        if (title.IndexOf(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                        visibleNames.Add(name);
                        available.Items.Add(title, selection.Contains(name));
                    }
                }
                finally
                {
                    available.EndUpdate();
                    filtering = false;
                }
                updateButtons();
            };

            available.ItemCheck += (sender, args) => {
                if (filtering) return;
                string name = visibleNames[args.Index];
                if (args.NewValue == CheckState.Checked) selection.Add(name);
                else selection.Remove(name);
                updateButtons();
            };
            search.TextChanged += (sender, args) => renderLibrary();
            queue.SelectedIndexChanged += (sender, args) => updateButtons();
            prepare.Click += (sender, args) => {
                try
                {
                    if (snapshot != openedSnapshot) throw new InvalidOperationException(UiText.Get("Kayıt değişti. Kütüphaneyi yeniden aç."));
                    var builds = templates.Keys.OrderBy(name => name, StringComparer.Ordinal).Where(selection.Contains)
                        .Select(name => {
                            var build = GarageData.Build.Read(templates[name], destination.SelectedIndex == 0);
                            build.Name = BonusTitle(name);
                            return build;
                        }).ToArray();
                    StageBuilds(builds);
                    selection.Clear();
                    renderLibrary();
                    renderQueue();
                    status.ForeColor = Green;
                    status.Text = builds.Length + " araç hazırlandı. Seçmeye devam edebilir veya ana ekrana dönüp kaydedebilirsin.";
                }
                catch (Exception error)
                {
                    status.ForeColor = Ink.Bad;
                    status.Text = error.Message;
                }
            };
            remove.Click += (sender, args) => {
                if (snapshot != openedSnapshot || queue.SelectedIndex < 0 || queue.SelectedIndex >= pendingBuilds.Count) return;
                pendingBuilds.RemoveAt(queue.SelectedIndex);
                renderQueue();
                UpdatePending();
                status.ForeColor = Muted;
                status.Text = UiText.Get("Araç hazırlananlar listesinden çıkarıldı.");
            };

            status.Text = Editable ? UiText.Get("Hazırlanan araçlar, ana ekrandaki Yedekle ve kaydet düğmesiyle garaja yazılır.") :
                UiText.Get("Araç hazırlamak için düzenlenebilir bir kayıt aç.");
            dialog.Resize += (sender, args) => layout();
            layout();
            renderLibrary();
            renderQueue();
            dialog.ShowDialog(DialogOwner);
        }
    }
}
