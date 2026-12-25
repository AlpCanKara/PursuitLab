using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// Profile name (overview card) and per-car escape / bust counters (garage editor).
// Both stage like every other change: nothing is written until "Yedekle ve kaydet",
// and BuildPendingData applies them last through SaveProfile.
internal sealed partial class SaveWindow
{
    private readonly TextBox aliasBox = new TextBox();
    private readonly Label aliasCaption = new Label(), aliasNow = new Label();
    private string currentAlias = "";
    private readonly NumericUpDown escapesBox = new NumericUpDown(), bustsBox = new NumericUpDown();
    private readonly Label escapesCaption = new Label(), bustsCaption = new Label(), escapesNow = new Label(), bustsNow = new Label();

    private void InitializeProfileEditing()
    {
        Format(aliasCaption, Muted, 8, true); aliasCaption.Text = UiText.Get("PROFİL ADI");
        aliasBox.BackColor = Input; aliasBox.ForeColor = TextColor; aliasBox.BorderStyle = BorderStyle.FixedSingle;
        aliasBox.Font = Ink.Face(10, false); aliasBox.Width = 260; aliasBox.MaxLength = SaveProfile.AliasMaxLength;
        aliasBox.AccessibleName = UiText.Get("Oyunda görünen profil adı");
        aliasBox.TextChanged += (s, e) => UpdatePending();
        Format(aliasNow, Muted, 9);
        homeMoney.Controls.Add(aliasCaption); homeMoney.Controls.Add(aliasBox); homeMoney.Controls.Add(aliasNow);
        hints.SetToolTip(aliasBox, UiText.Get("Yalnızca oyun içinde görünen adı değiştirir; tarayıcıdaki dosyanın adı aynı kalır."));

        var garage = bounty.Parent;
        Format(escapesCaption, TextColor, 10); escapesCaption.Text = UiText.Get("Kaçış");
        Format(bustsCaption, TextColor, 10); bustsCaption.Text = UiText.Get("Yakalanma");
        StyleNumber(escapesBox, 110, ushort.MaxValue); StyleNumber(bustsBox, 110, ushort.MaxValue);
        escapesBox.AccessibleName = UiText.Get("Seçili aracın kaçış sayısı"); bustsBox.AccessibleName = UiText.Get("Seçili aracın yakalanma sayısı");
        escapesBox.ValueChanged += (s, e) => UpdatePending();
        bustsBox.ValueChanged += (s, e) => UpdatePending();
        Format(escapesNow, Muted, 9); Format(bustsNow, Muted, 9);
        Put(garage, escapesCaption, 380, 200); Put(garage, escapesBox, 380, 222); Put(garage, escapesNow, 380, 254);
        Put(garage, bustsCaption, 510, 200); Put(garage, bustsBox, 510, 222); Put(garage, bustsNow, 510, 254);
        // These belong to the "Heat ve haciz ayarları" view; keep the car-card view (which
        // fills the panel) above them, or they float over the cards.
        garageCardsPage.BringToFront();
        // Hide editor-only controls while the cards are shown.
        ShowCards(garageCardsPage, Arrange.IsShown(garageCardsPage));
        // Only the page's own switch between cards and editor changes what it shows. The
        // event also fires when the whole tab is shown or hidden.
        bool cardsShown = Arrange.IsShown(garageCardsPage);
        garageCardsPage.VisibleChanged += (s, e) => {
            bool shown = Arrange.IsShown(garageCardsPage);
            if (photographing || shown == cardsShown) return;
            cardsShown = shown;
            RefreshCurrentTags(); RefreshProfileTags(); MarkPageShotStale(0);
        };
    }

    private string AliasProblemNow { get { return snapshot == null ? null : SaveProfile.AliasProblem(aliasBox.Text); } }

    private bool AliasPending
    {
        get { return snapshot != null && aliasBox.Text != currentAlias && AliasProblemNow == null; }
    }

    // Escapes and busts stored for the selected career slot, or null when none is selected.
    private int[] StoredCounts()
    {
        if (snapshot == null || !Slot.HasValue) return null;
        int at = garageSlots.FirstOrDefault(offset => snapshot[offset] == Slot.Value);
        if (at == 0) return null;
        return new[] { (int)BitConverter.ToUInt16(snapshot, at + 0x14), (int)BitConverter.ToUInt16(snapshot, at + 0x16) };
    }

    private bool CountsPending
    {
        get
        {
            var stored = StoredCounts();
            return stored != null && (escapesBox.Value != stored[0] || bustsBox.Value != stored[1]);
        }
    }

    // Called from LoadSelection once the save is read.
    private void LoadProfileFields(byte[] data)
    {
        currentAlias = data == null ? "" : SaveProfile.ReadAlias(data);
        aliasBox.Text = currentAlias;
    }

    // Called from DescribeGarage whenever the target car changes.
    private void LoadCountFields()
    {
        var stored = StoredCounts();
        escapesBox.Value = stored == null ? 0 : stored[0];
        bustsBox.Value = stored == null ? 0 : stored[1];
    }

    private void UpdateProfileControls(bool editable)
    {
        aliasBox.ReadOnly = !editable;
        escapesBox.Enabled = bustsBox.Enabled = editable && Slot.HasValue;
    }

    private void RefreshProfileTags()
    {
        string problem = AliasProblemNow;
        aliasNow.Visible = snapshot != null;
        aliasNow.Text = problem ?? UiText.Get("Şimdi: ") + currentAlias;
        aliasNow.ForeColor = problem != null ? Ink.Bad : aliasBox.Text != currentAlias ? Ink.Accent : Muted;

        var stored = StoredCounts();
        escapesNow.Visible = bustsNow.Visible = stored != null && !Arrange.IsShown(garageCardsPage);
        if (stored == null) return;
        escapesNow.Text = UiText.Get("Şimdi: ") + stored[0].ToString("N0", UiCulture);
        bustsNow.Text = UiText.Get("Şimdi: ") + stored[1].ToString("N0", UiCulture);
        escapesNow.ForeColor = escapesBox.Value != stored[0] ? Ink.Accent : Muted;
        bustsNow.ForeColor = bustsBox.Value != stored[1] ? Ink.Accent : Muted;
    }

    // Overview card: the name row sits under the balance row and its presets.
    private void LayoutAliasRow()
    {
        int bottom = Math.Max(moneyNow.Bottom, presets.Max(p => p.Bottom));
        aliasCaption.Location = new Point(22, bottom + 18);
        aliasBox.Location = new Point(24, aliasCaption.Bottom + 6);
        var field = FieldFrame.Outer(aliasBox);
        aliasNow.Location = new Point(field.Right + 12, field.Top + (field.Height - aliasNow.Height) / 2);
    }

    private void AddProfileChangeLines(System.Collections.Generic.List<string> lines)
    {
        if (AliasPending) lines.Add(UiText.Get("Profil adı   ") + currentAlias + " → " + aliasBox.Text);
        var stored = StoredCounts();
        if (CountsPending)
            lines.Add(garageTarget.Text + UiText.Get("   Kaçış ") + stored[0] + " → " + escapesBox.Value +
                UiText.Get("   ·   Yakalanma ") + stored[1] + " → " + bustsBox.Value);
    }

    // Applied last, after every other edit has refreshed the checksums.
    private byte[] ApplyProfileEdits(byte[] updated)
    {
        if (AliasPending) updated = SaveProfile.SetAlias(updated, aliasBox.Text);
        if (CountsPending) updated = SaveProfile.SetPursuitCounts(updated, Slot.Value, (int)escapesBox.Value, (int)bustsBox.Value);
        return updated;
    }
}
