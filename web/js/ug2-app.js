// Pursuit Lab · Need for Speed: Underground 2 in the browser. The same editor as the desktop
// app (src/Launcher.cs, UndergroundScreens.cs and friends) on top of the ported, byte-tested
// save code in ug2-*.js. Files never leave the computer: they are read and written here.
import { h, clear, icon, button, setButtonText, numberField, textField, choice, checkBox, panel, message, ask, toast,
    download, pickFiles, readFile, formatNumber, friendlyError, wordmark, gear, registerArt, aliasArt, openSettings, restoreAccent, takeLibraryFiles, preferences, askLanguageOnce, showIntro, transitionPage, moveUnderline, permitted, rememberRecent, recentButton, captureNumbers, countNumbers } from "./ui.js";
import { UndergroundSave, SaveError, CarTemplate, parsePerformance, UNIQUE_NAMES, VISUAL_GROUPS, UNLOCK_NAMES, DYNO_SETUPS } from "./ug2-save.js";
import { SavePackage, AppearancePreset, TuningPreset, readZip, writeZip, dateToDos } from "./ug2-package.js";
import { CareerCatalog, SmsInbox, SmsLanguage } from "./ug2-career.js";
import { VisualCatalog, slotName } from "./ug2-visual.js";
import { DYNO_FIELDS, DYNO_GROUPS, dynoValues, StockDyno, dynoInput, toBase64 } from "./ug2-dyno.js";
import { files as gameFiles, backups, settings } from "./store.js";
import { remember, restore, watchLibraryLinks } from "./session.js";
import { initI18n, locale } from "./i18n.js";

const ASSETS = new URL("../../assets/", import.meta.url).href;
// The desktop app's Underground 2 icons (assets/ug2-icons) and the jobs it gives them.
registerArt(ASSETS + "ug2-icons/", ["body", "brakes", "cat_visual", "circuit", "drag", "drift", "ecu", "engine", "mail", "milestone_main",
    "nav_career", "nav_garage", "nav_profile", "nav_save", "nav_tuning", "nitrous", "open", "performance", "reset", "save", "shop",
    "speedtrap", "sponsor", "sprint", "streetx", "suspension", "tires", "transmission", "turbo", "url", "weight"]);
aliasArt({ profile: "nav_profile", career: "nav_career", garage: "nav_garage", visual: "cat_visual", tuning: "nav_tuning",
    export: "nav_save", list: "milestone_main", bolt: "performance", car: "shop", flag: "sprint", file: "open" });
const UNIQUE_ICONS = ["weight", "transmission", "nitrous", "engine", "turbo", "suspension", "brakes", "ecu", "tires"];
const STAGES = ["Giriş", "Aşama 1", "Aşama 2", "Aşama 3", "Aşama 4", "Aşama 5", "Kariyer sonrası"];
const PERFORMANCE_GROUPS = ["Ağırlık", "Şanzıman", "NOS", "Motor", "Turbo", "Süspansiyon", "Fren", "ECU ve yakıt", "Lastik"];
const PERFORMANCE_GROUP_ENDS = [5, 11, 14, 25, 28, 37, 44, 52, 55];
const CHECK_NAMES = ["Başlık", "Kariyer verisi", "Dış başlık"];
const TABS = [
    { id: "overview", name: "Genel bakış", icon: "profile", title: "Bayview'de sıra sende.", text: "Profilini, paranı ve kariyer durumunu tek bakışta gör." },
    { id: "career", name: "Kariyer", icon: "career", title: "Kariyer", text: "Aşamanı seç; yarışları, fotoğraf hedeflerini ve dükkânları tamamla." },
    { id: "garage", name: "Garaj", icon: "garage", title: "Garaj", text: "Bir yuva seç; araç ekle, değiştir veya performansını düzenle." },
    { id: "workshop", name: "Araç atölyesi", icon: "visual", title: "Aracını seç. Tarzını oluştur.", text: "Parçaları tek tek seç veya aynı modeldeki başka bir araçtan aktar." },
    { id: "dyno", name: "Dyno", icon: "tuning", title: "Dyno", text: "ECU, turbo ve sürüş ayarlarını yarış türüne göre düzenle." },
    { id: "inbox", name: "Mesajlar", icon: "mail", title: "Mesajlar", text: "Oyundaki SMS kutusunu gör ve mesajları okundu olarak işaretle." }
];

// ---- State ------------------------------------------------------------------------------
const S = {
    pack: null, profile: null, working: null, handle: null, fileName: null,
    driver: "", money: 0, repair: false, verified: false, checks: [],
    undo: [], redo: [], draft: null,
    tab: "overview", slot: 0, visualSlot: 0, visualSource: 0, dynoSlot: 0, dynoSetup: 0,
    sources: [], catalog: null, visual: null, bun: null, bunBase64: null, language: null,
    models: new Map(), cars: [], performance: [], slotTable: "", status: null,
    careerFilter: { stage: 0, kind: 0, search: "" }, careerPick: null, smsPick: null, carSearch: "", carPick: null
};
const $ = {};
const equal = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);

const editable = () => S.working != null && S.profile.note == null;
const ready = slot => S.working != null && slot >= 0 && slot < S.working.slotCount && S.working.hasCar(slot) && !S.working.locked(slot);
const valid = () => S.working != null && (S.verified || S.repair);
const modelName = key => S.models.get(key) ?? (S.visual && S.visual.cars.get(key)) ?? "Araç " + key.toString(16).toUpperCase().padStart(8, "0");
const stageName = value => value < STAGES.length ? STAGES[value] : "Bilinmeyen aşama (" + value + ")";
function slotLabel(i) {
    const w = S.working;
    const state = w.locked(i) ? "Kilitli" : !w.hasCar(i) ? "Boş" : modelName(w.model(i));
    return (i + 1) + "  ·  " + state;
}
const slotLabels = () => S.working ? Array.from({ length: S.working.slotCount }, (_, i) => slotLabel(i)) : [];

function pending() {
    const w = S.working;
    if (!w) return false;
    return S.repair || S.driver !== w.driver || S.money !== w.money || !equal(w.career, S.profile.career.data) ||
        (w.garage != null && !equal(w.garage, S.profile.garage.data));
}
const requiresExport = () => S.working != null && (S.pack.isPaired || !S.pack.isZip && S.driver !== S.working.driver);

// ---- Drafts, undo and redo (RecordDraft / UndoDraft / RedoDraft) ---------------------------
function snapshot() {
    const w = S.working;
    return { career: w.career.slice(), garage: w.garage ? w.garage.slice() : null, driver: S.driver, money: S.money, repair: S.repair };
}
function record() {
    if (!S.working) return false;
    const now = snapshot(), d = S.draft;
    if (d && d.driver === now.driver && d.money === now.money && d.repair === now.repair && equal(d.career, now.career) &&
        (now.garage == null || equal(d.garage, now.garage))) return false;
    if (d) { S.undo.push(d); if (S.undo.length > 32) S.undo.shift(); S.redo = []; }
    S.draft = now;
    return true;
}
function changed(note) {
    const fresh = record();
    if (note) S.status = { text: note, tone: "warn" };
    refresh();
    if (fresh && S.undo.length) toast(note || "Değişiklik hazır.", undo);
    if (fresh && S.undo.length && !$.save.disabled) { $.save.classList.remove("pulse"); void $.save.offsetWidth; $.save.classList.add("pulse"); }
}
function edit(work, note) {
    try { work(); changed(note); }
    catch (error) { message(friendlyError(error)); refresh(); }
}
function applyDraft(d) {
    S.draft = d;
    S.working.career.set(d.career);
    if (d.garage) S.working.garage.set(d.garage);
    S.driver = d.driver; S.money = d.money; S.repair = d.repair;
    S.status = null;
    refresh(true);
}
function undo() { if (!S.working || !S.undo.length) return; if (S.draft) S.redo.push(S.draft); applyDraft(S.undo.pop()); }
function redo() { if (!S.working || !S.redo.length) return; if (S.draft) S.undo.push(S.draft); applyDraft(S.redo.pop()); }

// ---- Opening files --------------------------------------------------------------------------
async function canDiscard() { return !pending() || ask("Kaydedilmemiş değişiklikler silinsin mi?"); }

// entries: [{ file, handle }]
async function openEntries(entries) {
    if (!entries.length) return;
    if (entries.length === 1 && /\.plu2data$/i.test(entries[0].file.name)) {
        try { await importGamePack(entries[0].file); refresh(); toast("Oyun verileri içe aktarıldı."); }
        catch (error) { message(friendlyError(error)); }
        return;
    }
    try {
        let pack, handle = null, name, origin;
        const garage = entries.find(e => e.file.name.toUpperCase() === "GARAGE.DAT");
        if (entries.length === 2 && garage) {
            const career = entries.find(e => e !== garage);
            name = career.file.name;
            origin = { name, career: await readFile(career.file), careerModified: career.file.lastModified,
                garage: await readFile(garage.file), garageModified: garage.file.lastModified };
            pack = packFromOrigin(origin);
        } else if (entries.length === 1) {
            name = entries[0].file.name;
            origin = { name, bytes: await readFile(entries[0].file) };
            pack = await packFromOrigin(origin);
            handle = entries[0].handle ?? null;
        } else throw new SaveError("Tek bir kayıt veya ZIP seç; garaj için kayıt ile GARAGE.DAT'ı birlikte seç.");
        if (!(await canDiscard())) return;
        if (entries.every(e => e.handle)) await rememberRecent("ug2", entries.map(e => e.handle)).catch(() => {});
        S.pack = pack; S.handle = handle; S.fileName = name; S.sources = []; S.origin = origin;
        loadProfile(pack.profiles[0]);
        S.status = { text: name + " açıldı", tone: null };
        if (S.tab === "overview") render();
    } catch (error) { message(friendlyError(error)); }
}
function packFromOrigin(o) {
    return o.garage ? SavePackage.fromPair(o.name, o.career, new Date(o.careerModified), o.garage, new Date(o.garageModified))
        : SavePackage.fromBytes(o.name, o.bytes);
}
// The library card shows this session and "Oturuma dön" brings it back with its pending changes.
function rememberSession() {
    if (!S.working || !S.pack) return;
    const origin = S.pack.isPaired ? S.origin : { name: S.fileName, bytes: S.pack.original };
    if (!origin) return;
    remember("ug2", { profile: S.driver || S.profile.name, pending: pending() },
        { origin, fileName: S.fileName, handle: S.handle, profile: S.pack.profiles.indexOf(S.profile), draft: snapshot(), tab: S.tab });
}
async function resumeSession() {
    const s = await restore("ug2");
    if (!s || !s.origin) return;
    try {
        const pack = await packFromOrigin(s.origin);
        Object.assign(S, { pack, handle: s.handle ?? null, fileName: s.fileName, sources: [], origin: s.origin });
        loadProfile(pack.profiles[Math.max(0, Math.min(s.profile, pack.profiles.length - 1))]);
        if (s.draft) applyDraft(s.draft);
        if (s.tab) S.tab = s.tab;
        S.status = { text: s.fileName + "  ·  oturum geri yüklendi", tone: null };
        refresh(true);
    } catch (error) { console.warn("Oturum geri yüklenemedi", error); }
}
function loadProfile(profile) {
    S.profile = profile;
    S.working = S.pack.open(profile);
    S.checks = S.working.checksums();
    S.verified = S.checks.every(Boolean);
    S.repair = false;
    S.undo = []; S.redo = []; S.draft = null;
    S.driver = S.working.driver; S.money = S.working.money;
    S.slot = clampSlot(S.slot); S.visualSlot = clampSlot(S.visualSlot); S.dynoSlot = clampSlot(S.dynoSlot);
    record();
    refresh(true);
}
const clampSlot = i => S.working ? Math.max(0, Math.min(i, S.working.slotCount - 1)) : 0;

async function chooseSave() {
    if (window.showOpenFilePicker) {
        try {
            const handles = await window.showOpenFilePicker({ multiple: true, id: "ug2-save" });
            const entries = [];
            for (const handle of handles) entries.push({ file: await handle.getFile(), handle });
            return openEntries(entries);
        } catch (error) { if (error.name === "AbortError") return; }
    }
    const list = await pickFiles({ multiple: true });
    return openEntries(list.map(file => ({ file })));
}

async function localSaves() {
    if (!window.showDirectoryPicker) { await chooseSave(); return; }
    let root = await gameFiles.get("ug2-local-directory");
    const list = h("div", { class: "list" });
    const scan = async request => {
        try {
            if (!root || !await permitted(root, request)) { clear(list, h("p", {}, "Kayıt klasörünü seç veya erişim izni ver.")); return; }
            const profiles = [];
            for await (const [name, dir] of root.entries()) {
                if (dir.kind !== "directory") continue;
                try {
                    const career = await dir.getFileHandle(name), file = await career.getFile();
                    let garage = null; try { garage = await dir.getFileHandle("GARAGE.DAT"); } catch {}
                    let integrity = "Kontrol edilemedi";
                    try {
                        const garageFile = garage ? await garage.getFile() : null;
                        const pack = garageFile ? SavePackage.fromPair(name, await readFile(file), new Date(file.lastModified), await readFile(garageFile), new Date(garageFile.lastModified)) : await SavePackage.fromBytes(name, await readFile(file));
                        integrity = pack.open(pack.profiles[0]).checksums().every(Boolean) ? "Sağlam" : "Checksum sorunu";
                    } catch (error) { integrity = "Geçersiz kayıt"; }
                    profiles.push({ name, file, integrity, handles: garage ? [career, garage] : [career] });
                } catch {}
            }
            let selected = null;
            const openSelected = async p => {
                try {
                    const entries = []; for (const handle of p.handles) entries.push({ handle, file: await handle.getFile() });
                    dialog.close(); await openEntries(entries);
                } catch (error) { message(friendlyError(new SaveError("Kayıt açılamadı. Dosya taşınmış veya erişim kaldırılmış olabilir."))); }
            };
            const openButton = button("Seçileni aç", () => { if (selected) openSelected(selected); }, { primary: true });
            openButton.disabled = true;
            const rows = profiles.map(p => {
                const row = button(p.name + (p.handles.length > 1 ? " · GARAGE.DAT" : "") + " · " + new Date(p.file.lastModified).toLocaleString(locale()) + " · " + p.integrity, () => {
                    selected = p; openButton.disabled = false;
                    rows.forEach(item => item.setAttribute("aria-pressed", item === row ? "true" : "false"));
                });
                row.setAttribute("aria-pressed", "false");
                row.addEventListener("dblclick", () => openSelected(p));
                return row;
            });
            clear(list, profiles.length ? [...rows, openButton] : h("p", {}, "Bu klasörde profil bulunamadı."));
        } catch (e) { message(friendlyError(e)); }
    };
    const dialog = panel({ title: "Yerel kayıtlar", text: "%LOCALAPPDATA%\\NFS Underground 2 klasörünü seç.", content: [
        h("div", { class: "row" }, button("Klasör seç…", async () => { try { root = await window.showDirectoryPicker({ id: "ug2-local", mode: "read" }); await gameFiles.put("ug2-local-directory", root); await scan(false); } catch (e) { if (e.name !== "AbortError") message(friendlyError(e)); } }), button("Erişim izni ver", () => scan(true)), button("Dosya seç…", () => { dialog.close(); chooseSave(); })), list] });
    await scan(false);
}

// ---- Game files (GLOBALB.BUN, English.bin) ---------------------------------------------
async function useBun(bytes, remember = true) {
    const catalog = new CareerCatalog(bytes);
    let visual = null;
    try { visual = new VisualCatalog(bytes, S.slotTable); } catch (error) { console.warn(error); }
    S.catalog = catalog; S.visual = visual; S.bun = bytes; S.bunBase64 = null;
    if (remember) await gameFiles.put("GLOBALB.BUN", bytes).catch(() => toast("Oyun dosyası bu tarayıcıda saklanamadı; sayfa yenilenince yeniden seçmen gerekecek."));
}
async function useLanguage(bytes, remember = true) {
    S.language = new SmsLanguage(bytes);
    if (remember) await gameFiles.put("English.bin", bytes).catch(() => {});
}
async function restoreGameFiles() {
    try { const bun = await gameFiles.get("GLOBALB.BUN"); if (bun) await useBun(new Uint8Array(bun), false); } catch (error) { console.warn(error); }
    try { const lang = await gameFiles.get("English.bin"); if (lang) await useLanguage(new Uint8Array(lang), false); } catch (error) { console.warn(error); }
}

async function chooseGameFolder() {
    let bun = null, lang = null;
    if (window.showDirectoryPicker) {
        try {
            const root = await window.showDirectoryPicker({ id: "ug2-game", mode: "read" });
            const find = async (dir, name) => { for await (const [key, item] of dir.entries()) if (key.toLowerCase() === name.toLowerCase()) return item; return null; };
            const global = await find(root, "GLOBAL"), languages = await find(root, "LANGUAGES");
            const bunHandle = global && global.kind === "directory" ? await find(global, "GLOBALB.BUN") : await find(root, "GLOBALB.BUN");
            const langHandle = languages && languages.kind === "directory" ? await find(languages, "English.bin") : null;
            if (bunHandle) bun = await bunHandle.getFile();
            if (langHandle) lang = await langHandle.getFile();
        } catch (error) { if (error.name === "AbortError") return false; throw error; }
    } else {
        const list = await pickFiles({ multiple: true });
        bun = list.find(f => f.name.toUpperCase() === "GLOBALB.BUN") ?? null;
        lang = list.find(f => f.name.toLowerCase() === "english.bin") ?? null;
    }
    if (!bun) throw new SaveError("Seçilen klasörde GLOBAL\\GLOBALB.BUN bulunamadı. Oyunun kurulu olduğu klasörü seç.");
    await useBun(await readFile(bun));
    if (lang) await useLanguage(await readFile(lang));
    return true;
}

async function importGamePack(file) {
    const bytes = await readFile(file);
    if (bytes.length > 69 * 1024 * 1024) throw new SaveError("Oyun verisi paketi çok büyük.");
    const entries = await readZip(bytes), get = name => entries.find(e => e.name === name);
    const bun = get("GLOBALB.BUN"), lang = get("English.bin"), manifest = get("pursuit-u2-v1.sha256");
    if (entries.length !== (manifest ? 3 : 2) || !bun || !lang || !bun.data.length || bun.data.length > 64 * 1024 * 1024 || !lang.data.length || lang.data.length > 4 * 1024 * 1024)
        throw new SaveError("Geçerli bir Pursuit Lab oyun verisi paketi seç.");
    if (manifest) {
        const hashes = new Uint8Array(64);
        hashes.set(new Uint8Array(await crypto.subtle.digest("SHA-256", bun.data)));
        hashes.set(new Uint8Array(await crypto.subtle.digest("SHA-256", lang.data)), 32);
        if (!equal(manifest.data, hashes)) throw new SaveError("Oyun verisi paketinin bütünlük kontrolü başarısız. Yeni bir kopya kullan.");
    }
    new CareerCatalog(bun.data); new SmsLanguage(lang.data);
    await useBun(bun.data); await useLanguage(lang.data);
}
async function exportGamePack() {
    const language = await gameFiles.get("English.bin");
    if (!S.bun || !language) throw new SaveError("Önce oyun kataloğunu ve dil dosyasını seç.");
    const lang = new Uint8Array(language), hashes = new Uint8Array(64);
    hashes.set(new Uint8Array(await crypto.subtle.digest("SHA-256", S.bun)));
    hashes.set(new Uint8Array(await crypto.subtle.digest("SHA-256", lang)), 32);
    const stamp = dateToDos(new Date());
    const entries = [["GLOBALB.BUN", S.bun], ["English.bin", lang], ["pursuit-u2-v1.sha256", hashes]].map(([name, data]) => ({ name, data, date: stamp.date, time: stamp.time, attributes: 0 }));
    download(await writeZip(entries), "Underground-2.plu2data");
}
function openGameFiles() {
    const status = h("div", { class: "stack" });
    const draw = () => clear(status,
        fileRow("Oyun kataloğu", "GLOBAL\\GLOBALB.BUN", S.catalog != null,
            S.catalog ? S.catalog.goals.length + " etkinlik, " + S.catalog.shops.length + " dükkân" + (S.visual ? ", " + formatNumber(S.visual.partCount) + " görsel parça" : "") : "Kariyer, parça kataloğu, SMS adları ve Dyno simülasyonu için gerekli."),
        fileRow("Dil dosyası", "LANGUAGES\\English.bin", S.language != null,
            S.language ? formatNumber(S.language.strings.size) + " metin" : "SMS mesajlarının metinleri için. İsteğe bağlı."));
    draw();
    const run = async work => {
        try { if (await work()) { draw(); refresh(); toast("Oyun dosyaları hazır"); } }
        catch (error) { message(friendlyError(error)); }
    };
    panel({
        title: "Oyun dosyaları",
        text: "Underground 2'nin kurulu olduğu klasörü bir kez seç. Dosyalar bu tarayıcıda saklanır, hiçbir yere gönderilmez.",
        content: [status, h("div", { class: "divider" }),
            h("div", { class: "row" },
                button("Oyun klasörünü seç…", () => run(chooseGameFolder), { primary: true, icon: "open" }),
                button("GLOBALB.BUN seç…", () => run(async () => { const [f] = await pickFiles({ accept: ".bun,.BUN" }); if (!f) return false; await useBun(await readFile(f)); return true; })),
                button("Dil dosyası seç…", () => run(async () => { const [f] = await pickFiles({ accept: ".bin" }); if (!f) return false; await useLanguage(await readFile(f)); return true; })),
                button("Paketi içe aktar…", () => run(async () => { const [f] = await pickFiles({ accept: ".plu2data" }); if (!f) return false; await importGamePack(f); return true; })),
                button("Paketi dışa aktar…", async () => { try { await exportGamePack(); } catch (error) { message(friendlyError(error)); } }),
                button("Unut", () => run(async () => {
                    await gameFiles.remove("GLOBALB.BUN"); await gameFiles.remove("English.bin");
                    S.catalog = S.visual = S.bun = S.bunBase64 = S.language = null; return true;
                }), { ghost: true, icon: "trash" }))],
        actions: [{ text: "Kapat", primary: true }]
    });
}
function fileRow(title, path, ok, detail) {
    return h("div", { class: "row", style: { alignItems: "flex-start" } },
        h("span", { class: "pill " + (ok ? "good" : "warn"), style: { marginTop: "2px" } }, ok ? "HAZIR" : "YOK"),
        h("div", { class: "grow" }, h("strong", {}, title), h("span", { class: "help" }, "   " + path), h("div", { class: "help" }, detail)));
}
const needGame = text => h("div", { class: "row", style: { padding: "14px 0" } },
    h("span", { class: "muted grow" }, text), button("Oyun dosyalarını seç…", openGameFiles, { icon: "open" }));

// ---- Saving, exporting, backups -------------------------------------------------------------
function prepared() {
    if (!editable() || !valid()) throw new SaveError("Önce kaydın bütünlüğünü kontrol et.");
    const copy = new UndergroundSave(S.working.career);
    if (S.working.garage) { copy.garage = S.working.garage.slice(); copy.finish(); }
    copy.changeProfile(S.driver, S.money);
    return copy;
}

function compareProfiles(old, next) {
    const lines = [];
    if (next.driver !== old.driver) lines.push("Sürücü adı  " + old.driver + " → " + next.driver);
    if (next.money !== old.money) lines.push("Para  " + formatNumber(old.money) + " → " + formatNumber(next.money));
    if (next.stage !== old.stage) lines.push("Kariyer aşaması  " + stageName(old.stage) + " → " + stageName(next.stage));
    try {
        const count = Math.min(CareerCatalog.dealerCount(old.career), CareerCatalog.dealerCount(next.career));
        let changed = 0;
        for (let i = 0; i < count; i++) {
            const at = 0x30 + i * 24;
            if (!equal(old.career.subarray(at, at + 4), next.career.subarray(at, at + 4))) changed++;
        }
        if (changed) lines.push(changed + " bayi stok kaydının etkinlik durumu değişti");
    } catch { /* unreadable dealer list */ }
    try {
        if (S.catalog) {
            const a = CareerCatalog.saved(old.career), b = CareerCatalog.saved(next.career);
            const done = S.catalog.goals.filter(g => !CareerCatalog.isComplete(old.career, a, g.hash) && CareerCatalog.isComplete(next.career, b, g.hash));
            const reverted = S.catalog.goals.filter(g => CareerCatalog.isComplete(old.career, a, g.hash) && !CareerCatalog.isComplete(next.career, b, g.hash));
            const counts = goals => goals.filter(g => g.kind !== 4).length + " etkinlik ve " + goals.filter(g => g.kind === 4).length + " fotoğraf hedefi";
            if (done.length) lines.push(counts(done) + " tamamlandı");
            if (reverted.length) lines.push(counts(reverted) + " tamamlanmamış duruma döner");
            const shops = S.catalog.newlyDiscovered(old.career, next.career);
            const hidden = S.catalog.newlyDiscovered(next.career, old.career);
            if (shops) lines.push(shops + " dükkân keşfedildi");
            if (hidden) lines.push(hidden + " dükkân keşfedilmemiş duruma döner");
        }
    } catch { /* unreadable career list */ }
    try {
        const a = SmsInbox.read(old.career, null), b = SmsInbox.read(next.career, null);
        const n = a.filter((m, i) => b[i] && m.read !== b[i].read).length;
        if (n) lines.push(n + " mesajın okunma durumu değişti");
    } catch { /* inbox unreadable */ }
    if (old.slotCount !== next.slotCount) lines.push("Garaj kapasitesi  " + old.slotCount + " → " + next.slotCount);
    for (let i = 0; i < Math.min(old.slotCount, next.slotCount); i++) {
        const y = "Yuva " + (i + 1) + "  ·  ";
        if (old.hasCar(i) && next.hasCar(i) && old.model(i) !== next.model(i)) lines.push(y + modelName(old.model(i)) + " → " + modelName(next.model(i)));
        if (!old.hasCar(i) && next.hasCar(i)) lines.push(y + modelName(next.model(i)) + " eklendi");
        if (old.hasCar(i) && !next.hasCar(i)) lines.push(y + modelName(old.model(i)) + " çıkarıldı");
        if (old.locked(i) !== next.locked(i)) lines.push(y + (next.locked(i) ? "Kilitlendi" : "Kilit açıldı"));
        if (!old.hasCar(i) || !next.hasCar(i)) continue;
        const visuals = VISUAL_GROUPS.filter((_, g) => old.visualDiffers(i, next, i, g));
        if (visuals.length) lines.push(y + visuals.join(", "));
        const setups = DYNO_SETUPS.filter((_, d) => !equal(old.readCurve(i, d, false), next.readCurve(i, d, false)) ||
            !equal(old.readCurve(i, d, true), next.readCurve(i, d, true)) || !equal(old.readDynoParameters(i, d), next.readDynoParameters(i, d)));
        if (setups.length) lines.push(y + "Dyno " + setups.join(", "));
        const unlocked = UNLOCK_NAMES.filter((_, c) => old.unlockCount(i, c) !== next.unlockCount(i, c));
        if (unlocked.length) lines.push(y + "Parça kilitleri " + unlocked.join(", "));
        const uniques = UNIQUE_NAMES.filter((_, p) => old.unique(i, p) !== next.unique(i, p));
        if (uniques.length) lines.push(y + uniques.join(", "));
        const parts = S.performance.filter(p => old.installed(i, p.id) !== next.installed(i, p.id))
            .map(p => p.name + (next.installed(i, p.id) === 1 ? " eklendi" : " çıkarıldı"));
        if (parts.length) lines.push(y + parts.join(", "));
    }
    return lines;
}
function reviewLines() {
    const lines = compareProfiles(S.pack.open(S.profile), prepared());
    if (S.repair) lines.unshift("Checksum onarımı");
    return lines;
}
const reviewList = lines => h("ul", { class: "list", style: { listStyle: "none", margin: 0, padding: "4px 0", maxHeight: "320px" } },
    lines.length ? lines.map(line => h("li", { class: "item", style: { cursor: "default" } }, h("span", { class: "grow", style: { whiteSpace: "normal" } }, line)))
        : h("li", { class: "empty" }, "Kayda yazılacak değişiklik yok."));

function showReview() {
    try { panel({ title: "Değişiklikler", text: "Kaydedildiğinde dosyaya yazılacaklar:", content: reviewList(reviewLines()) }); }
    catch (error) { message(friendlyError(error)); }
}

async function saveOrExport() {
    if (!S.working || $.save.disabled) return;
    let lines;
    try { lines = reviewLines(); } catch (error) { return message(friendlyError(error)); }
    const exportOnly = requiresExport();
    const inPlace = !exportOnly && S.handle && S.handle.createWritable;
    const how = exportOnly ? "Değişiklikler yeni bir dosya olarak dışa aktarılacak."
        : inPlace ? "Önce açtığın dosyanın bir yedeği bu tarayıcıda saklanır, sonra dosya güncellenir."
        : "Bu tarayıcı açtığın dosyanın üzerine yazamıyor. Düzenlenmiş kayıt indirilecek; oyundaki dosyanın yerine koy. Eski hâli bu tarayıcıda yedek olarak saklanır.";
    const go = !preferences().confirmSave || await panel({ title: exportOnly ? "Dışa aktar" : "Yedekle ve kaydet", text: how, content: reviewList(lines),
        actions: [{ text: "Vazgeç", value: false }, { text: exportOnly ? "Dışa aktar" : "Yedekle ve kaydet", primary: true, value: true, icon: "save" }] }).done;
    if (!go) return;
    if (exportOnly) return exportCopy(true);
    try {
        const index = S.pack.profiles.indexOf(S.profile);
        const bytes = await S.pack.build(S.profile, prepared());
        // Permission and the "changed on disk" check first, so a refused or stale save leaves no backup.
        if (inPlace) {
            if ((await S.handle.queryPermission({ mode: "readwrite" })) !== "granted" &&
                (await S.handle.requestPermission({ mode: "readwrite" })) !== "granted")
                throw new SaveError("Tarayıcı dosyaya yazma izni vermedi. Değişiklikler kaybolmadı; tekrar dene veya Dışa aktar'ı kullan.");
            const disk = new Uint8Array(await (await S.handle.getFile()).arrayBuffer());
            if (!equal(disk, S.pack.original)) return await saveConflict();
        }
        // The old file is kept first: in this browser, or as a download when storage is unavailable.
        try { await backups.add({ game: "ug2", name: S.fileName, profile: S.profile.name, bytes: S.pack.original }); }
        catch { download(S.pack.original, S.fileName + ".bak"); }
        let note;
        if (inPlace) {
            const writer = await S.handle.createWritable();
            await writer.write(bytes); await writer.close();
            note = "Kaydedildi  ·  Eski hâli Yedekler'de";
        } else {
            download(bytes, S.fileName);
            note = "İndirildi: " + S.fileName + "  ·  Oyundaki dosyanın yerine koy";
        }
        const reopened = await SavePackage.fromBytes(S.fileName, bytes);
        S.pack = reopened;
        loadProfile(reopened.profiles[Math.max(0, Math.min(index, reopened.profiles.length - 1))]);
        S.status = { text: note, tone: "good" };
        refresh();
        $.health.classList.remove("flash"); void $.health.offsetWidth; $.health.classList.add("flash");
    } catch (error) { message(friendlyError(error)); }
}

async function saveConflict() {
    const action = await panel({ title: "Dosya değişti", text: "Kayıt başka bir program tarafından değiştirildi. Üzerine yazılmadı.", actions: [
        { text: "Düzenlemeye dön", value: "cancel" },
        { text: "Kopyayı dışa aktar", value: "export" },
        { text: "Diskteki hâli aç", value: "reopen", primary: true }
    ] }).done;
    if (action === "export") return exportCopy();
    if (action !== "reopen" || !await canDiscard()) return;
    const oldName = S.profile.name;
    const file = await S.handle.getFile();
    const pack = await SavePackage.fromBytes(file.name, await readFile(file));
    S.pack = pack;
    loadProfile(pack.profiles.find(p => p.name.toLowerCase() === oldName.toLowerCase()) || pack.profiles[0]);
}

async function exportCopy(confirmed = false) {
    try {
        const next = prepared();
        const zip = S.pack.exportsZip;
        if (!zip && next.driver !== S.working.driver && (/["<>|:*?\\/\u0000-\u001f]/.test(next.driver) || next.driver.replace(/[ .]+$/, "") !== next.driver))
            throw new SaveError("Yeni profil adı Windows’ta dosya adı olarak kullanılamıyor.");
        const name = zip ? S.fileName.replace(/\.[^.]*$/, "") + "-pursuit.zip" : next.driver;
        const bytes = await S.pack.build(S.profile, next);
        if (window.showSaveFilePicker && !confirmed) {
            try {
                const handle = await window.showSaveFilePicker({ suggestedName: name, id: "ug2-export" });
                if (!zip && next.driver !== S.working.driver && handle.name.toLowerCase() !== next.driver.toLowerCase())
                    throw new SaveError("Dosya adı yeni sürücü adıyla aynı olmalı.");
                const writer = await handle.createWritable(); await writer.write(bytes); await writer.close();
                S.status = { text: "Kopya dışa aktarıldı  ·  " + handle.name, tone: "good" };
                return refresh();
            } catch (error) { if (error.name === "AbortError") return; throw error; }
        }
        download(bytes, name);
        S.status = { text: "Kopya indirildi  ·  " + name + (zip ? "" : "  ·  Dosya adı sürücü adıyla aynı kalmalı"), tone: "good" };
        refresh();
    } catch (error) { message(friendlyError(error)); }
}

async function backupPackage() {
    if (S.pack.isPaired) return { name: S.fileName + "-yedek.zip", bytes: await S.pack.build(S.profile, S.pack.open(S.profile)) };
    return { name: S.fileName, bytes: S.handle ? await readFile(await S.handle.getFile()) : S.pack.original.slice() };
}
async function backupSave(b) {
    const prior = await SavePackage.fromBytes(b.name, new Uint8Array(b.bytes));
    if (S.pack.isPaired ? !prior.isZip : prior.isZip !== S.pack.isZip) throw new SaveError("Yedek türü açık dosyayla eşleşmiyor.");
    return prior;
}
async function compareBackup(b) {
    try {
        const prior = await backupSave(b);
        const current = S.pack.isPaired ? S.pack : await SavePackage.fromBytes(S.fileName, (await backupPackage()).bytes);
        const lines = [];
        for (const profile of current.profiles) {
            let match = prior.profiles.find(p => p.name.toLowerCase() === profile.name.toLowerCase());
            if (!match && current.profiles.length === 1 && prior.profiles.length === 1) match = prior.profiles[0];
            if (!match) { lines.push(profile.name + "  ·  Yedekte yok"); continue; }
            const old = current.open(profile), next = prior.open(match), changes = compareProfiles(old, next);
            const a = old.checksums(), z = next.checksums();
            if (!equal(a, z)) changes.push("Kayıt bütünlüğü  " + (a.every(Boolean) ? "Sağlam" : "Sorunlu") + " → " + (z.every(Boolean) ? "Sağlam" : "Sorunlu"));
            if (!changes.length && (!equal(old.career, next.career) || (old.garage && next.garage && !equal(old.garage, next.garage)))) changes.push("Diğer kayıt alanlarında fark var.");
            if (changes.length && current.isZip) lines.push(profile.name);
            lines.push(...changes);
        }
        if (current.isZip && current.profiles.length + prior.profiles.length > 2)
            for (const profile of prior.profiles) if (!current.profiles.some(p => p.name.toLowerCase() === profile.name.toLowerCase())) lines.push(profile.name + "  ·  Yedekten geri gelir");
        panel({ title: "Yedeği karşılaştır", text: "Diskteki kayıt → Seçili yedek. Kaydedilmiş değerler karşılaştırılır.", content: reviewList(lines.length ? lines : ["Değişiklik yok."]) });
    } catch (error) { message(friendlyError(error)); }
}
async function restoreU2Backup(b, dialog) {
    try {
        const prior = await backupSave(b);
        if (!(await canDiscard())) return;
        if (!await ask(new Date(b.date).toLocaleString(locale()) + " tarihli yedek geri yüklensin mi?", "Yedeğe dön")) return;
        const inPlace = !S.pack.isPaired && S.handle && S.handle.createWritable;
        if (inPlace && !await permitted(S.handle, true, "readwrite")) throw new SaveError("Tarayıcı dosyaya yazma izni vermedi.");
        const current = await backupPackage();
        await backups.add({ game: "ug2", name: current.name, source: S.fileName, profile: S.profile.name, bytes: current.bytes });
        if (inPlace) {
            const writer = await S.handle.createWritable();
            await writer.write(new Uint8Array(b.bytes)); await writer.close();
            const oldName = S.profile.name;
            S.pack = prior;
            loadProfile(prior.profiles.find(p => p.name.toLowerCase() === oldName.toLowerCase()) || prior.profiles[0]);
            S.status = { text: "Yedek geri yüklendi  ·  Önceki dosya Yedekler'de", tone: "good" }; refresh();
        } else { download(b.bytes, S.pack.isPaired ? b.name : S.fileName); toast("Yedek indirildi. Oyundaki dosyanın yerine koy."); }
        dialog.close();
    } catch (error) { message(friendlyError(error)); }
}
async function openBackups() {
    const load = async () => (await backups.list("ug2")).filter(b => (b.source || b.name) === S.fileName);
    const list = await load();
    const body = h("div", { class: "list", style: { maxHeight: "360px" } });
    const draw = items => clear(body, items.length ? items.map(b => h("div", { class: "item", style: { cursor: "default" } },
        h("div", { class: "grow" }, h("strong", {}, b.name), h("div", { class: "help" }, new Date(b.date).toLocaleString(locale()) + "  ·  " + formatNumber(b.bytes.length) + " bayt")),
        button("Karşılaştır…", () => compareBackup(b), { small: true }),
        button("Yedeğe dön", () => restoreU2Backup(b, dialog), { small: true }),
        button("İndir", () => download(b.bytes, b.name), { small: true, icon: "download" }),
        button("Aç", async () => { dialog.close(); await openEntries([{ file: new File([b.bytes], b.name) }]); }, { small: true }),
        button("Sil", async () => { if (await ask("Bu yedek kalıcı olarak silinsin mi? Geri alınamaz.", "Yedeği sil")) { await backups.remove(b.id); draw(await load()); } }, { small: true, ghost: true, icon: "trash" })))
        : h("div", { class: "empty" }, "Henüz yedek yok. Her kaydetmeden önce dosyanın eski hâli burada saklanır."));
    draw(list);
    const dialog = panel({ title: "Yedekler", text: "Kaydetmeden önce saklanan kayıtlar. Yalnızca bu tarayıcıda durur.", content: body,
        actions: [{ text: "Şimdi yedek al", close: false, onClick: async () => {
            if (!S.pack) { await message("Önce bir kayıt aç."); return false; }
            try {
                const current = await backupPackage();
                await backups.add({ game: "ug2", name: current.name, source: S.fileName, profile: S.profile.name, bytes: current.bytes });
                draw(await load());
                toast("Yedek alındı.");
            } catch (error) { message(friendlyError(error)); }
            return false;
        } }, { text: "Kapat", primary: true }] });
}

// ---- Frame: header, tabs, footer ----------------------------------------------------------
function buildFrame() {
    document.body.classList.add("ug2");
    const root = document.getElementById("app");
    $.profiles = choice([], { label: "Açık profil", onChange: async i => {
        const next = S.pack.profiles[i];
        if (next === S.profile) return;
        if (await canDiscard()) loadProfile(next); else $.profiles.value = String(S.pack.profiles.indexOf(S.profile));
    } });
    $.health = h("button", { class: "health", type: "button", title: "Kayıt bütünlüğü. Ayrıntı için tıkla.", onclick: showIntegrity }, h("i", { class: "dot" }, "?"), h("span", {}, "Kayıt yok"));
    $.state = h("div", { class: "state" });
    $.tabs = h("div", { class: "tabs", role: "tablist" });
    $.underline = h("div", { class: "underline" });
    $.tabButtons = TABS.map((tab, i) => {
        const b = h("button", { class: "tab", role: "tab", type: "button", "aria-selected": "false", title: "Ctrl+" + (i + 1), onclick: () => select(tab.id) },
            icon(tab.icon, 29), h("span", {}, tab.name));
        $.tabs.append(b);
        return b;
    });
    $.tabs.append($.underline);
    // The desktop window's two header rows: wordmark, game and app buttons; then the open
    // profile, Kayıt aç and the health badge.
    const settingsButton = h("button", { type: "button", class: "btn", title: "Ayarlar", onclick: openSettings }, gear(), h("span", {}, "Ayarlar"));
    const games = h("a", { class: "btn", href: "index.html", title: "Oyun kütüphanesi", style: { textDecoration: "none" } }, h("span", {}, "‹ Oyunlar"));
    const top = h("header", { class: "top" },
        h("div", { class: "head1" },
            h("a", { class: "brand", href: "index.html", title: "Oyun kütüphanesi" }, wordmark(), h("span", { class: "rule" }), h("span", { class: "game" }, "Underground 2")),
            h("div", { style: { flex: 1 } }),
            button("Oyun verileri…", openGameFiles), settingsButton, games),
        h("div", { class: "head2" }, h("div", { class: "grow" }, $.profiles), window.showDirectoryPicker ? button("Yerel kayıtlar ▾", localSaves) : null, recentButton(async item => { const entries = []; for (const handle of item.handles) entries.push({ handle, file: await handle.getFile() }); await openEntries(entries); }, "ug2"), button("Kayıt aç", chooseSave, { icon: "open" }), $.health),
        $.state, $.tabs);
    $.page = h("main", { class: "page", id: "page" });
    $.status = h("div", { class: "status" });
    $.backups = button("Yedekler…", openBackups, { icon: "reset" });
    $.undo = button("Geri al", undo, { icon: "undo", title: "Son değişikliği geri al (Ctrl+Z)  ·  Yinele: Ctrl+Y" });
    $.reset = button("Hazırlığı sıfırla", async () => { if (pending() && await canDiscard()) loadProfile(S.profile); });
    $.review = button("Değişiklikleri gör", showReview, { icon: "list" });
    $.export = button("Dışa aktar…", () => exportCopy(false), { icon: "export" });
    $.save = button("Yedekle ve kaydet", saveOrExport, { primary: true, icon: "save" });
    const foot = h("footer", { class: "foot" }, h("div", { class: "card" }, $.status, $.backups, $.undo, $.reset, $.review, $.export, $.save));
    root.append(h("div", { class: "app" }, top, $.page, foot));
    window.addEventListener("resize", placeUnderline);
}

function placeUnderline() {
    const active = $.tabButtons[TABS.findIndex(t => t.id === S.tab)];
    moveUnderline($.underline, S.working ? active : null);
}

function select(id) {
    if (!S.working || id === S.tab) return;
    const direction = Math.sign(TABS.findIndex(t => t.id === id) - TABS.findIndex(t => t.id === S.tab)) || 1;
    // The tab fill follows the click at once; the page then slides in.
    $.tabButtons.forEach((b, i) => b.setAttribute("aria-selected", String(TABS[i].id === id)));
    transitionPage($.page, () => { S.tab = id; render(false, true); }, direction);
}

function refresh(full = false) {
    rememberSession();
    const w = S.working;
    // Header
    // The profile box always shows the open profile, as in the desktop window.
    $.profiles.disabled = !S.pack;
    $.profiles.fill(S.pack ? S.pack.profiles.map(p => p.name.split("/").filter(Boolean).pop() ?? p.name) : ["Kayıt seçilmedi"], S.pack ? S.pack.profiles.indexOf(S.profile) : 0);
    $.health.className = "health" + (!w ? "" : S.verified ? " ok" : " fix");
    $.health.querySelector("span").textContent = !w ? "Kontrol yok" : S.verified ? "Kayıt sağlam" : S.repair ? "Onarım hazır" : "Kayıtta sorun";
    $.health.querySelector(".dot").textContent = !w ? "?" : S.verified ? "✓" : "!";
    $.state.textContent = !w ? "Underground 2 kariyer kaydı, tarayıcı yedeği (ZIP) ya da kayıt + GARAGE.DAT aç." :
        (S.pack.isPaired ? "Kayıt + GARAGE.DAT" : S.pack.isZip ? "Profil ZIP'i" : "Kariyer kaydı") + "   ·   " + S.fileName;
    $.tabButtons.forEach((b, i) => { b.disabled = !w; b.setAttribute("aria-selected", String(w != null && TABS[i].id === S.tab)); });
    // Footer (RefreshDraftState)
    const isPending = pending(), canWrite = editable() && valid(), exportOnly = requiresExport();
    $.undo.disabled = !S.undo.length;
    $.review.disabled = !(canWrite && isPending);
    $.reset.disabled = !isPending;
    $.backups.disabled = false;
    setButtonText($.save, exportOnly ? (S.pack.isPaired ? "ZIP olarak dışa aktar" : "Yeni adla dışa aktar") : "Yedekle ve kaydet");
    if (isPending) setButtonText($.save, (exportOnly ? (S.pack.isPaired ? "ZIP olarak dışa aktar" : "Yeni adla dışa aktar") : "Yedekle ve kaydet") + " (" + Math.max(1, S.undo.length) + ")");
    $.tabButtons.forEach(b => b.classList.toggle("has-pending", isPending && b.getAttribute("aria-selected") === "true"));
    $.save.disabled = !(canWrite && (isPending || (S.pack && S.pack.isPaired)));
    $.export.disabled = !canWrite;
    $.export.classList.toggle("hidden", exportOnly);
    let text, tone;
    if (!w) { text = "Bir kariyer kaydı veya tarayıcı yedeği aç."; tone = null; }
    else if (S.profile.note) { text = S.profile.note; tone = "warn"; }
    else if (!valid()) { text = "Checksum hatası var. Kaydetmeden önce onar."; tone = "warn"; }
    else if (isPending) {
        text = S.pack.isPaired ? "Kariyer ve garajı birlikte ZIP olarak dışa aktar." : !S.pack.exportsZip && S.driver !== w.driver ?
            "Ad değişikliği için Dışa aktar’ı kullan." : (S.status && S.status.tone === "warn" ? S.status.text : "Değişiklikler kaydedilmeyi bekliyor.");
        tone = "warn";
    } else if (S.status && S.status.tone === "good") { text = S.status.text; tone = "good"; }
    else { text = "Kayıt bütünlüğü doğrulandı  ·  " + w.slotCount + " garaj yuvası"; tone = "good"; }
    $.status.textContent = text;
    $.status.className = "status" + (tone ? " " + tone : "");
    $.status.title = text;
    render(false, full);
}

// Re-draws the open page. Fields being typed in are left alone (only labels update).
function render(animate = false, force = false) {
    const numbers = captureNumbers($.page);
    placeUnderline();
    if (!S.working) { clear($.page, emptyPage()); return; }
    const focused = document.activeElement;
    if (!animate && !force && focused && $.page.contains(focused) && focused.matches("input[type=text]")) { updateLive(); return; }
    const tab = TABS.find(t => t.id === S.tab);
    const top = $.page.scrollTop;
    live = [];
    const content = h("div", { class: animate ? "reveal" : "" },
        h("div", { class: "page-title" }, h("h1", {}, tab.title), h("p", {}, tab.text)), PAGES[S.tab]());
    clear($.page, content);
    countNumbers(numbers, $.page);
    if (!animate) $.page.scrollTop = top; else $.page.scrollTop = 0;
    requestAnimationFrame(placeUnderline);
}
let live = [];
function updateLive() { const numbers = captureNumbers($.page); for (const update of live) update(); countNumbers(numbers, $.page); }

function emptyPage() {
    return h("div", { class: "reveal", style: { maxWidth: "760px", margin: "6vh auto 0" } },
        h("div", { class: "card", style: { padding: "34px 36px" } },
            h("span", { class: "pill accent" }, "NEED FOR SPEED: UNDERGROUND 2"),
            h("h1", { style: { fontSize: "var(--t-title)", margin: "14px 0 8px" } }, "Kariyer kaydını aç"),
            h("p", { class: "muted", style: { margin: "0 0 22px" } },
                "Kaydını seç ya da bu sayfaya sürükle. Dosya bilgisayarından çıkmaz; okuma, düzenleme ve kaydetme bu tarayıcıda olur."),
            h("div", { class: "row" }, button("Kayıt aç", chooseSave, { primary: true, icon: "open" }), button("Oyun dosyaları", openGameFiles, { icon: "file" })),
            h("div", { class: "divider" }),
            h("div", { class: "grid", style: { gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))" } },
                hint("Oyunun kaydı", "%LOCALAPPDATA%\\NFS Underground 2\\<profil>\\<profil>"),
                hint("10 yuvalı garaj", "Kayıt dosyasıyla aynı klasördeki GARAGE.DAT'ı da birlikte seç."),
                hint("Tarayıcı sürümü", "nfsu2-web'den indirilen yedek ZIP'i doğrudan aç."))));
}
const hint = (title, text) => h("div", {}, h("div", { class: "tag" }, title), h("div", { style: { marginTop: "4px", wordBreak: "break-word" } }, text));

function showIntegrity() {
    if (!S.working) return chooseSave();
    const rows = CHECK_NAMES.map((name, i) => h("div", { class: "row" }, h("span", { class: "pill " + (S.checks[i] ? "good" : "warn") }, S.checks[i] ? "TAMAM" : "HATALI"), h("span", {}, name)));
    const actions = [{ text: "Kapat", value: null }];
    if (!S.verified && editable() && !S.repair) actions.push({ text: "Onarımı hazırla", primary: true, onClick: () => { S.repair = true; changed("Checksum onarımı kayda hazırlandı."); } });
    panel({ title: "Kayıt bütünlüğü", text: S.verified ? "Oyunun üç kontrolü de doğru." : "Oyun bu kaydı bozuk sayabilir. Kaydederken kontroller yeniden hesaplanır.",
        content: h("div", { class: "stack" }, rows), actions, small: true });
}

// ---- Pages ------------------------------------------------------------------------------------
const PAGES = {};
const card = (title, help, ...children) => h("section", { class: "card" }, title ? h("h2", {}, title) : null, help ? h("p", { class: "help", style: { margin: "4px 0 16px" } }, help) : null, children);
const columns = (min, ...children) => h("div", { class: "grid", style: { gridTemplateColumns: "repeat(auto-fit, minmax(" + min + "px, 1fr))", alignItems: "start" } }, children);

PAGES.overview = () => {
    const w = S.working;
    const occupied = Array.from({ length: w.slotCount }, (_, i) => i).filter(i => w.hasCar(i)).length;
    let races = "—", unread = "—";
    if (S.catalog) {
        try {
            const events = CareerCatalog.saved(w.career);
            const list = S.catalog.goals.filter(g => g.kind !== 4);
            races = list.filter(g => CareerCatalog.isComplete(w.career, events, g.hash)).length + " / " + list.length;
        } catch { /* unreadable */ }
    }
    try { unread = String(SmsInbox.read(w.career, null).filter(m => m.unread).length); } catch { /* unreadable */ }
    const name = h("div", { class: "name", style: { overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap", margin: "12px 0 10px" } });
    const money = h("strong");
    live.push(() => { name.textContent = S.driver || "İsimsiz profil"; money.textContent = formatNumber(S.money) + " $"; });
    // Plates as in BuildProfileSummary: game icon, small caps label, figure; the first has the accent edge.
    const tile = (label, value, iconName, accent = false) => h("div", { class: "card", style: { display: "flex", gap: "12px", alignItems: "center", padding: "12px 14px", minHeight: "66px",
            border: "1px solid var(--line-soft)", borderLeft: accent ? "3px solid var(--accent)" : "1px solid var(--line-soft)" } },
        icon(iconName, 38),
        h("div", { style: { minWidth: 0 } }, h("div", { class: "tag" }, label), h("div", { style: { fontWeight: 700, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis", marginTop: "2px" } }, value)));
    const hero = h("section", { class: "hero", style: { padding: "18px 26px 20px" } },
        h("span", { class: "dossier" }, "KARİYER DOSYASI"), name,
        h("div", { class: "accent", style: { fontWeight: 400, fontSize: "14px" } }, "BAYVIEW   ·   " + stageName(w.stage)));

    const driver = textField({ value: S.driver, label: "Sürücü adı", maxLength: 31, onInput: v => { S.driver = v; changed(); } });
    const moneyField = numberField({ value: S.money, min: -2147483648, max: 2147483647, step: 1000, label: "Para", onChange: v => { S.money = v; changed(); } });
    live.push(() => { if (document.activeElement !== moneyField.input) moneyField.set(S.money); });
    [driver.input, moneyField.input].forEach(i => { i.disabled = !editable(); });
    const profile = card("Sürücü profili", null,
        h("label", { class: "label", style: { marginTop: "12px" } }, "Sürücü adı"), driver,
        h("label", { class: "label", style: { marginTop: "16px" } }, "Para"), moneyField,
        h("div", { style: { marginTop: "14px" } },
            Object.assign(button("+100.000 $", () => { S.money = Math.min(2147483647, S.money + 100000); changed(); render(); }), { disabled: !editable() })),
        h("div", { style: { marginTop: "18px" } },
            Object.assign(button("Checksum’ları onar", () => { S.repair = true; changed("Checksum onarımı kayda hazırlandı."); }, { icon: "reset" }), { disabled: !editable() || valid() })),
        S.pack.isZip && !S.pack.isPaired ? h("p", { class: "help", style: { marginTop: "14px" } }, "Tarayıcı profili adı 1–7 ASCII harf veya rakam olmalı.") : null);
    const integrity = S.repair ? "Onarım kayda hazırlanıyor" : S.verified ? "Üç kontrol de başarılı" :
        "Onarım gerekiyor · " + CHECK_NAMES.filter((_, i) => !S.checks[i]).join(", ");
    const summary = h("section", { class: "card", style: { display: "flex", flexDirection: "column" } }, h("h2", {}, "Kayıt özeti"),
        h("div", { style: { display: "grid", gridTemplateColumns: "217px 1fr", marginTop: "24px" } },
            h("div", {}, h("div", { class: "label" }, "Garaj"), h("div", {}, occupied + " / " + w.slotCount + " yuva dolu")),
            h("div", {}, h("div", { class: "label" }, "Kariyer"), h("div", {}, stageName(w.stage)))),
        h("div", { class: "label", style: { marginTop: "48px" } }, "Kayıt bütünlüğü"),
        h("div", { class: S.verified ? "good" : "warn" }, integrity),
        h("div", { class: "row", style: { marginTop: "auto", paddingTop: "24px" } },
            button("Garajı aç", () => select("garage"), { icon: "garage" }), button("Kariyeri aç", () => select("career"), { icon: "career" })));
    updateLive();
    return h("div", { class: "stack ug2-overview", style: { gap: "10px" } }, hero,
        h("div", { class: "grid profile-strip", style: { gridTemplateColumns: "repeat(auto-fit, minmax(160px, 1fr))", gap: "8px" } },
            tile("Bakiye", money, "profile", true), tile("Garaj", occupied + " / " + w.slotCount, "garage"),
            tile("Aşama", w.stage === 6 ? "Tamamlandı" : String(w.stage), "career"), tile("Yarışlar", races, "flag"), tile("Okunmamış SMS", unread, "mail")),
        h("div", { class: "grid", style: { gridTemplateColumns: "326px minmax(0, 1fr)", gap: "14px", alignItems: "stretch" }, "data-wrap": "" }, profile, summary));
};

// --- Career ---
const KIND_NAMES = ["Giriş", "URL", "Sponsor", "Yarış", "Fotoğraf"];
// CareerBrowser.GoalIcon: the race type's own game icon.
function goalIcon(goal) {
    if (goal.kind === 4) return "speedtrap";
    if (goal.kind === 2) return "sponsor";
    if (goal.kind === 1) return "url";
    const name = goal.name.toLowerCase();
    return ["circuit", "sprint", "drag", "drift", "streetx"].find(key => name.includes(key)) ?? "circuit";
}
function goalName(goal) {
    if (goal.kind === 4) return goal.name;
    const name = goal.name;
    if (name.toUpperCase().startsWith("DDAY_EVENT_")) return "Giriş etkinliği " + name.substring(11);
    const keys = ["CIRCUIT", "SPRINT", "DRAG", "DRIFT", "STREETX", "URL", "SPONSOR"], labels = ["Tur yarışı", "Sprint", "Drag", "Drift", "Street X", "URL", "Sponsor"];
    for (let i = 0; i < keys.length; i++)
        if (name.toUpperCase().includes(keys[i])) {
            const last = name.split("_").pop();
            return labels[i] + (/^-?\d+$/.test(last) ? " " + (parseInt(last, 10) + 1) : " · " + last);
        }
    return name.replace(/_/g, " ");
}
PAGES.career = () => {
    const w = S.working;
    const picker = choice(STAGES, { label: "Hedef kariyer aşaması", onChange: () => { prepare.disabled = !editable() || Number(picker.value) === w.stage; } });
    picker.fill(STAGES, w.stage < STAGES.length ? w.stage : 0);
    picker.disabled = !editable();
    picker.style.width = "250px";
    const prepare = button("Aşamayı hazırla", () => edit(() => w.setStage(Number(picker.value)), "Kariyer aşaması hazırlandı."), { primary: true });
    prepare.disabled = true;
    // Desktop stage card: the active stage, then the picker and the button on the same row.
    const stageCard = h("section", { class: "card", style: { padding: "12px 20px 14px" } },
        h("div", { class: "row", style: { gap: "14px" } },
            h("h2", { class: "accent", style: { fontSize: "var(--t-card)", width: "330px", whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" } }, "Etkin aşama  ·  " + stageName(w.stage)),
            picker, prepare),
        h("div", { class: "help", style: { marginTop: "8px" } }, "Yarışlar ve dükkânlar oyunun kendi ilerleme koşullarına bağlıdır."));
    if (!S.catalog) return h("div", { class: "stack" }, stageCard, card("Yarışlar ve fotoğraf hedefleri", null,
        needGame("Etkinlik listesi, dükkân işaretleri ve %100 kariyer için oyunun GLOBALB.BUN dosyası gerekli."), button("Kilit koşulları…", openCareerAccess, { icon: "unlock" })));

    let events = null, error = null;
    try { events = CareerCatalog.saved(w.career); } catch (e) { error = e.message; }
    const f = S.careerFilter;
    const stageFilter = choice(["Tüm aşamalar"].concat(STAGES.slice(0, 6)), { label: "Yarışların aşaması", onChange: v => { f.stage = v; render(); } });
    stageFilter.fill(["Tüm aşamalar"].concat(STAGES.slice(0, 6)), f.stage);
    const kindFilter = choice(["Tüm türler", "Yarışlar", "URL", "Sponsor", "Fotoğraf"], { label: "Etkinlik türü", onChange: v => { f.kind = v; render(); } });
    kindFilter.fill(["Tüm türler", "Yarışlar", "URL", "Sponsor", "Fotoğraf"], f.kind);
    const search = textField({ value: f.search, label: "Etkinlik ara", placeholder: "Etkinlik ara", onInput: v => { f.search = v; drawList(); } });
    search.style.width = "220px";
    const kinds = [null, [0, 3], [1], [2], [4]];
    const list = h("div", { class: "list career-events", style: { maxHeight: "min(52vh, 460px)" }, role: "listbox", "aria-label": "Kariyer etkinlikleri" });
    const stats = h("div", { class: "accent", style: { margin: "6px 0 0" } });
    const resultCount = h("span", { class: "muted" });
    const complete = button("Etkinliği tamamla", () => {
        const goal = S.careerPick; if (!goal) return;
        edit(() => w.applyCareerData(S.catalog.complete(w.career, goal.hash)), goalName(goal) + " tamamlandı olarak hazırlandı.");
    }, { primary: true, icon: "flag" });
    function drawList() {
        if (!events) { clear(list, h("div", { class: "empty" }, error)); complete.disabled = true; return; }
        const query = f.search.trim().toLocaleLowerCase("tr");
        // In stage order, as the desktop board lists them.
        const rows = S.catalog.goals.map((g, i) => [g, i]).filter(([g]) => (f.stage === 0 || g.stage === f.stage - 1) && (f.kind === 0 || kinds[f.kind].includes(g.kind)) &&
            (!query || (goalName(g).toLocaleLowerCase("tr").includes(query) || g.name.toLocaleLowerCase("tr").includes(query)))).sort((a, b) => a[0].stage - b[0].stage || a[1] - b[1]).map(([g]) => g);
        const races = S.catalog.goals.filter(g => g.kind !== 4), photos = S.catalog.goals.filter(g => g.kind === 4);
        const doneOf = list => list.filter(g => CareerCatalog.isComplete(w.career, events, g.hash)).length;
        let shopsReady = 0;
        try { shopsReady = S.catalog.eligibleShops(w.career); } catch { /* unreadable */ }
        stats.textContent = doneOf(races) + " / " + races.length + " etkinlik   ·   " + doneOf(photos) + " / " + photos.length + " fotoğraf   ·   " + shopsReady + " uygun dükkân";
        resultCount.textContent = rows.length + " sonuç";
        if (!rows.includes(S.careerPick)) S.careerPick = null;
        clear(list, rows.length ? rows.map(g => {
            const isDone = CareerCatalog.isComplete(w.career, events, g.hash);
            return h("button", { class: "item", type: "button", role: "option", "aria-selected": String(g === S.careerPick),
                onclick: () => { S.careerPick = g; drawList(); } },
                icon(goalIcon(g), 30), h("strong", { class: "grow" }, goalName(g)),
                h("span", { class: "muted", style: { width: "190px", flex: "none" } }, stageName(g.stage) + " · " + KIND_NAMES[g.kind]),
                h("span", { class: isDone ? "good" : "muted", style: { width: "110px", textAlign: "right", flex: "none" } }, isDone ? "✓ Tamamlandı" : "Bekliyor"));
        }) : h("div", { class: "empty" }, "Bu filtrelerle eşleşen etkinlik yok."));
        const pick = S.careerPick;
        complete.disabled = !editable() || !pick || CareerCatalog.isComplete(w.career, events, pick.hash) || pick.stage > w.stage;
        complete.title = pick && pick.stage > w.stage ? "Bu etkinlik etkin kariyer aşamasına henüz ulaşmadı." : "";
    }
    drawList();
    const shops = button("Dükkân işaretleri…", () => shopMenu(), { icon: "garage" });
    const full = button("Kariyeri %100 tamamla…", async () => {
        if (await ask("Tüm kariyer yarışları ve fotoğraf hedefleri tamamlandı olarak hazırlanacak. Devam edilsin mi?", "Kariyeri tamamla"))
            edit(() => w.applyCareerData(S.catalog.complete(w.career, null)), "Kariyer %100 tamamlandı olarak hazırlandı.");
    });
    const access = button("Kilit koşulları…", openCareerAccess, { icon: "unlock" });
    [shops, full].forEach(b => { b.disabled = !editable() || !events; });
    return h("div", { class: "stack" }, stageCard,
        h("section", { class: "card" },
            h("div", { class: "row", style: { justifyContent: "space-between", alignItems: "flex-start" } },
                h("div", {}, h("h2", { style: { fontSize: "var(--t-card)" } }, "Yarışlar ve fotoğraf hedefleri"), stats),
                button("Oyun kataloğu aç…", openGameFiles)),
            h("div", { class: "row", style: { margin: "14px 0 8px" } }, stageFilter, kindFilter, search, resultCount),
            h("div", { class: "row", style: { marginBottom: "12px" } }, complete, shops, full, access),
            list));
}

function shopMenu() {
    const w = S.working;
    let eligible = 0, dealerPending = 0;
    try { dealerPending = S.catalog.enableDealerCatalogue(w.career.slice()); } catch (error) { message(friendlyError(error)); return; }
    try { eligible = S.catalog.eligibleShops(w.career); } catch { /* unreadable */ }
    panel({ title: "Dükkân işaretleri", text: "Haritadaki dükkân ve bayi işaretlerini kayda hazırla.", small: true,
        content: h("div", { class: "stack" },
            button("Koşulları karşılayan dükkânlar (" + eligible + ")", () => {
                edit(() => { const before = w.career.slice(); w.applyCareerData(S.catalog.discover(w.career)); }, "Koşulları karşılayan dükkânlar haritada açılacak.");
                document.querySelector("dialog.panel")?.close();
            }),
            button("Tüm gizli dükkânların işaretleri…", async () => {
                if (!(await ask("Koşulları henüz karşılanmamış dükkânlar da haritada görünecek. Devam edilsin mi?", "Tüm dükkânlar"))) return;
                edit(() => w.applyCareerData(S.catalog.discover(w.career, true)), "Tüm gizli dükkânların işaretleri hazırlandı.");
                document.querySelector("dialog.panel")?.close();
            }),
            button(dealerPending ? "Bayi stok listesini etkinleştir (" + dealerPending + ")…" : "Bayi stok listesi zaten etkin", async () => {
                if (!dealerPending) return;
                if (!(await ask(dealerPending + " bayi aracı satın alınabilir olarak işaretlenecek. Devam edilsin mi?", "Bayi stok listesi"))) return;
                let count = 0;
                edit(() => { const copy = w.career.slice(); count = S.catalog.enableDealerCatalogue(copy); w.applyCareerData(copy); },
                    "Bayi stok listesi etkinleştirildi.");
                toast(count + " bayi aracı etkinleştirildi");
                document.querySelector("dialog.panel")?.close();
            })),
        actions: [{ text: "Kapat" }] });
}

function openCareerAccess() {
    const w = S.working;
    const views = ["Aşama sonuçları", "Dükkânlar", "Bayi araçları", "Performans parçaları"];
    const pickView = choice(views, { label: "Rapor", onChange: () => draw() });
    const count = h("span", { class: "help" });
    const list = h("div", { class: "list career-access", style: { maxHeight: "50vh" } });
    const draw = () => {
        let rows;
        try {
            const v = Number(pickView.value);
            if (v !== 0 && !S.catalog) throw new SaveError("Bu rapor için oyun kataloğunu seç.");
            rows = v === 0 ? CareerCatalog.stageResults(w.career) : v === 1 ? S.catalog.shopAccess(w.career) :
                v === 2 ? S.catalog.dealerAccess(w.career, modelName) : S.catalog.partAccess(w.career);
        } catch (error) { return clear(list, h("div", { class: "empty" }, friendlyError(error))); }
        count.textContent = rows.length + " kayıt";
        clear(list, rows.map(r => h("div", { class: "item", style: { cursor: "default" } },
            h("span", { class: "pill " + (r.available ? "good" : "warn") }, r.available ? "AÇIK" : "KİLİTLİ"),
            h("strong", { style: { width: "38%", flex: "none", overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" } }, r.name),
            h("span", { class: "muted grow" }, r.detail))));
    };
    draw();
    panel({ title: "Kariyer koşulları", text: "Aşama sonuçlarını ve Bayview’deki kilit koşullarını incele.", content: [h("div", { class: "row", style: { marginBottom: "12px" } }, pickView, count), list] });
}

// --- Garage ---
PAGES.garage = () => {
    const w = S.working, slot = S.slot, isReady = ready(slot);
    const slotPicker = choice(slotLabels(), { label: "Garaj yuvası", onChange: v => { S.slot = v; render(); } });
    slotPicker.fill(slotLabels(), slot);
    slotPicker.style.width = "100%";
    const uniques = UNIQUE_NAMES.map((name, i) => {
        const value = isReady ? w.unique(slot, i) : 0;
        const box = checkBox(name, { checked: value === 1, onChange: on => edit(() => w.setUnique(slot, i, on)) });
        box.input.disabled = !(editable() && isReady && value <= 1);
        // The part's game icon sits in front of its box, as in the desktop garage card.
        return h("div", { style: { display: "flex", alignItems: "center", gap: "8px" } }, icon(UNIQUE_ICONS[i], 18), box);
    });
    const disable = (b, off) => { b.disabled = off; return b; };
    const left = card("Seçili yuva", null,
        h("div", { style: { marginTop: "12px" } }, slotPicker),
        h("div", { class: "help", style: { margin: "8px 0 14px" } }, (slot < 5 ? "Ana kariyer kaydı" : "GARAGE.DAT") + "  ·  " + slotLabel(slot)),
        h("div", { class: "pair" },
            disable(button("Yuva işlemleri…", openSlotTools, { icon: "swap" }), !editable()),
            disable(button("Performans…", openPerformance, { icon: "bolt" }), !(editable() && isReady))),
        h("div", { class: "row", style: { justifyContent: "space-between", margin: "20px 0 8px" } },
            h("strong", {}, "Özel performans parçaları"),
            disable(button("Tam performans", maxPerformance, { small: true, icon: "bolt", title: "Her parça grubunun en üst seviyesini ve dokuz özel performans parçasını takar. Kaydetmeden geri alınabilir." }), !(editable() && isReady))),
        h("div", { class: "grid", style: { gridTemplateColumns: "1fr 1fr", gap: "4px 16px" } }, uniques),
        h("div", { class: "pair", style: { marginTop: "18px" } },
            disable(button("Parça kilitleri…", openPartUnlocks, { icon: "unlock" }), !(editable() && isReady)),
            disable(button("Araç ayar dosyaları…", openPresetTools, { icon: "file" }), !(editable() && isReady))),
        h("div", { class: "pair", style: { marginTop: "8px" } },
            disable(button("Görünümü düzenle", () => { S.visualSlot = slot; select("workshop"); }, { icon: "visual" }), !(editable() && isReady)),
            disable(button("Dyno ayarlarına git", () => { S.dynoSlot = slot; select("dyno"); }, { icon: "tuning" }), !(editable() && isReady))));

    // Car catalogue
    const canUse = editable() && (!w.hasCar(slot) || !w.locked(slot));
    const search = textField({ value: S.carSearch, label: "Araç kataloğunu filtrele", placeholder: "Model veya sürücü ara", onInput: v => { S.carSearch = v; drawCars(); } });
    const list = h("div", { class: "list", style: { height: "min(46vh, 360px)" }, role: "listbox", "aria-label": "Katalogdaki araçlar" });
    const add = button(w.hasCar(slot) && canUse ? "Yuvadaki aracı değiştir…" : "Seçili aracı yuvaya ekle", async () => {
        const car = S.carPick; if (!car || !canUse) return;
        const replace = w.hasCar(slot);
        if (replace && !(await ask(modelName(w.model(slot)) + " yerine " + car.name + " hazırlanacak. Bu yuvadaki performans ve Dyno ayarları sıfırlanacak. Devam edilsin mi?", "Garajdaki aracı değiştir"))) return;
        edit(() => w.installCar(slot, car, replace), car.name + " yuva " + (slot + 1) + " için hazırlandı.");
    }, { primary: true, icon: "car" });
    const batch = button("Toplu ekle…", openBatchCars, { icon: "plus" });
    batch.disabled = !(editable() && Array.from({ length: w.slotCount }, (_, i) => i).some(i => w.emptySlot(i)));
    function drawCars() {
        const query = S.carSearch.trim().toLocaleLowerCase("tr");
        const rows = S.cars.filter(c => c.name.toLocaleLowerCase("tr").includes(query)).sort((a, b) => a.name.localeCompare(b.name, "tr"));
        clear(list, rows.length ? rows.map(c => h("button", { class: "item", type: "button", role: "option", "aria-selected": String(c === S.carPick),
            onclick: () => { S.carPick = c; drawCars(); } }, h("span", { class: "grow" }, c.name)))
            : h("div", { class: "empty" }, "Bu aramayla eşleşen araç yok."));
        add.disabled = !(canUse && S.carPick);
    }
    drawCars();
    const catalogCard = card("Araç kataloğu", "Bir yuva seçip katalogdan araç ekle veya değiştir.", search, h("div", { style: { height: "10px" } }), list,
        h("div", { class: "row", style: { marginTop: "14px" } }, add, batch));
    return h("div", { class: "grid", style: { gridTemplateColumns: "400px minmax(0, 1fr)", gap: "14px", alignItems: "start" }, "data-wrap": "" }, left, catalogCard);
};

function maxPerformance() {
    const w = S.working, slot = S.slot;
    if (!ready(slot)) return;
    let added = 0, skipped = 0;
    edit(() => {
        for (const part of S.performance) {
            const best = part.conflicts.every(id => { const rival = S.performance.find(o => o.id === id); return rival == null || rival.level < part.level; });
            if (!best) continue;
            const state = w.installed(slot, part.id);
            if (state === 1) continue;
            if (state > 1 || part.conflicts.some(id => w.installed(slot, id) > 1)) { skipped++; continue; }
            w.setInstalled(slot, part.id, true, part.conflicts);
            added++;
        }
        for (let i = 0; i < UNIQUE_NAMES.length; i++) {
            const state = w.unique(slot, i);
            if (state === 1) continue;
            if (state > 1) { skipped++; continue; }
            w.setUnique(slot, i, true);
            added++;
        }
    }, null);
    S.status = { text: added === 0 && skipped === 0 ? "Bu araçta zaten tam performans takılı." :
        "Tam performans hazırlandı  ·  " + added + " parça" + (skipped > 0 ? "  ·  " + skipped + " parça doğrulanamadığı için atlandı" : ""), tone: "warn" };
    refresh();
}

function openSlotTools() {
    const w = S.working, source = S.slot;
    const locked = w.locked(source);
    const targets = Array.from({ length: w.slotCount }, (_, i) => i).filter(i => i !== source && !w.locked(i) && (w.hasCar(i) || w.emptySlot(i)));
    const target = choice(targets.map(slotLabel), { label: "Hedef garaj yuvası", onChange: () => sync() });
    target.style.width = "100%";
    const canMove = ready(source) && targets.length > 0;
    target.disabled = !canMove;
    let dialog;
    const transfer = button("Hedef yuva seç", () => {
        const destination = targets[Number(target.value)];
        edit(() => { if (w.emptySlot(destination)) w.moveCar(source, destination); else w.swapCars(source, destination); }, "Yuva işlemi hazırlandı.");
        S.slot = destination; refresh(); dialog.close();
    }, { primary: true });
    const sync = () => {
        transfer.disabled = !canMove;
        setButtonText(transfer, !canMove ? "Hedef yuva seç" : w.emptySlot(targets[Number(target.value)]) ? "Taşımayı hazırla" : "Takası hazırla");
    };
    sync();
    const lockButton = button(locked ? "Bu yuvanın kilidini aç" : "Bu boş yuvayı kilitle", () => {
        edit(() => { if (locked) w.unlock(source); else w.lockEmptySlot(source); }); dialog.close();
    }, { icon: "unlock" });
    lockButton.disabled = !(locked || w.emptySlot(source));
    const all = button("Tüm yuvaların kilidini aç", () => { edit(() => { for (let i = 0; i < w.slotCount; i++) w.unlock(i); }); dialog.close(); });
    all.disabled = !Array.from({ length: w.slotCount }, (_, i) => w.locked(i)).some(Boolean);
    dialog = panel({ title: "Garaj yuvaları", content: [
        h("div", { class: "accent", style: { fontWeight: 600, marginBottom: "14px" } }, "Seçili yuva  ·  " + slotLabel(source)),
        h("div", { class: "row" }, lockButton, all), h("div", { class: "divider" }),
        h("p", { class: "help", style: { margin: "0 0 10px" } }, "Boş yuvaya taşı veya dolu yuvayla takas et. Araç ayarları korunur."),
        h("div", { class: "row" }, h("div", { class: "grow" }, target), transfer),
        canMove ? null : h("p", { class: "help" }, "İşlem için dolu bir kaynak ve kilidi açık bir hedef gerekli.")] });
}

function openBatchCars() {
    const w = S.working;
    const empty = Array.from({ length: w.slotCount }, (_, i) => i).filter(i => w.emptySlot(i));
    const selected = new Set();
    const summary = h("p", { class: "help" });
    const list = h("div", { class: "list", style: { maxHeight: "320px", overflow: "auto" } });
    function draw() {
        const chosen = S.cars.filter(c => selected.has(c));
        summary.textContent = chosen.length + " araç seçildi · " + empty.length + " boş yuva" + (chosen.length ? " · " + chosen.slice(0, empty.length).map((c, i) => "Yuva " + (empty[i] + 1) + ": " + c.name).join(", ") : "");
        clear(list, S.cars.map(c => h("button", { class: "item", type: "button", "aria-selected": String(selected.has(c)), onclick: e => {
            if (!e.ctrlKey && !e.metaKey) { const was = selected.has(c) && selected.size === 1; selected.clear(); if (!was) selected.add(c); }
            else if (selected.has(c)) selected.delete(c); else selected.add(c);
            draw();
        } }, c.name)));
    }
    draw();
    panel({ title: "Toplu araç ekle", text: "Birden fazla araç seçmek için Ctrl tuşunu basılı tut.", content: [summary, list],
        actions: [{ text: "Vazgeç" }, { text: "Araçları hazırla", primary: true, onClick: () => {
            try {
                const chosen = S.cars.filter(c => selected.has(c));
                if (!chosen.length) throw new SaveError("En az bir araç seç.");
                if (chosen.length > empty.length) throw new SaveError("Seçilen araç sayısı boş yuva sayısını aşıyor.");
                const copy = w.withCars(empty.slice(0, chosen.length), chosen);
                edit(() => { w.career.set(copy.career); if (w.garage) w.garage.set(copy.garage); }, chosen.length + " araç hazırlandı.");
            } catch (error) { message(friendlyError(error)); return false; }
        } }] });
}

function openPerformance() {
    const w = S.working, slot = S.slot;
    if (!ready(slot)) return;
    let pick = null;
    const stats = h("div", { class: "help" });
    const search = textField({ label: "Parça adı ara", placeholder: "Parça adı ara", onInput: () => draw() });
    const filter = choice(["Tüm parçalar", "Takılı", "Satın alınmış", "Satın alınmamış"], { label: "Parça durumu", onChange: () => draw() });
    const group = choice(["Tüm kategoriler"].concat(PERFORMANCE_GROUPS), { label: "Parça kategorisi", onChange: () => draw() });
    const list = h("div", { class: "list performance-list", style: { height: "min(42vh, 300px)" } });
    const explanation = h("p", { class: "help" });
    const groupOf = id => PERFORMANCE_GROUP_ENDS.findIndex(end => id <= end);
    const toggle = button("Parçayı tak", () => {
        if (!pick) return;
        edit(() => w.setInstalled(slot, pick.id, w.installed(slot, pick.id) === 0, pick.conflicts));
        draw();
    }, { primary: true });
    function draw() {
        const q = search.input.value.trim().toLocaleLowerCase("tr"), mode = Number(filter.value), g = Number(group.value);
        const rows = S.performance.filter(p => p.name.toLocaleLowerCase("tr").includes(q) && (g === 0 || groupOf(p.id) === g - 1) &&
            (mode === 0 || (mode === 1 ? w.installed(slot, p.id) === 1 : w.ownsPerformancePart(slot, p.id) === (mode === 2))));
        if (!rows.includes(pick)) pick = rows[0] ?? null;
        clear(list, rows.length ? rows.map(p => {
            const state = w.installed(slot, p.id), owned = w.ownsPerformancePart(slot, p.id);
            return h("button", { class: "item", type: "button", "aria-selected": String(p === pick), onclick: () => { pick = p; draw(); } },
                icon(UNIQUE_ICONS[groupOf(p.id)], 19),
                h("span", { class: "grow" }, p.name + " · Seviye " + p.level),
                h("span", { class: state === 1 ? "good" : "muted", style: { width: "80px", flex: "none" } }, state === 1 ? "Takılı" : state === 0 ? "—" : "Belirsiz"),
                h("span", { class: owned ? "accent" : "muted", style: { width: "110px", flex: "none" } }, owned ? "Satın alınmış" : "—"));
        }) : h("div", { class: "empty" }, "Bu filtrelerle eşleşen parça yok."));
        stats.textContent = S.performance.filter(p => w.installed(slot, p.id) === 1).length + " takılı   ·   " +
            S.performance.filter(p => w.ownsPerformancePart(slot, p.id)).length + " satın alınmış   ·   " +
            formatNumber(w.performanceSpending(slot)) + " $ kayıtlı parça harcaması";
        const state = pick ? w.installed(slot, pick.id) : 255;
        const unknown = pick && state === 0 && pick.conflicts.some(id => w.installed(slot, id) > 1);
        const conflict = pick && state === 0 && pick.conflicts.some(id => w.installed(slot, id) === 1);
        toggle.disabled = !(state <= 1 && !unknown);
        setButtonText(toggle, state === 1 ? "Parçayı çıkar" : "Parçayı tak");
        explanation.textContent = !pick ? "İşlem yapmak için bir parça seç." : state > 1 || unknown ? "Parça durumu bu kayıtta doğrulanamadı." :
            conflict ? "Bu parça takıldığında çakışan takılı parçalar çıkarılır." : "Bu işlem aracın takılı parçalarını değiştirir.";
    }
    draw();
    panel({ title: "Performans envanteri", text: modelName(w.model(slot)) + "   ·   Yuva " + (slot + 1),
        content: [stats, h("div", { class: "row", style: { margin: "12px 0" } }, h("div", { class: "grow", style: { minWidth: "200px" } }, search), filter, group),
            h("div", { class: "performance-head" }, h("span", {}, "PARÇA"), h("span", {}, "TAKILI"), h("span", {}, "SATIN ALINMIŞ")), list, explanation, toggle] });
}

function openPartUnlocks() {
    const w = S.working, slot = S.slot;
    const rows = h("div", { class: "stack" });
    const draw = () => clear(rows, UNLOCK_NAMES.map((name, category) => {
        const current = w.unlockCount(slot, category), total = UndergroundSave.unlockCapacity(category);
        const open = button("Kilitleri aç", () => { edit(() => w.unlockParts(slot, category)); draw(); }, { small: true });
        const reset = button("İşaretleri sıfırla", async () => {
            if (!(await ask("Bu kategorinin erişim işaretleri sıfırlansın mı?", "Parça kilitleri"))) return;
            edit(() => w.unlockParts(slot, category, false)); draw();
        }, { small: true });
        open.disabled = current >= total; reset.disabled = current === 0;
        return h("div", { class: "row" }, h("strong", { style: { width: "160px" } }, name), h("span", { class: "muted grow" }, current + " / " + total), open, reset);
    }));
    draw();
    panel({ title: "Parça kilitleri", text: "Seçili aracın parça erişim işaretlerini düzenle.", content: rows });
}

function openPresetTools() {
    const w = S.working, slot = S.slot;
    const withLook = checkBox("Görünümü de ekle", { checked: true });

    const dialog = panel({ title: "Araç ayar dosyaları", text: modelName(w.model(slot)) + "  ·  Yuva " + (slot + 1) + "  ·  .plu2build dosyası aynı modeldeki başka bir araca uygulanabilir.",
        content: [
            h("h3", { style: { fontSize: "15px", margin: "0 0 8px" } }, "Dışa aktar"),
            h("div", { class: "row" }, withLook, button("Ayar dosyası kaydet…", async () => {
                try {
                    const t = w.exportTuning(slot);
                    const name = modelName(t.model).replace(/[^\w.-]+/g, "-") + ".plu2build";
                    const handle = window.showSaveFilePicker ? await window.showSaveFilePicker({
                        suggestedName: name, types: [{ description: "Pursuit Lab araç ayarı", accept: { "application/octet-stream": [".plu2build"] } }]
                    }) : null;
                    const look = withLook.input.checked ? (() => { const a = w.exportAppearance(slot); return new AppearancePreset(a.model, a.parts, a.flags); })() : null;
                    const bytes = await new TuningPreset(t.model, t.regular, t.unique, t.dyno, look).encode();
                    if (handle) {
                        const writer = await handle.createWritable();
                        await writer.write(bytes);
                        await writer.close();
                        toast("Araç ayarı kaydedildi.");
                    } else {
                        download(bytes, name);
                        toast("Araç ayarı indirildi.");
                    }
                } catch (error) { if (error.name !== "AbortError") message(friendlyError(error)); }
            }, { icon: "download" })),
            h("div", { class: "divider" }),
            h("h3", { style: { fontSize: "15px", margin: "0 0 8px" } }, "İçe aktar"),

            h("div", { class: "row", style: { marginTop: "12px" } }, button("Ayar dosyası aç…", async () => {
                const [file] = await pickFiles({ accept: ".plu2build,.plu2preset" });
                if (!file) return;
                try {
                    const preset = await TuningPreset.decode(await readFile(file));
                    if (preset.model !== w.model(slot)) throw new SaveError("Bu ayar dosyası farklı bir araç modeline ait.");
                    const parts = [checkBox("Normal performans", { checked: true }), checkBox("Outrun parçaları", { checked: true }), checkBox("Dyno ayarları", { checked: true }), checkBox("Görünüm", { checked: !!preset.appearance })];
                    parts[3].input.disabled = !preset.appearance;
                    panel({ title: "Aktarılacak ayarları seç", content: h("div", { class: "stack" }, parts), actions: [
                        { text: "Vazgeç" }, { text: "Hazırla", primary: true, onClick: () => {
                            try {
                                const [r, u, d, look] = parts.map(p => !p.input.disabled && p.input.checked);
                                if (!r && !u && !d && !look) throw new SaveError("En az bir bölüm seç.");
                                if (r) {
                                    const ids = Array.from({ length: 56 }, (_, i) => i).filter(i => i !== 33 && i !== 34);
                                    const installed = new Set(ids.filter((id, i) => preset.regular[i] === 1));
                                    if (S.performance.some(p => installed.has(p.id) && p.conflicts.some(id => installed.has(id)))) throw new SaveError("Ayar dosyasında çakışan performans parçaları var.");
                                }
                                edit(() => { if (r || u || d) w.importTuning(slot, preset, r, u, d); if (look) w.importAppearance(slot, preset.appearance, VISUAL_GROUPS.map(() => true)); }, file.name + " uygulandı.");
                                dialog.close();
                            } catch (error) { message(friendlyError(error)); return false; }
                        } }] });
                } catch (error) { message(friendlyError(error)); }
            }, { primary: true, icon: "open" }))] });
    dialog.style.width = "min(660px, calc(100vw - 32px))";
    const options = h("section", { class: "card preset-options" }, Array.from(dialog.body.childNodes));
    dialog.body.append(options);
}

// --- Workshop (visual) ---
PAGES.workshop = () => {
    const w = S.working, slot = S.visualSlot, isReady = ready(slot);
    const target = choice(slotLabels(), { label: "Düzenlenecek araç", onChange: v => { S.visualSlot = v; S.visualSource = 0; render(); } });
    target.fill(slotLabels(), slot);
    target.style.width = "100%";
    const catalogButton = button("Parça kataloğunu aç", openPartsCatalog, { primary: true, icon: "visual" });
    catalogButton.disabled = !(editable() && isReady);
    const files = button("Görünüm dosyaları…", openAppearanceFiles, { icon: "file" });
    files.disabled = !(editable() && isReady);
    const left = card("Araç atölyesi", null,
        h("label", { class: "label", style: { marginTop: "14px" } }, "Düzenlenecek araç"), target,
        h("div", { class: "stack", style: { marginTop: "16px", gap: "8px" } }, catalogButton, files),
        S.visual ? h("p", { class: "help", style: { marginTop: "14px" } }, "Parçaları tek tek seç veya aynı modele ait bir görünüm dosyası kullan.")
            : needGame("Parça kataloğu için oyunun GLOBALB.BUN dosyası gerekli."));
    for (const b of left.querySelectorAll(".stack .btn")) b.style.width = "100%";

    // Sources: other cars of the same model in this save, then in other opened saves.
    const sources = [];
    if (isReady) {
        const model = w.model(slot);
        for (let i = 0; i < w.slotCount; i++) if (i !== slot && ready(i) && w.model(i) === model) sources.push({ save: w, slot: i, label: "Bu kayıt  ·  " + slotLabel(i) });
        for (const s of S.sources) for (let i = 0; i < s.save.slotCount; i++)
            if (s.save.hasCar(i) && !s.save.locked(i) && s.save.model(i) === model) sources.push({ save: s.save, slot: i, label: s.name + "  ·  " + (i + 1) + "  ·  " + modelName(model) });
    }
    if (S.visualSource >= sources.length) S.visualSource = 0;
    const source = choice(sources.length ? sources.map(s => s.label) : ["Aynı modelde kaynak araç yok"], { label: "Kaynak araç", onChange: v => { S.visualSource = v; render(); } });
    source.fill(sources.length ? sources.map(s => s.label) : ["Aynı modelde kaynak araç yok"], S.visualSource);
    source.disabled = !sources.length;
    const chosen = sources[S.visualSource];
    const checks = VISUAL_GROUPS.map((name, g) => {
        const differs = chosen ? w.visualDiffers(slot, chosen.save, chosen.slot, g) : false;
        const box = checkBox(name, { checked: differs });
        box.input.disabled = !differs || !editable();
        return box;
    });
    const note = !isReady ? "Dolu ve açık bir yuva seç." : !sources.length ? "Aynı modelde başka araç yok. Başka bir kayıt açabilirsin." :
        checks.some(c => !c.input.disabled) ? "İşaretli bölümler kaynak araçtan kopyalanacak." : "Kaynak araç bu araçla aynı görünüyor.";
    const copy = button("Seçilen görünümü hazırla", () => {
        if (!chosen) return;
        edit(() => w.copyVisual(slot, chosen.save, chosen.slot, checks.map(c => !c.input.disabled && c.input.checked)), "Görünüm aktarımı hazırlandı.");
    }, { primary: true, icon: "visual" });
    copy.disabled = !(editable() && chosen && checks.some(c => !c.input.disabled));
    const other = button("Başka kayıt aç…", openVisualSource, { icon: "open" });
    const right = card("Başka araçtan aktar", "Aynı modeldeki kaynak aracı seç.",
        h("div", { class: "row" }, h("div", { class: "grow" }, source), other),
        h("p", { class: "help", style: { margin: "12px 0" } }, note),
        h("div", { class: "grid", style: { gridTemplateColumns: "repeat(2, minmax(0, 245px))", gap: "2px 16px" } }, checks),
        h("div", { style: { marginTop: "18px" } }, copy));
    source.style.width = "100%";
    return h("div", { class: "grid", style: { gridTemplateColumns: "minmax(280px, 340px) minmax(0, 1fr)", gap: "12px", alignItems: "start" }, "data-wrap": "" }, left, right);
};

async function openVisualSource() {
    const files = await pickFiles({ multiple: true });
    if (!files.length) return;
    try {
        const garage = files.find(f => f.name.toUpperCase() === "GARAGE.DAT"), main = files.find(f => f !== garage);
        const pack = garage && main ? SavePackage.fromPair(main.name, await readFile(main), new Date(main.lastModified), await readFile(garage), new Date(garage.lastModified))
            : await SavePackage.fromBytes(files[0].name, await readFile(files[0]));
        const sources = [];
        for (const profile of pack.profiles) if (profile.note == null) {
            const save = pack.open(profile);
            if (!save.checksums().every(Boolean)) throw new SaveError("Kaynak kaydın sağlama toplamı geçersiz.");
            sources.push({ name: (pack.profiles.length > 1 ? profile.name.split("/").filter(Boolean).pop() : (main ?? files[0]).name), save });
        }
        if (!sources.length) throw new SaveError("Uygun kaynak kayıt bulunamadı.");
        S.sources = sources; S.visualSource = 0;
        render();
    } catch (error) { message(friendlyError(error)); }
}

function openAppearanceFiles() {
    const w = S.working, slot = S.visualSlot;
    const dialog = panel({ title: "Görünüm dosyaları", text: modelName(w.model(slot)) + "  ·  .plu2style dosyası aynı modeldeki araca uygulanır.",
        content: h("div", { class: "row" },
            button("Görünümü kaydet…", async () => {
                try { const a = w.exportAppearance(slot); download(await new AppearancePreset(a.model, a.parts, a.flags).encode(), modelName(a.model).replace(/[^\w.-]+/g, "-") + ".plu2style"); }
                catch (error) { message(friendlyError(error)); }
            }, { icon: "download" }),
            button("Görünüm dosyası aç…", async () => {
                const [file] = await pickFiles({ accept: ".plu2style" });
                if (!file) return;
                try {
                    const preset = await AppearancePreset.decode(await readFile(file));
                    const checks = VISUAL_GROUPS.map(name => checkBox(name, { checked: true }));
                    panel({ title: "Görünüm gruplarını seç", content: h("div", { class: "stack" }, checks), actions: [
                        { text: "Vazgeç" }, { text: "Hazırla", primary: true, onClick: () => {
                            try { const groups = checks.map(c => c.input.checked); if (!groups.some(Boolean)) throw new SaveError("En az bir görünüm grubu seç.");
                                edit(() => w.importAppearance(slot, preset, groups), file.name + " uygulandı."); dialog.close();
                            } catch (error) { message(friendlyError(error)); return false; }
                        } }] });
                } catch (error) { message(friendlyError(error)); }
            }, { primary: true, icon: "open" })) });
}

function openPartsCatalog() {
    const w = S.working, slot = S.visualSlot, cat = S.visual;
    if (!ready(slot)) return;
    if (!cat) {
        panel({ title: "Görsel parça kataloğu", text: modelName(w.model(slot)) + " · Yuva " + (slot + 1),
            content: [h("p", { class: "help" }, "Katalog henüz yüklenmedi. Oyunun GLOBALB.BUN dosyasını seç."),
                button("GLOBALB.BUN seç…", async () => { try { const [file] = await pickFiles({ accept: ".bun,.BUN" }); if (file) { await useBun(await readFile(file)); if (!S.visual) throw new SaveError("GLOBALB.BUN parça kataloğu okunamadı."); openPartsCatalog(); } } catch (error) { message(friendlyError(error)); } })] });
        return;
    }
    const model = w.model(slot), slots = cat.editableSlots.filter(s => cat.selectable(model, s.index).length > 0);
    const groups = [...new Set(slots.map(s => s.group))];
    let group = groups[0], index = slots[0]?.index ?? -1, pick = null;
    const list = h("div", { class: "list catalog-list" });
    const preview = h("section", { class: "card catalog-preview" });
    const note = h("p", { class: "help" });
    const search = textField({ label: "Parça ara", placeholder: "Parça ara…", onInput: () => drawParts() });
    const category = choice(groups, { label: "Kategori", onChange: i => { group = groups[i]; fillSlots(); } });
    const slotPick = choice([], { label: "Parça yuvası", onChange: i => { index = slots.filter(s => s.group === group)[i].index; pick = null; drawParts(); } });
    const swatch = (label, part) => h("div", {}, h("p", { class: "help" }, label), part?.swatch ? h("div", {}, h("div", { class: "catalog-swatch", style: { background: "rgb(" + part.swatch.r + "," + part.swatch.g + "," + part.swatch.b + ")" } }), h("span", { class: "help" }, "#" + [part.swatch.r, part.swatch.g, part.swatch.b].map(v => v.toString(16).padStart(2, "0")).join("").toUpperCase())) : h("p", {}, part?.toString() || "—"));
    const apply = button("Parçayı hazırla", () => { if (pick) { edit(() => cat.apply(w, slot, index, pick.hash)); drawParts(); } }, { primary: true });
    function drawParts() {
        const visual = w.readVisual(slot), hidden = index >= 0 && cat.hidden(model, visual, index);
        const current = index >= 0 ? cat.find(model, index, visual[index]) : null;
        const q = search.input.value.trim().toLocaleLowerCase("tr");
        const parts = index < 0 ? [] : cat.selectable(model, index).filter(p => p.toString().toLocaleLowerCase("tr").includes(q));
        if (!parts.includes(pick)) pick = parts[0] || null;
        clear(list, parts.length ? parts.map(p => h("button", { class: "item", type: "button", "aria-selected": String(p === pick), onclick: () => { pick = p; drawParts(); } },
            p.swatch ? h("span", { class: "catalog-chip", style: { background: "rgb(" + p.swatch.r + "," + p.swatch.g + "," + p.swatch.b + ")" } }) : null,
            h("span", { class: "grow" }, p.toString()), p.hash === visual[index] ? h("span", { class: "good" }, "Takılı") : null)) : h("div", { class: "empty" }, "Eşleşen parça yok."));
        clear(preview, h("h3", {}, pick?.swatch ? "Renk önizlemesi" : "Parça önizlemesi"), swatch("Takılı", current), swatch("Seçili", pick));
        note.textContent = hidden ? "Takılı parçalar bu yuvayı kapatıyor." : "Takılı · " + (current?.toString() || "—");
        apply.disabled = hidden || !editable() || !pick || pick.hash === visual[index];
    }
    function fillSlots() { const choices = slots.filter(s => s.group === group); slotPick.fill(choices.map(slotName), 0); index = choices[0]?.index ?? -1; pick = null; drawParts(); }
    fillSlots();
    const field = (label, control) => h("label", {}, h("span", { class: "label" }, label), control);
    panel({ title: "Görsel parça kataloğu", text: modelName(model) + "  ·  Yuva " + (slot + 1),
        content: [h("p", { class: "help" }, formatNumber(cat.partCount) + " katalog kaydı · GLOBALB.BUN"),
            h("div", { class: "catalog-filters" }, field("Kategori", category), field("Parça yuvası", slotPick), field("Parça ara", search)),
            h("div", { class: "catalog-layout" }, list, preview), note, h("div", { class: "row" }, apply, button("Oyun kataloğu aç…", openGameFiles))]
    }).style.width = "min(808px, calc(100vw - 32px))";
}

// --- Dyno ---
const CURVE_PRESETS = [
    ["Nötr · Tüm noktalar 100", [100, 100, 100, 100, 100, 100, 100, 100, 100]],
    ["Alt devir · İlk noktalara ağırlık", [125, 125, 120, 115, 105, 95, 90, 85, 85]],
    ["Orta devir · Orta noktalara ağırlık", [85, 95, 105, 115, 125, 115, 105, 95, 85]],
    ["Üst devir · Son noktalara ağırlık", [85, 85, 90, 95, 105, 115, 120, 125, 125]]];
PAGES.dyno = () => {
    const w = S.working, slot = S.dynoSlot, setup = S.dynoSetup, isReady = ready(slot);
    const target = choice(slotLabels(), { label: "Dyno aracı", onChange: v => { S.dynoSlot = v; render(); } });
    target.fill(slotLabels(), slot);
    target.style.width = "min(344px, 100%)";
    const race = choice(DYNO_SETUPS, { label: "Yarış ayarı", onChange: v => { S.dynoSetup = v; render(); } });
    race.fill(DYNO_SETUPS, setup);
    const ecu = isReady ? w.readCurve(slot, setup, false) : Array(9).fill(100);
    const turbo = isReady ? w.readCurve(slot, setup, true) : Array(9).fill(100);
    const ok = isReady && ecu.concat(turbo).every(v => v <= 200);
    const plot = h("div", { style: { margin: "10px 0 4px" } });
    // The chart is drawn at the card's real width so each point sits over its box below.
    const drawPlot = () => { plot.innerHTML = curveSvg(ecu, turbo, plot.clientWidth || 900); };
    new ResizeObserver(() => drawPlot()).observe(plot);
    drawPlot();
    const stage = () => edit(() => { w.setCurve(slot, setup, false, ecu); w.setCurve(slot, setup, true, turbo); });
    const fields = [ecu, turbo].map((series, row) => series.map((value, point) => {
        const f = numberField({ value: Math.min(200, value), min: 0, max: 200, step: 5, compact: true, group: false, label: (row ? "Turbo" : "ECU") + " nokta " + (point + 1),
            onChange: v => { series[point] = v; drawPlot(); stage(); } });
        f.enable(ok && editable());
        return f;
    }));
    const rowOf = (label, cls, list) => h("div", { class: "dyno-curve-row", style: { display: "grid", gridTemplateColumns: "64px repeat(9, minmax(0, 1fr))", gap: "6px", alignItems: "center", marginTop: "8px" } },
        h("strong", { class: cls }, label), list);
    const presets = button("Eğri önayarları…", () => {
        const d = panel({ title: "Eğri önayarları", text: "ECU ve turbo eğrisine aynı değerleri uygular.", small: true,
            content: h("div", { class: "stack", style: { gap: "8px" } }, CURVE_PRESETS.map(([name, points]) => button(name, () => {
                edit(() => { w.setCurve(slot, setup, false, points); w.setCurve(slot, setup, true, points); }, name.split(" · ")[0] + " eğrisi hazırlandı."); d.close();
            }))) });
    });
    const advanced = button("Gelişmiş ayarlar…", openDynoParameters, { icon: "tuning" });
    const compare = button("Ayarları karşılaştır…", compareDynoSetups, { icon: "list" });
    const simulate = button("Dyno simülasyonu…", openDynoSimulation, { icon: "chart" });
    const stock = button("Stok önizleme…", openStockDyno, { icon: "chart" });
    presets.disabled = !(ok && editable());
    advanced.disabled = compare.disabled = !isReady;
    simulate.disabled = !isReady;
    stock.disabled = !(isReady && S.bun);
    return h("div", { class: "stack" }, h("section", { class: "card" },
        h("div", { class: "row", style: { justifyContent: "space-between" } }, h("h2", { style: { fontSize: "var(--t-card)" } }, "Dyno ayarları"),
            h("span", { class: "help" }, !isReady ? "Dolu ve açık bir yuva seç." : !ok ? "Eğri değerleri doğrulanamadı." : "100 = nötr ayar")),
        h("p", { class: "help", style: { margin: "4px 0 14px" } }, "ECU ve turbo değerleri değişiklik listesine anında eklenir."),
        h("div", { class: "row" }, target, race),
        h("div", { class: "scroll-x dyno-curves" }, h("div", { class: "inner" }, plot, rowOf("ECU", "accent", fields[0]), rowOf("Turbo", "good", fields[1]))),
        h("div", { class: "row", style: { marginTop: "18px" } }, presets, h("div", { style: { flex: 1 } }), compare, stock, simulate, advanced)),
        S.bun ? null : card(null, null, needGame("Stok güç eğrisi ve Dyno simülasyonu için oyunun GLOBALB.BUN dosyası gerekli.")));
};

function curveSvg(ecu, turbo, W) {
    // Same columns as the rows of boxes: a 64 px label column, then nine columns 6 px apart.
    const H = 110, top = 10, bottom = 26, column = (W - 70 - 8 * 6) / 9, left = 70 + column / 2, right = W - left - 8 * (column + 6);
    const x = i => left + i * (column + 6), y = v => top + (H - top - bottom) * (1 - Math.min(200, v) / 200);
    let grid = "";
    for (let i = 0; i <= 4; i++) grid += `<line x1="${left}" x2="${W - right}" y1="${top + i * (H - top - bottom) / 4}" y2="${top + i * (H - top - bottom) / 4}" stroke="var(--field)"/>`;
    for (let i = 0; i < 9; i++) grid += `<line x1="${x(i)}" x2="${x(i)}" y1="${top}" y2="${H - bottom}" stroke="var(--field)"/><text x="${x(i)}" y="${H - 8}" fill="var(--muted)" font-size="12" text-anchor="middle">${i + 1}</text>`;
    for (let i = 0; i < 3; i++) grid += `<text x="56" y="${top + i * (H - top - bottom) / 2 + 4}" fill="var(--muted)" font-size="12" text-anchor="end">${200 - 100 * i}</text>`;
    const line = (data, color, dashed) => `<polyline fill="none" stroke="${color}" stroke-width="2.2" ${dashed ? 'stroke-dasharray="7 5"' : ""} points="${data.map((v, i) => x(i) + "," + y(v)).join(" ")}"/>` +
        data.map((v, i) => dashed ? `<circle cx="${x(i)}" cy="${y(v)}" r="4" fill="none" stroke="${color}" stroke-width="1.5"/>` : `<circle cx="${x(i)}" cy="${y(v)}" r="2.6" fill="${color}"/>`).join("");
    return `<svg viewBox="0 0 ${W} ${H}" width="${W}" height="${H}" style="display:block" role="img" aria-label="ECU ve turbo eğrisi">${grid}${line(ecu, "var(--accent-lit)", false)}${line(turbo, "var(--good)", true)}</svg>`;
}

function openDynoParameters() {
    const w = S.working, slot = S.dynoSlot, setup = S.dynoSetup;
    const values = Array.from(w.readDynoParameters(slot, setup));
    let selected = 0;
    const tabs = h("div", { class: "dialog-tabs" });
    const rows = h("section", { class: "card dyno-settings" });
    const count = h("span", { class: "help" });
    const original = values.slice();
    const applyAction = { text: "Ayarları hazırla", primary: true, disabled: true, onClick: () => { try { edit(() => w.setDynoParameters(slot, setup, Uint8Array.from(values)), "Dyno ayarları hazırlandı."); } catch (error) { message(friendlyError(error)); return false; } } };
    const updateCount = () => { const n = values.filter((v, i) => v !== original[i]).length; count.textContent = n ? n + " ayar değişti" : "Henüz değişiklik yok."; if (applyAction.button) applyAction.button.disabled = !n; };
    const draw = () => {
        clear(tabs, DYNO_GROUPS.map((g, i) => button(g.name, () => { selected = i; draw(); }, { primary: i === selected })));
        const g = DYNO_GROUPS[selected];
        clear(rows, DYNO_FIELDS.slice(g.start, g.end).map((name, k) => {
            const i = g.start + k;
            const field = numberField({ value: values[i], min: 0, max: 200, step: 5, group: false, label: name, onChange: v => { values[i] = v; updateCount(); } });
            field.enable(original[i] <= 200 && editable());
            return h("label", { class: "dyno-setting" }, h("span", {}, name), field);
        }));
        updateCount();
    };
    draw();
    panel({ title: "Gelişmiş Dyno ayarları", text: modelName(w.model(slot)) + "  ·  " + DYNO_SETUPS[setup] + "  ·  Ayar ölçeği 0–200. 100, aracın nötr ayarıdır.",
        content: [tabs, rows, h("div", { class: "row", style: { marginTop: "16px" } }, button("Tümünü nötrle", () => { values.forEach((v, i) => { if (original[i] <= 200) values[i] = 100; }); draw(); }), count)],
        actions: [applyAction, { text: "Vazgeç" }] }).style.width = "min(764px, calc(100vw - 32px))";
}

function compareDynoSetups() {
    const w = S.working, slot = S.dynoSlot, source = S.dynoSetup;
    const all = DYNO_SETUPS.map((_, d) => dynoValues(w, slot, d));
    const names = DYNO_FIELDS.concat(Array.from({ length: 9 }, (_, i) => "ECU " + (i + 1)), Array.from({ length: 9 }, (_, i) => "Turbo " + (i + 1)));
    const table = h("table", { style: { width: "100%", borderCollapse: "collapse", fontVariantNumeric: "tabular-nums" } },
        h("thead", {}, h("tr", {}, h("th", { style: { textAlign: "left", padding: "6px" } }, "Ayar"), DYNO_SETUPS.map((n, d) => h("th", { style: { padding: "6px", textAlign: "right", color: d === source ? "var(--accent-lit)" : "" } }, n)))),
        h("tbody", {}, names.map((name, i) => {
            const differs = all.some(v => v[i] !== all[0][i]);
            return h("tr", { style: { background: i % 2 ? "" : "rgba(255,255,255,.02)" } }, h("td", { style: { padding: "4px 6px" }, class: differs ? "" : "muted" }, name),
                all.map((v, d) => h("td", { style: { padding: "4px 6px", textAlign: "right" }, class: v[i] !== all[source][i] ? "warn" : d === source ? "accent" : "muted" }, v[i])));
        })));
    const baseline = dynoValues(S.pack.open(S.profile), slot, source);
    const current = all[source];
    const comparison = h("div", { style: { maxHeight: "35vh", overflow: "auto" } });
    const comparisonCount = h("span", { class: "help" });
    const mode = choice(["Diskteki ayar", "Nötr 100", "Yarış ayarları"], { label: "Karşılaştırma", onChange: () => drawComparison() });
    const onlyDifferences = checkBox("Yalnızca farklar", { checked: true });
    function drawComparison() {
        const selection = Number(mode.value);
        table.hidden = selection !== 2;
        comparison.hidden = selection === 2;
        const other = selection === 1 ? current.map(() => 100) : baseline;
        const different = i => selection === 2 ? all.some(v => v[i] !== current[i]) : current[i] !== other[i];
        comparisonCount.textContent = names.filter((_, i) => different(i)).length + " farklı ayar";
        clear(comparison, h("table", { style: { width: "100%", borderCollapse: "collapse" } },
            h("thead", {}, h("tr", {}, h("th", { style: { textAlign: "left" } }, "Ayar"), h("th", {}, "Geçerli"), h("th", {}, selection === 1 ? "Nötr" : "Diskteki"))),
            h("tbody", {}, names.map((name, i) => !onlyDifferences.input.checked || different(i) ? h("tr", {}, h("td", { style: { padding: "4px 6px" } }, name), h("td", { style: { textAlign: "center" } }, current[i]), h("td", { style: { textAlign: "center" }, class: different(i) ? "warn" : "muted" }, other[i])) : null))));
    }
    onlyDifferences.input.addEventListener("change", drawComparison);
    drawComparison();
    const targets = DYNO_SETUPS.map((n, d) => { const c = checkBox(n); c.input.disabled = d === source; return c; });
    const params = checkBox("Sürüş ayarları", { checked: true }), curves = checkBox("ECU ve turbo eğrileri", { checked: true });
    const copyAction = { text: "Kopyalamayı hazırla", primary: true, disabled: true, onClick: () => { const chosen = targets.map((c, d) => c.input.checked ? d : -1).filter(d => d >= 0); try { w.copyDynoSetup(slot, source, chosen, params.input.checked, curves.input.checked); changed(DYNO_SETUPS[source] + " ayarı kopyalandı."); } catch (error) { message(friendlyError(error)); return false; } } };
    const updateCopy = () => { if (copyAction.button) copyAction.button.disabled = !targets.some(c => c.input.checked) || !(params.input.checked || curves.input.checked); };
    [...targets, params, curves].forEach(c => c.input.addEventListener("change", updateCopy));
    panel({ title: "Ayarları karşılaştır", text: modelName(w.model(slot)) + "  ·  Kaynak: " + DYNO_SETUPS[source],
        content: [h("div", { class: "row" }, mode, onlyDifferences, comparisonCount, button("Dyno simülasyonu…", openDynoSimulation)), comparison, h("div", { style: { maxHeight: "44vh", overflow: "auto" } }, table), h("div", { class: "divider" }),
            h("div", { class: "tag", style: { marginBottom: "6px" } }, DYNO_SETUPS[source] + " ayarını kopyala"),
            h("div", { class: "row" }, targets), h("div", { class: "row", style: { marginTop: "6px" } }, params, curves)],
        actions: [{ text: "Kapat" }, copyAction] }).style.width = "min(900px, calc(100vw - 32px))";
}

function openStockDyno() {
    const w = S.working, slot = S.dynoSlot;
    try {
        const s = StockDyno.open(S.bun, w.model(slot));
        const n1 = v => v.toLocaleString(locale(), { maximumFractionDigits: 1, minimumFractionDigits: 1 });
        const rows = s.rpm.map((r, i) => [r, s.power[i], s.torque[i]]).filter((_, i) => i % 10 === 0);
        panel({ title: "Stok Dyno", text: modelName(w.model(slot)) + "  ·  Oyunun kendi motor verileri (parçasız)",
            content: [powerSvg(s.rpm, s.power, s.torque), table3(["Devir (dev/dk)", "Güç (kW)", "Tork (Nm)"], rows.map(r => [formatNumber(Math.round(r[0])), n1(r[1]), n1(r[2])])),
                h("p", { class: "help" }, "Vites hızları (km/sa)  ·  " + s.gearSpeeds.map((v, i) => (i + 1) + ": " + formatNumber(Math.round(v))).join("   "))] });
    } catch (error) { message(friendlyError(error)); }
}
const table3 = (head, rows) => h("table", { style: { width: "100%", borderCollapse: "collapse", margin: "10px 0", fontVariantNumeric: "tabular-nums" } },
    h("thead", {}, h("tr", {}, head.map(t => h("th", { style: { textAlign: "right", padding: "6px 10px", color: "var(--muted)", fontWeight: 600 } }, t)))),
    h("tbody", {}, rows.map((r, i) => h("tr", { style: { background: i % 2 ? "" : "var(--field)" } }, r.map(c => h("td", { style: { textAlign: "right", padding: "5px 10px" } }, c))))));
function powerSvg(rpm, power, torque) {
    const W = 720, H = 200, l = 50, r = 50, t = 12, b = 26;
    const maxP = Math.max(...power) * 1.1 || 1, maxT = Math.max(...torque) * 1.1 || 1, min = rpm[0], max = rpm[rpm.length - 1];
    const x = v => l + (v - min) / (max - min || 1) * (W - l - r);
    const line = (data, top, color) => `<polyline fill="none" stroke="${color}" stroke-width="2.2" points="${data.map((v, i) => x(rpm[i]) + "," + (t + (H - t - b) * (1 - v / top))).join(" ")}"/>`;
    const svg = `<svg viewBox="0 0 ${W} ${H}" width="100%" style="display:block" role="img" aria-label="Güç ve tork eğrisi">` +
        `<line x1="${l}" x2="${W - r}" y1="${H - b}" y2="${H - b}" stroke="var(--line)"/>` +
        `<text x="${l}" y="${H - 6}" fill="var(--muted)" font-size="12">${formatNumber(Math.round(min))}</text><text x="${W - r}" y="${H - 6}" fill="var(--muted)" font-size="12" text-anchor="end">${formatNumber(Math.round(max))} dev/dk</text>` +
        line(power, maxP, "var(--accent-lit)") + line(torque, maxT, "var(--good)") +
        `<text x="${l}" y="${t + 4}" fill="var(--accent-lit)" font-size="12">Güç (kW)</text><text x="${W - r}" y="${t + 4}" fill="var(--good)" font-size="12" text-anchor="end">Tork (Nm)</text></svg>`;
    return h("div", { html: svg });
}

let worker = null, jobs = 0;
function runEngine(input) {
    if (!worker) worker = new Worker(new URL("./dyno-worker.js", import.meta.url));
    const id = ++jobs;
    return new Promise((resolve, reject) => {
        const listen = event => {
            if (event.data.id !== id) return;
            worker.removeEventListener("message", listen);
            if (event.data.error) reject(new SaveError(event.data.error)); else resolve(event.data.result);
        };
        worker.addEventListener("message", listen);
        worker.postMessage({ id, engineUrl: ASSETS + "dyno-engine.js", input });
    });
}
function openDynoSimulation() {
    const w = S.working, slot = S.dynoSlot, setup = S.dynoSetup;
    if (S.bun && !S.bunBase64) S.bunBase64 = toBase64(S.bun);
    const report = h("div", { style: { minHeight: "48px", fontWeight: 600 } }, "Hesaplanıyor…");
    const rows = h("div");
    const detail = h("p", { class: "help" });
    const gearing = checkBox("Vites oranlarını da optimize et");
    let suggestion = null;
    const n2 = v => v == null ? "—" : Number(v).toLocaleString(locale(), { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    const show = (result, optimized) => {
        const a = result.after;
        report.innerHTML = "";
        report.append("Güç  " + n2(a.peakPower) + " kW   ·   Tork  " + n2(a.peakTorque) + " Nm", h("br"),
            "0–60 mph  " + n2(a.t60) + " sn   ·   ¼ mil  " + n2(a.quarterMile) + " sn   ·   Son hız  " +
            (a.topSpeed == null ? "—" : (a.topSpeed * 1.609344).toLocaleString(locale(), { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + " km/sa"));
        const n1 = v => Number(v).toLocaleString(locale(), { minimumFractionDigits: 1, maximumFractionDigits: 1 });
        clear(rows, table3(["Devir (dev/dk)", "Güç (kW)", "Tork (Nm)"], result.curve.map(p => [formatNumber(Math.round(p.rpm)), n1(p.power), n1(p.torque)])));
        let text = result.gears.length ? "Vites hızları (km/sa)  ·  " + result.gears.map((g, i) => (i + 1) + ": " + formatNumber(Math.round(g.speed))).join("   ") : "";
        if (optimized) {
            text += (text ? "\n" : "") + "Önceki güç: " + n2(result.before.peakPower) + " kW   ·   Önceki tork: " + n2(result.before.peakTorque) + " Nm";
            const values = result.setup;
            if (values.length !== 41 || values.some(v => v > 200)) throw new SaveError("Dyno önerisi doğrulanamadı.");
            suggestion = values;
            apply.disabled = !editable() || equal(values, dynoValues(w, slot, setup));
        }
        detail.style.whiteSpace = "pre-line";
        detail.textContent = text;
    };
    const runOnce = async optimize => {
        optimizeButton.disabled = apply.disabled = true;
        suggestion = null;
        report.textContent = optimize ? "Yarış türüne göre ayar aranıyor…" : "Hesaplanıyor…";
        try { if (!S.bunBase64) throw new SaveError("Dyno simülasyonu için oyun kataloğunu seç."); show(await runEngine(dynoInput(S.bunBase64, w, slot, setup, optimize, gearing.input.checked)), optimize); optimizeButton.disabled = false; }
        catch (error) { report.textContent = friendlyError(error); }
    };
    const optimizeButton = button("Otomatik optimize et", () => runOnce(true), { icon: "bolt" });
    const apply = button("Öneriyi hazırla", () => {
        if (!suggestion) return;
        edit(() => {
            w.setDynoParameters(slot, setup, Uint8Array.from(suggestion.slice(0, 23)));
            w.setCurve(slot, setup, false, suggestion.slice(23, 32));
            w.setCurve(slot, setup, true, suggestion.slice(32));
        }, "Dyno önerisi hazırlandı.");
        dialog.close();
    }, { primary: true });
    apply.disabled = true;
    const dialog = panel({ title: "Dyno simülasyonu", text: modelName(w.model(slot)) + " · " + DYNO_SETUPS[setup],
        content: [report, rows, detail, h("div", { class: "row" }, gearing, h("div", { style: { flex: 1 } }), optimizeButton, apply)] });
    dialog.style.width = "min(734px, calc(100vw - 32px))";
    runOnce(false);
}

// --- Inbox ---
PAGES.inbox = () => {
    const w = S.working;
    let messages = null, error = null;
    try { messages = SmsInbox.read(w.career, S.catalog ? S.catalog.smsNames : null); } catch (e) { error = e.message; }
    if (!messages) return card("SMS kutusu", null, h("p", { class: "warn" }, error));
    const unread = messages.filter(m => m.unread).length;
    if (S.smsPick != null && S.smsPick >= messages.length) S.smsPick = null;
    const pick = S.smsPick == null ? null : messages[S.smsPick];
    // InboxBrowser: count and language line on top, a filter, the list, then four buttons.
    const filters = ["Tüm mesajlar", "Okunmamış", "Okunmuş"];
    const filter = choice(filters, { label: "Mesaj filtresi", onChange: v => { S.smsFilter = v; render(); } });
    filter.fill(filters, S.smsFilter ?? 0);
    filter.style.width = "205px";
    const shown = messages.filter(m => !S.smsFilter || (S.smsFilter === 1 ? m.unread : !m.unread));
    const list = h("div", { class: "list", style: { maxHeight: "min(46vh, 420px)", marginTop: "10px" }, role: "listbox", "aria-label": "SMS mesajları" },
        shown.length ? shown.map(m => h("button", { class: "item sms-row", type: "button", "aria-selected": String(m === pick),
            onclick: () => { S.smsPick = m.index; render(); }, ondblclick: () => { S.smsPick = m.index; openMessage(m); } },
            icon("mail", 22), h("span", { class: "grow", style: { fontWeight: m.unread ? 700 : 400 } }, m.title),
            h("span", { class: "sms-state " + (m.actioned || m.read ? "muted" : "accent") },
                m.actioned ? "Yanıtlandı" : m.read ? "Okundu" : "Okunmadı")))
            : h("div", { class: "empty" }, messages.length ? "Bu filtreyle eşleşen mesaj yok." : "SMS kutusu boş."));
    const toggle = button(pick && pick.read ? "Okunmadı işaretle" : "Okundu işaretle", () => {
        edit(() => w.applyCareerData(SmsInbox.setRead(w.career, S.catalog.smsNames, pick.index, !pick.read)));
    }, { primary: true });
    toggle.disabled = !(editable() && S.catalog && pick && pick.editable);
    const all = button("Tümünü okundu işaretle", () => edit(() => w.applyCareerData(SmsInbox.setRead(w.career, S.catalog.smsNames, null, true)), "Tüm mesajlar okundu olarak hazırlandı."));
    all.disabled = !(editable() && S.catalog && messages.some(m => m.editable && m.unread));
    const view = button("Mesajı aç…", () => openMessage(pick));
    view.disabled = !(pick && pick.key);
    const language = button("Dil dosyası…", openGameFiles);
    return card(null, null,
        h("div", { class: "row", style: { justifyContent: "space-between", alignItems: "flex-start" } },
            h("div", {}, h("strong", { class: "accent" }, messages.length + " mesaj   ·   " + unread + " okunmamış"),
                h("div", { class: "muted", style: { marginTop: "8px" } }, S.language ? "Mesaj dili   ·   English.bin" : S.catalog ? "Mesaj dili seçilmedi" : "Mesaj adları için oyun kataloğu gerekli")),
            button("Oyun kataloğu aç…", openGameFiles, { icon: "open" })),
        h("div", { style: { marginTop: "12px" } }, filter),
        list, h("div", { class: "row", style: { marginTop: "14px" } }, toggle, all, view, language));
};
async function openMessage(m) {
    if (!m || !m.key) return;
    if (!S.language) {
        await message(friendlyError(new SaveError("Mesaj metinleri için oyunun LANGUAGES\\English.bin dosyasını seç.")), "Dil dosyası gerekli");
        try {
            const [file] = await pickFiles({ accept: ".bin" });
            if (!file) return;
            await useLanguage(await readFile(file));
            refresh();
        } catch (error) { message(friendlyError(error)); return; }
    }
    const subject = S.language.lookup(m.key, "_SUBJECT") ?? m.title, body = S.language.lookup(m.key, "_BODY");
    panel({ title: subject, content: h("div", { class: "card", style: { background: "var(--field)", whiteSpace: "pre-wrap" } },
        // The game writes a line break as "^".
        body == null ? "Bu mesajın metni seçili dil dosyasında bulunamadı." : body.replace(/\r\n/g, "\n").replace(/\^/g, "\n")) });
}

// ---- Start ------------------------------------------------------------------------------------
async function boot() {
    await Promise.race([initI18n(), new Promise(resolve => setTimeout(resolve, 1000))]);
    document.documentElement.classList.remove("i18n-loading");
    restoreAccent();
    buildFrame(); showIntro(); askLanguageOnce();
    document.body.dataset.boot = "frame";
    const text = async name => (await fetch(ASSETS + name)).text();
    try {
        const [library, performance, vehicles, slots] = await Promise.all(["car-library.tsv", "performance.tsv", "vehicles.tsv", "visual-slots.tsv"].map(text));
        S.cars = library.split(/\r?\n/).filter(l => l.trim()).map(l => new CarTemplate(l));
        S.performance = parsePerformance(performance);
        for (const line of vehicles.split(/\r?\n/)) { const [key, name] = line.split("\t"); if (name) S.models.set(parseInt(key, 16) >>> 0, name.trim()); }
        S.slotTable = slots;
    } catch (error) { message("Uygulama verileri yüklenemedi: " + error.message); }
    document.body.dataset.boot = "assets";
    await restoreGameFiles();
    document.body.dataset.boot = "files";
    refresh();
    await localFixture();
    try { const files = await takeLibraryFiles(); if (files.length) await openEntries(files); if (!S.working) await resumeSession(); if (new URLSearchParams(location.search).has("local")) { history.replaceState(null, "", location.pathname); await localSaves(); } }
    catch (error) { message(friendlyError(error)); }
    // Drag and drop anywhere on the page.
    let hintNode = null, depth = 0;
    document.addEventListener("dragenter", e => { if (!e.dataTransfer.types.includes("Files")) return; depth++; if (!hintNode) { hintNode = h("div", { class: "drop-hint" }, "Kaydı bırak"); document.body.append(hintNode); } });
    document.addEventListener("dragleave", () => { if (--depth <= 0 && hintNode) { hintNode.remove(); hintNode = null; depth = 0; } });
    document.addEventListener("dragover", e => e.preventDefault());
    document.addEventListener("drop", async e => {
        e.preventDefault(); depth = 0; if (hintNode) { hintNode.remove(); hintNode = null; }
        const items = Array.from(e.dataTransfer.items).filter(i => i.kind === "file");
        const entries = [];
        for (const item of items) {
            const handle = item.getAsFileSystemHandle ? item.getAsFileSystemHandle() : null;
            entries.push({ file: item.getAsFile(), handlePromise: handle });
        }
        for (const entry of entries) { try { entry.handle = entry.handlePromise ? await entry.handlePromise : null; } catch { entry.handle = null; } if (entry.handle && entry.handle.kind !== "file") entry.handle = null; }
        openEntries(entries.filter(e => e.file));
    });
    document.addEventListener("keydown", e => {
        if (!(e.ctrlKey || e.metaKey) || e.altKey) return;
        const key = e.key.toLowerCase();
        const typing = e.target instanceof Element && e.target.matches("input, textarea");
        if (key === "f") { const input = $.page.querySelector('input[placeholder*="ara" i], input[aria-label*="ara" i]'); if (input) { e.preventDefault(); input.focus(); } }
        else if (key === "s") { e.preventDefault(); saveOrExport(); }
        else if (key === "o") { e.preventDefault(); chooseSave(); }
        else if (key === "z" && !e.shiftKey && !typing) { e.preventDefault(); undo(); }
        else if ((key === "y" || key === "z" && e.shiftKey) && !typing) { e.preventDefault(); redo(); }
        else if (/^[1-6]$/.test(key)) { e.preventDefault(); select(TABS[Number(key) - 1].id); }
    });
    let reloadAllowed = false;
    const toLibrary = watchLibraryLinks("ug2", rememberSession);
    window.addEventListener("beforeunload", e => { if (pending() && !toLibrary() && !reloadAllowed) { e.preventDefault(); e.returnValue = ""; } });
    // For checking the page from the console and the test pages.
    window.pursuitLab = { state: S, hasPending: pending, allowReload: () => { reloadAllowed = true; rememberSession(); }, open: (files, handle = null) => openEntries(files.map(file => ({ file, handle }))), useBun: bytes => useBun(bytes, false).then(() => refresh()),
        useLanguage: bytes => useLanguage(bytes, false).then(() => refresh()), select };
}
boot();

// Development only (localhost): ?fixture=JANE&tab=dyno opens a test save from reference/ so
// pages can be photographed without clicking. Never active on a published site.
async function localFixture() {
    const query = new URLSearchParams(location.search);
    if (location.hostname !== "localhost" || !query.has("fixture")) return;
    const get = async path => new Uint8Array(await (await fetch(new URL("../../" + path, import.meta.url))).arrayBuffer());
    try {
        if (!S.bun) await useBun(await get("reference/disc/GLOBAL/GLOBALB.BUN"), false);
        if (!S.language) await useLanguage(await get("reference/disc/LANGUAGES/English.bin"), false);
    } catch (error) { console.warn(error); }
    await openEntries([{ file: new File([await get("reference/" + query.get("fixture"))], query.get("fixture")) }]);
    if (query.has("slot")) S.slot = S.visualSlot = S.dynoSlot = Number(query.get("slot"));
    if (query.has("tab")) { S.tab = query.get("tab"); refresh(true); }
}
