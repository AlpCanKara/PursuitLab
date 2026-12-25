using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal enum SaveSource { Browser, Windows }

internal sealed class SaveSourceSession
{
    internal string Folder;
    internal SaveRecord Selection;
}

internal static class WindowsSaveProfiles
{
    internal static string DefaultFolder
    {
        get
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return documents.Length == 0 ? null : Path.Combine(documents, "NFS Most Wanted");
        }
    }

    internal static SaveScan Scan(string folder)
    {
        var result = new SaveScan();
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return result;
        try
        {
            foreach (string file in Directory.GetFiles(folder)) Add(result, file);
            foreach (string profile in Directory.GetDirectories(folder))
            {
                string file = Path.Combine(profile, Path.GetFileName(profile));
                if (File.Exists(file)) Add(result, file);
            }
        }
        catch (IOException) { result.Unreadable++; }
        catch (UnauthorizedAccessException) { result.Unreadable++; }
        return result;
    }

    private static void Add(SaveScan result, string path)
    {
        try
        {
            var save = ReadRecord(path);
            if (save != null) result.Records.Add(save);
        }
        catch (IOException) { result.Unreadable++; }
        catch (UnauthorizedAccessException) { result.Unreadable++; }
    }

    internal static SaveRecord ReadRecord(string path)
    {
        var info = new FileInfo(path);
        if (info.Length != SaveMoney.Size) return null;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new BinaryReader(stream))
            if (stream.Length != SaveMoney.Size || !SaveMoney.RecognizesHeader(reader.ReadUInt32()) ||
                reader.ReadInt32() != SaveMoney.Size)
                return null;
        return new SaveRecord
        {
            Name = info.Name, Mode = "Yerel kayıt", Browser = "Windows",
            FilePath = info.FullName, Modified = info.LastWriteTime
        };
    }
}

internal sealed partial class SaveWindow
{
    private readonly Form hostedWindow;
    private Action hostChooseSource;
    private Action<SaveSource> hostReopen;
    private Action<string> hostFileOpened;
    private bool hostedStartupFinished;
    private string hostedFile;

    private Form DialogOwner { get { return hostedWindow??this; } }

    internal SaveSource CurrentSource { get { return saveSource; } }
    internal string HostedProfileName { get { return Selected==null?null:Selected.Name; } }
    internal bool HostedBusy { get { return busy||fetchingBuild; } }
    internal bool HostedHasPending { get { return PendingCount()>0; } }

    internal void ConfigureHost(Action chooseSource,Action<SaveSource> reopen,Action<string> fileOpened)
    {
        hostChooseSource=chooseSource;
        hostReopen=reopen;
        hostFileOpened=fileOpened;
        VisibleChanged+=(s,e)=>{
            if(!Visible)watcher.Stop();
            else if(hostedStartupFinished)watcher.Start();
        };
    }

    internal bool AllowHostExit()
    {
        return !busy&&!fetchingBuild&&(PendingCount()==0||DarkMessage.Show(DialogOwner,
            UiText.Get("Kaydedilmemiş değişiklikler var. Bunları silip devam etmek istiyor musun?"),
            UiText.Get("Bekleyen değişiklikler"),MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2)==DialogResult.Yes);
    }

    internal void OpenHostedFile(string path)
    {
        if(!hostedStartupFinished)hostedFile=path;
        else Run(()=>OpenFilePath(path));
    }

    internal void DisposeHosted()
    {
        sourceSession.Selection=Selected;
        OnFormClosed(new FormClosedEventArgs(CloseReason.UserClosing));
        Dispose();
    }

    private readonly SaveSource saveSource;
    private readonly SaveSourceSession sourceSession;
    private string windowsSaveFolder;
    private SaveSource? nextSource;
    private Rectangle reopenBounds;
    private FormWindowState reopenState;
    private Button sourceButton;
    private bool WindowsMode { get { return saveSource == SaveSource.Windows; } }
    private string SourceCaption { get { return WindowsMode ? "Windows" : UiText.Get("Tarayıcı"); } }
    private string SourceFolderAction { get { return WindowsMode ? UiText.Get("Kayıt klasörü seç…") : UiText.Get("Tarayıcı profil klasörü seç…"); } }
    private string ReloadGameHint { get { return WindowsMode ? UiText.Get("Oyunu açıp profili yeniden yükle.") : UiText.Get("NFSMWO sekmesini yenile."); } }

    private void SwitchSaveSource()
    {
        if (busy || fetchingBuild) return;
        if(hostedWindow!=null){hostChooseSource();return;}
        var source = ChooseSaveSource(this);
        if (source.HasValue && source.Value != saveSource) Reopen(source.Value, null);
    }

    private void Reopen(SaveSource source, string language)
    {
        if (busy || fetchingBuild) return;
        if (PendingCount() > 0 && DarkMessage.Show(this,
            UiText.Get("Kaydedilmemiş değişiklikler var. Bunları silip devam etmek istiyor musun?"),
            UiText.Get("Bekleyen değişiklikler"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (language != null)
        {
            PursuitSettings.Language = language;
            PursuitSettings.Save();
        }
        reopenBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        reopenState = WindowState;
        sourceSession.Selection = Selected;
        nextSource = source;
        if(hostedWindow!=null){hostReopen(source);return;}
        Close();
    }

    private static SaveSource? ChooseSaveSource(IWin32Window owner = null)
    {
        while (true)
        {
            UiText.ApplyCulture();
            using (var dialog = CreateSaveSourceDialog(owner != null))
            {
                DialogResult result = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
                if (result == DialogResult.Yes) return SaveSource.Browser;
                if (result == DialogResult.No) return SaveSource.Windows;
                if (result != DialogResult.Retry) return null;
                PursuitSettings.Language = (string)dialog.Tag;
                PursuitSettings.Save();
            }
        }
    }

    private static Form CreateSaveSourceDialog(bool switching)
    {
        var dialog = new Form
        {
            Text = UiText.Get("Pursuit Lab · Kayıt kaynağı"), BackColor = Ink.Canvas, ForeColor = Ink.Text,
            ClientSize = new Size(660, 302), AutoScaleMode = AutoScaleMode.Dpi,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = switching ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen
        };
        Icon sourceIcon = null;
        using (var stream = typeof(SaveWindow).Assembly.GetManifestResourceStream("pursuit-lab.ico"))
            if (stream != null)
                using (var icon = new Icon(stream)) sourceIcon = (Icon)icon.Clone();
        if (sourceIcon != null) dialog.Icon = sourceIcon;
        dialog.HandleCreated += (sender, args) => DarkTitle(dialog);
        var logo = new PictureBox { Image = EditorArtwork.Read("pursuit-lab-mark.png"), Size = new Size(58, 52), SizeMode = PictureBoxSizeMode.Zoom };
        Put(dialog, logo, 24, 20);
        Put(dialog, Label(UiText.Get("Hangi kaydı düzenleyeceksin?"), Ink.Text, 20, true), 97, 18);
        Put(dialog, Label(UiText.Get("Need for Speed: Most Wanted (2005)  ·  Kayıt kaynağını seç"), Ink.Muted, 10), 100, 56);
        AddSourceOption(dialog, 24, UiText.Get("Tarayıcı / NFSMWO"),
            UiText.Get("Chrome ve Edge’deki NFSMWO profillerini\nbul. Tek oyunculu kayıtlarını düzenle."), UiText.Get("Tarayıcı kayıtlarını aç"), DialogResult.Yes);
        AddSourceOption(dialog, 338, UiText.Get("Windows / Yerel kayıt"),
            UiText.Get("Bilgisayara kurulu oyunun kayıtlarını\nBelgeler klasöründen bul ve düzenle."), UiText.Get("Windows kayıtlarını aç"), DialogResult.No);
        var close = Button(switching ? UiText.Get("Vazgeç") : UiText.Get("Çıkış"), 94);
        close.DialogResult = DialogResult.Cancel;
        Put(dialog, close, 542, 252);
        if (switching)
            Put(dialog, Label(UiText.Get("Kayıt değişiklikleri yedek alındıktan sonra uygulanır."), Ink.Muted, 9), 25, 260);
        else
        {
            Put(dialog, Label(UiText.Get("Dil / Language"), Ink.Muted, 9), 25, 260);
            var languages = LanguagePicker();
            languages.SelectedIndexChanged += (sender, args) => {
                dialog.Tag = UiText.Codes[languages.SelectedIndex];
                dialog.DialogResult = DialogResult.Retry;
            };
            Put(dialog, languages, 145, 252);
            FieldFrame.WrapAll(dialog);
        }
        dialog.CancelButton = close;
        dialog.Disposed += (sender, args) => {
            if (logo.Image != null) logo.Image.Dispose();
            if (sourceIcon != null) sourceIcon.Dispose();
        };
        return dialog;
    }

    private static ComboBox LanguagePicker()
    {
        var picker = new ComboBox();
        StyleCombo(picker, 155);
        picker.Items.AddRange(UiText.Names);
        picker.SelectedIndex = Array.IndexOf(UiText.Codes, PursuitSettings.Language);
        return picker;
    }

    private static void AddSourceOption(Form dialog, int left, string title, string detail, string action, DialogResult result)
    {
        var card = new EditorCard { Size = new Size(298, 144), BackColor = Ink.Raised, Corner = 10 };
        Put(dialog, card, left, 93);
        Put(card, Label(title, Ink.Text, 13, true), 16, 13);
        Put(card, Label(detail, Ink.Muted, 10), 16, 45);
        var choose = Button(action, 266);
        choose.BackColor = Ink.AccentDim;
        choose.FlatAppearance.MouseOverBackColor = Ink.Accent;
        choose.DialogResult = result;
        Put(card, choose, 16, 95);
    }
}
