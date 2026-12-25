using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Police record on every career car card.
//
// The old flow sent people from a card to a separate form, where one car at a time
// could get a Heat level, a bounty and strike clean-up. Each career card now carries
// its own controls (Heat x1-x5, bounty, escapes, busts, strike clean-up), and changes
// can be prepared on several cars at once. Nothing is written here: every card only
// records what it wants in carEdits, and BuildPendingData applies those with the
// existing, tested SaveMoney.Edit and SaveProfile.SetPursuitCounts.
internal sealed class CarPursuit
{
    internal int? Heat;
    internal uint? Bounty;
    internal int? Escapes, Busts;
    internal bool ClearStrikes;
    internal bool Empty { get { return !Heat.HasValue && !Bounty.HasValue && !Escapes.HasValue && !Busts.HasValue && !ClearStrikes; } }
}

// Five slanted Heat segments, police blue to red. Levels above the career's limit are
// shown but cannot be picked. The stored level has a small notch under it.
internal sealed class HeatPicker : Control
{
    private int level, stored, limit = 5, hover = -1;
    internal event EventHandler Picked;

    internal HeatPicker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = 34;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
    }

    internal int Level { get { return level; } }

    internal void Set(int shown, int current, int max)
    {
        level = shown; stored = current; limit = Math.Max(1, Math.Min(5, max));
        AccessibleName = "Heat x" + level + " (kayıtta x" + stored + ", sınır x" + limit + ")";
        Invalidate();
    }

    private int Segment(Point point)
    {
        if (point.Y < 0 || point.Y > Height) return -1;
        int index = (int)(point.X / (Width / 5f)) + 1;
        return index >= 1 && index <= 5 ? index : -1;
    }

    private void Pick(int value)
    {
        if (!Enabled || value < 1 || value > limit || value == level) return;
        level = value;
        Invalidate();
        if (Picked != null) Picked(this, EventArgs.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs args) { base.OnMouseMove(args); int h = Segment(args.Location); if (h != hover) { hover = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs args) { base.OnMouseLeave(args); hover = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs args) { base.OnMouseDown(args); Focus(); Pick(Segment(args.Location)); }
    protected override void OnEnabledChanged(EventArgs args) { base.OnEnabledChanged(args); Invalidate(); }
    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); Invalidate(); }
    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); Invalidate(); }
    protected override bool IsInputKey(Keys key) { return key == Keys.Left || key == Keys.Right || base.IsInputKey(key); }
    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        if (args.KeyCode == Keys.Left) Pick(Math.Max(1, level - 1));
        if (args.KeyCode == Keys.Right) Pick(Math.Min(limit, level + 1));
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Parent == null ? Ink.Raised : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float step = Width / 5f;
        for (int i = 1; i <= 5; i++)
        {
            float x = (i - 1) * step;
            var shape = new[] { new PointF(x + 6, 1), new PointF(x + step - 1, 1), new PointF(x + step - 6, Height - 8), new PointF(x + 1, Height - 8) };
            bool allowed = i <= limit && Enabled;
            bool lit = i <= level;
            Color heat = Ink.Mix(Ink.PoliceBlue, Ink.PoliceRed, (i - 1) / 4f);
            Color fill = !allowed ? Ink.Sunken : lit ? heat : i == hover ? Ink.Hover : Ink.Field;
            using (var brush = new SolidBrush(fill)) g.FillPolygon(brush, shape);
            if (i == hover && allowed && !lit)
                using (var edge = new Pen(Ink.Alpha(heat, 0.8f), 1.4f)) g.DrawPolygon(edge, shape);
            Color text = !allowed ? Ink.Faint : lit ? Ink.OnAccent : Ink.Muted;
            TextRenderer.DrawText(g, "x" + i, Ink.Face(9, true), new Rectangle((int)x, 1, (int)step, Height - 9), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (i == stored)
                using (var notch = new SolidBrush(level == stored ? Ink.Muted : Ink.Text))
                    g.FillPolygon(notch, new[] { new PointF(x + step / 2 - 5, Height), new PointF(x + step / 2 + 5, Height), new PointF(x + step / 2, Height - 5) });
        }
        if (Focused)
            using (var ring = new Pen(Ink.AccentLit) { DashStyle = DashStyle.Dot }) g.DrawRectangle(ring, 0, 0, Width - 1, Height - 8);
    }
}

internal sealed partial class SaveWindow
{
    private readonly Dictionary<int, CarPursuit> carEdits = new Dictionary<int, CarPursuit>();
    // Card inputs and when each may be used. Cards are built while a save is still
    // loading (not yet editable), so their state is refreshed with the rest of the UI.
    private readonly List<KeyValuePair<Control, Func<bool>>> policeInputs = new List<KeyValuePair<Control, Func<bool>>>();
    internal const int PursuitCardHeight = 290;

    private CarPursuit EditFor(int slot)
    {
        CarPursuit edit;
        if (!carEdits.TryGetValue(slot, out edit)) carEdits[slot] = edit = new CarPursuit();
        return edit;
    }

    private void SettleEdit(int slot)
    {
        CarPursuit edit;
        if (carEdits.TryGetValue(slot, out edit) && edit.Empty) carEdits.Remove(slot);
        UpdatePending();
    }

    private static float StoredHeat(byte[] data, int at)
    {
        float raw = BitConverter.ToSingle(data, at + 0x0C);
        return float.IsNaN(raw) || float.IsInfinity(raw) ? 1 : Math.Max(1, Math.Min(5, raw));
    }

    private void AddGarageCardHeading(EditorCard card, GarageData.Owned car, bool career)
    {
        string location = career ? UiText.Get("Kariyer") + " #" + (car.Slot + 1) : UiText.Get("Arabalarım");
        Put(card, GarageBadge(location, career ? Ink.AccentLit : Ink.Text), 14, 9);

        int right = card.Width - 14;
        if (career && car.Slot == activeSlot)
            right = PutGarageStatus(card, UiText.Get("Aktif"), Ink.Good, right);
        if (car.PinkSlip)
            PutGarageStatus(card, "Pink Slip", Ink.Warn, right);

        var name = Label(car.Name, Ink.Text, 13, true);
        name.AutoSize = false;
        name.AutoEllipsis = true;
        name.Size = new Size(card.Width - 28, 24);
        name.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Put(card, name, 14, 32);
    }

    private int PutGarageStatus(EditorCard card, string text, Color tone, int right)
    {
        var badge = GarageBadge(text, tone);
        int left = right - badge.Width;
        Put(card, badge, left, 9);
        badge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        return left - 6;
    }

    private static EditorCard GarageBadge(string text, Color tone)
    {
        var caption = Label(text, tone, 9, true);
        var badge = new EditorCard {
            Corner = 5, Width = caption.PreferredWidth + 16, Height = 21,
            BackColor = Ink.Mix(Ink.Canvas, tone, 0.10f),
            Stroke = Ink.Mix(Ink.Line, tone, 0.25f)
        };
        caption.AutoSize = false;
        caption.Size = badge.ClientSize;
        caption.BackColor = Color.Transparent;
        caption.TextAlign = ContentAlignment.MiddleCenter;
        Put(badge, caption, 0, 0);
        return badge;
    }

    // Builds the police controls on a career car card. Returns the card height.
    private int BuildPursuitCard(EditorCard card, GarageData.Owned car, int at)
    {
        int slot = car.Slot;
        bool editable = Editable;
        int width = card.Width, inner = width - 28;
        CarPursuit pending;
        carEdits.TryGetValue(slot, out pending);

        float storedHeat = StoredHeat(snapshot, at);
        uint storedBounty = BitConverter.ToUInt32(snapshot, at + 0x10);
        int storedEscapes = BitConverter.ToUInt16(snapshot, at + 0x14), storedBusts = BitConverter.ToUInt16(snapshot, at + 0x16);
        int strikes = snapshot[at + 3], strikeLimit = snapshot[at + 2];
        bool impounded = snapshot[at + 4] != 0;
        int limit = SaveMoney.MaxHeat(snapshot[0x4038]);

        // Heat row.
        Put(card, Art("heat", 20), 13, 59);
        Put(card, Label("HEAT", Muted, 8, true), 38, 62);
        var heatNow = Label("", Muted, 9);
        Put(card, heatNow, 84, 61);
        var picker = new HeatPicker { Width = inner };
        int storedLevel = (int)Math.Round(storedHeat);
        picker.Set(pending != null && pending.Heat.HasValue ? pending.Heat.Value : storedLevel, storedLevel, limit);
        Put(card, picker, 14, 82);

        // Bounty, escapes, busts.
        int small = 92, gap = 10;
        int bountyWidth = inner - 2 * (small + gap);
        Put(card, Label("BOUNTY", Muted, 8, true), 14, 126);
        Put(card, Label(UiText.Get("KAÇIŞ"), Muted, 8, true), 14 + bountyWidth + gap, 126);
        Put(card, Label(UiText.Get("YAKALANMA"), Muted, 8, true), 14 + bountyWidth + gap + small + gap, 126);
        var bountyBox = new NumericUpDown(); StyleNumber(bountyBox, bountyWidth, uint.MaxValue);
        var escapesField = new NumericUpDown(); StyleNumber(escapesField, small, ushort.MaxValue);
        var bustsField = new NumericUpDown(); StyleNumber(bustsField, small, ushort.MaxValue);
        bountyBox.ThousandsSeparator = true;
        bountyBox.Value = pending != null && pending.Bounty.HasValue ? pending.Bounty.Value : storedBounty;
        escapesField.Value = pending != null && pending.Escapes.HasValue ? pending.Escapes.Value : storedEscapes;
        bustsField.Value = pending != null && pending.Busts.HasValue ? pending.Busts.Value : storedBusts;
        bountyBox.AccessibleName = car.Name + " bounty"; escapesField.AccessibleName = car.Name + " kaçış"; bustsField.AccessibleName = car.Name + " yakalanma";
        foreach (Control input in new Control[] { picker, bountyBox, escapesField, bustsField })
            policeInputs.Add(new KeyValuePair<Control, Func<bool>>(input, () => true));
        Put(card, bountyBox, 14, 144);
        Put(card, escapesField, 14 + bountyWidth + gap, 144);
        Put(card, bustsField, 14 + bountyWidth + gap + small + gap, 144);
        var bountyNow = Label("", Muted, 8); var escapesNowLabel = Label("", Muted, 8); var bustsNowLabel = Label("", Muted, 8);
        Put(card, bountyNow, 14, 178);
        Put(card, escapesNowLabel, 14 + bountyWidth + gap, 178);
        Put(card, bustsNowLabel, 14 + bountyWidth + gap + small + gap, 178);
        // Cards widen with the window: the Heat bar and bounty stretch, the two small
        // counters stay on the right edge.
        picker.Anchor = bountyBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        foreach (Control right in new Control[] { escapesField, bustsField, escapesNowLabel, bustsNowLabel })
            right.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        foreach (Control label in card.Controls.OfType<Label>().Where(l => l.Text == UiText.Get("KAÇIŞ") || l.Text == UiText.Get("YAKALANMA")))
            label.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        // Strikes.
        Put(card, Label(UiText.Get("HACİZ"), Muted, 8, true), 14, 211);
        var strikeText = Label(impounded ? strikes + " / " + strikeLimit + UiText.Get("  ·  araç hacizde") : strikes + " / " + strikeLimit, TextColor, 10, true);
        Put(card, strikeText, 64, 208);
        var clear = Button(UiText.Get("Çizgileri sil"), 120);
        clear.Height = 28;
        clear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        policeInputs.Add(new KeyValuePair<Control, Func<bool>>(clear, () => strikes > 0 && !impounded));
        hints.SetToolTip(clear, impounded ? UiText.Get("Hacizdeki aracın çizgileri silinemez.") : strikes == 0 ? UiText.Get("Bu araçta haciz çizgisi yok.") : UiText.Get("Kaydederken bu aracın haciz çizgilerini sıfırlar."));
        Put(card, clear, 14 + inner - 120, 204);

        // Shows what is stored, and highlights a field once it differs from the save.
        Action describe = () => {
            var edit = carEdits.ContainsKey(slot) ? carEdits[slot] : null;
            heatNow.Text = UiText.Get("kayıtta ") + HeatText(snapshot, at) + UiText.Get("  ·  sınır x") + limit;
            heatNow.ForeColor = edit != null && edit.Heat.HasValue ? Ink.AccentLit : Muted;
            bountyNow.Text = UiText.Get("kayıtta ") + storedBounty.ToString("N0", UiCulture);
            bountyNow.ForeColor = edit != null && edit.Bounty.HasValue ? Ink.AccentLit : Muted;
            escapesNowLabel.Text = UiText.Get("kayıtta ") + storedEscapes.ToString("N0", UiCulture);
            escapesNowLabel.ForeColor = edit != null && edit.Escapes.HasValue ? Ink.AccentLit : Muted;
            bustsNowLabel.Text = UiText.Get("kayıtta ") + storedBusts.ToString("N0", UiCulture);
            bustsNowLabel.ForeColor = edit != null && edit.Busts.HasValue ? Ink.AccentLit : Muted;
            bool clearing = edit != null && edit.ClearStrikes;
            clear.Text = clearing ? UiText.Get("Silinecek  ✓") : UiText.Get("Çizgileri sil");
            clear.BackColor = clearing ? Ink.AccentDim : Ink.Field;
            strikeText.Text = (clearing ? strikes + " → 0" : strikes.ToString()) + " / " + strikeLimit + (impounded ? UiText.Get("  ·  araç hacizde") : "");
            card.Edge = edit != null && !edit.Empty ? Ink.Accent : Color.Empty;
            card.Invalidate();
        };

        picker.Picked += (s, e) => {
            EditFor(slot).Heat = picker.Level == storedHeat ? (int?)null : picker.Level;
            SettleEdit(slot); describe();
        };
        bountyBox.ValueChanged += (s, e) => {
            EditFor(slot).Bounty = bountyBox.Value == storedBounty ? (uint?)null : (uint)bountyBox.Value;
            SettleEdit(slot); describe();
        };
        escapesField.ValueChanged += (s, e) => {
            EditFor(slot).Escapes = escapesField.Value == storedEscapes ? (int?)null : (int)escapesField.Value;
            SettleEdit(slot); describe();
        };
        bustsField.ValueChanged += (s, e) => {
            EditFor(slot).Busts = bustsField.Value == storedBusts ? (int?)null : (int)bustsField.Value;
            SettleEdit(slot); describe();
        };
        clear.Click += (s, e) => {
            var edit = EditFor(slot);
            edit.ClearStrikes = !edit.ClearStrikes;
            SettleEdit(slot); describe();
        };
        describe();
        FieldFrame.WrapAll(card);
        return PursuitCardHeight;
    }

    // Whole-garage shortcuts above the cards.
    private Button allHeatLow, allStrikes;

    private void InitializePoliceShortcuts(Control page, int top)
    {
        // The separate one-car editor is no longer the way in; every card edits itself.
        foreach (var old in page.Controls.OfType<Button>().Where(b => b.Text == UiText.Get("Heat ve haciz ayarları")).ToArray()) old.Visible = false;
        allHeatLow = Button(UiText.Get("Tüm Heat'leri x1 yap"), 180);
        allHeatLow.Click += (s, e) => {
            if (snapshot == null) return;
            foreach (int at in garageSlots)
            {
                int slot = snapshot[at];
                EditFor(slot).Heat = StoredHeat(snapshot, at) == 1 ? (int?)null : 1;
                SettleEdit(slot);
            }
            RenderGarageCards();
            Message(UiText.Get("Bütün kariyer araçlarının Heat'i x1 olarak hazırlandı."));
        };
        allStrikes = Button(UiText.Get("Tüm haciz çizgilerini sil"), 200);
        allStrikes.Click += (s, e) => {
            if (snapshot == null) return;
            int count = 0;
            foreach (int at in garageSlots)
            {
                if (snapshot[at + 3] == 0 || snapshot[at + 4] != 0) continue;
                EditFor(snapshot[at]).ClearStrikes = true;
                count++;
            }
            UpdatePending();
            RenderGarageCards();
            Message(count == 0 ? UiText.Get("Haciz çizgisi olan araç yok.") : count + " aracın haciz çizgileri silinecek.");
        };
        hints.SetToolTip(allHeatLow, "Kariyerdeki her aracın Heat seviyesini x1'e indirmeyi hazırlar.");
        hints.SetToolTip(allStrikes, "Hacizde olmayan her aracın haciz çizgilerini sıfırlamayı hazırlar.");
        allStrikes.Anchor = allHeatLow.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Put(page, allStrikes, page.ClientSize.Width - 24 - allStrikes.Width, top);
        Put(page, allHeatLow, allStrikes.Left - 8 - allHeatLow.Width, top);
    }

    private void RefreshPoliceShortcuts()
    {
        if (allHeatLow == null) return;
        bool editable = Editable && snapshot != null && garageSlots.Length > 0;
        allHeatLow.Enabled = allStrikes.Enabled = editable;
        policeInputs.RemoveAll(pair => pair.Key.IsDisposed);
        foreach (var pair in policeInputs)
        {
            bool on = editable && pair.Value();
            if (pair.Key.Enabled != on) pair.Key.Enabled = on;
        }
    }

    private byte[] ApplyCarEdits(byte[] updated)
    {
        foreach (var pair in carEdits)
        {
            var edit = pair.Value;
            if (edit.Empty) continue;
            if (edit.Heat.HasValue || edit.Bounty.HasValue || edit.ClearStrikes)
                updated = SaveMoney.Edit(updated, SaveMoney.Read(updated), 0, false, edit.Heat, edit.ClearStrikes, pair.Key, edit.Bounty);
            if (edit.Escapes.HasValue || edit.Busts.HasValue)
            {
                int at = SaveMoney.GarageSlots(updated).First(offset => updated[offset] == pair.Key);
                updated = SaveProfile.SetPursuitCounts(updated, pair.Key,
                    edit.Escapes ?? BitConverter.ToUInt16(updated, at + 0x14), edit.Busts ?? BitConverter.ToUInt16(updated, at + 0x16));
            }
        }
        return updated;
    }

    private void AddCarEditLines(List<string> lines)
    {
        foreach (var pair in carEdits.OrderBy(p => p.Key))
        {
            var edit = pair.Value;
            if (edit.Empty) continue;
            int at = garageSlots.FirstOrDefault(offset => snapshot[offset] == pair.Key);
            if (at == 0) continue;
            var car = ownedCars.FirstOrDefault(item => item.Slot == pair.Key);
            var parts = new List<string>();
            if (edit.Heat.HasValue) parts.Add("Heat " + HeatText(snapshot, at) + " → x" + edit.Heat.Value);
            if (edit.Bounty.HasValue) parts.Add("Bounty " + BitConverter.ToUInt32(snapshot, at + 0x10).ToString("N0", UiCulture) + " → " + edit.Bounty.Value.ToString("N0", UiCulture));
            if (edit.Escapes.HasValue) parts.Add("Kaçış " + BitConverter.ToUInt16(snapshot, at + 0x14) + " → " + edit.Escapes.Value);
            if (edit.Busts.HasValue) parts.Add("Yakalanma " + BitConverter.ToUInt16(snapshot, at + 0x16) + " → " + edit.Busts.Value);
            if (edit.ClearStrikes) parts.Add(UiText.Get("Haciz çizgileri silinir"));
            lines.Add((car == null ? UiText.Get("Kariyer aracı") : car.Name) + UiText.Get(" · Yuva ") + (pair.Key + 1) + "   " + string.Join("  ·  ", parts.ToArray()));
        }
    }
}
