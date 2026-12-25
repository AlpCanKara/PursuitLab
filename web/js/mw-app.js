import { initI18n, locale } from "./i18n.js";
// Pursuit Lab · Need for Speed: Most Wanted (2005, PC v1.3 and the browser edition) in the
// browser. The desktop editor's pages (shared/most-wanted/*) on top of the ported,
// byte-tested save code in mw-save.js and mw-leveldb.js. Files never leave the computer.
import { h, clear, icon, button, setButtonText, numberField, textField, choice, checkBox, panel, message, ask, toast,
    download, pickFiles, readFile, formatNumber, friendlyError, wordmark, gear, registerArt, aliasArt, openSettings, openCredits, restoreAccent,
    takeLibraryFiles, preferences, askLanguageOnce, showIntro, transitionPage, moveUnderline, permitted, rememberRecent,
    recentButton, captureNumbers, countNumbers } from "./ui.js";
import * as mw from "./mw-save.js";
import { readLevelDb, findSaves } from "./mw-leveldb.js";
import { backups, files } from "./store.js";
import { remember, restore, watchLibraryLinks } from "./session.js";

// The library card shows this session and "Oturuma dön" brings it back with its pending changes.
function rememberSession() {
    if (!M.working) return;
    remember('mw', { profile: safe(() => mw.readAlias(M.working), '') || M.name, pending: pending() },
        { name: M.name, handle: M.handle, original: M.original, working: M.working, mode: M.mode, readOnly: M.readOnly, source: M.source,
            diskModified: M.diskModified, tab: M.tab });
}
async function resumeSession() {
    const s = await restore('mw');
    if (!s || !s.working || s.working.length !== mw.SIZE) return;
    Object.assign(M, { name: s.name, handle: s.handle ?? null, original: s.original, working: s.working,
            mode: s.mode, readOnly: !!s.readOnly,
        diskModified: s.diskModified, undo: [], redo: [], tuneRow: null, raceChoice: new Set(),
            status: { text: s.name + ' · oturum geri yüklendi',
            tone: null } });
    if (s.source) M.source = s.source;
    if (s.tab && s.tab !== M.tab) select(s.tab);
}

const SHARED = new URL("../../shared/most-wanted/", import.meta.url).href;
const DATA = new URL("../data/", import.meta.url).href;
const RIVALS = ["", "Razor", "Bull", "Ronnie", "JV", "Webster", "Ming", "Kaze", "Jewels", "Earl", "Baron", "Big Lou", "Izzy",
"Vic", "Taz", "Sonny"];
// Junkman marker ids 1-17, 20, 21 in the desktop app's order.
const MARKERS = ["Fren", "Motor", "NOS", "Turbo", "Süspansiyon", "Lastik", "Şanzıman", "Gövde kiti", "Kaput", "Spoiler",
"Jant",
    "Tavan hava girişi", "Gösterge", "Vinil", "Çıkartma", "Boya", "Hapisten çıkma", "Ek haciz hakkı", "Aracı hacizden çıkarma"];
const MARKER_HELP = ["Özel fren yükseltme hakkı", "Özel motor yükseltme hakkı", "Özel nitro yükseltme hakkı",
    "Uyumlu araç için güç yükseltmesi",
    "Özel süspansiyon yükseltmesi", "Özel lastik yükseltme hakkı", "Özel şanzıman yükseltmesi", "Özel gövde kiti hakkı",
    "Özel kaput hakkı",
    "Özel spoiler hakkı", "Özel jant hakkı", "Tavan hava girişi hakkı", "Özel gösterge hakkı", "Özel vinil hakkı",
    "Çıkartma ödül hakkı",
    "Boya ödül hakkı", "Yakalanınca ücretsiz çıkış", "Araç için bir ek haciz çizgisi", "Hacizli aracı geri alma hakkı"];
const markerId = index => index < 17 ? index + 1 : index + 3;
const markerName = id => id === 18 ? "Pembe kâğıt" : id === 19 ? "Ekstra para" : MARKERS[id <= 17 ? id - 1 : id - 3];
const CHECKS = ["MD5", "CRC 1", "Veri CRC", "CRC 2"];
const TABS = [
    {id:'overview',name:'Genel bakış',icon:'bounty',
            title:'Kariyerin. Kontrol sende.',text:'Bir bölüm seç, değişiklikleri hazırla ve kaydetmeden önce gözden geçir.'},
    {id:'blacklist',name:'Blacklist',icon:'blacklist_top_15'},
    {id:'garage',name:'Garaj & Polis',icon:'cat_police',title:'Garaj',text:'Araçları modele veya kayıt bölümüne göre bul.'},
    {id:'workshop',name:'Araç atölyesi',icon:'rival_race',title:'Aracını seç. Tarzını oluştur.',
        text:'Takılı parçaları düzenle veya koleksiyonuna yeni bir araç ekle.'},
    {id:'junkman',name:'Junkman',icon:'cat_bonus_markers',
            title:'Junkman atölyesi',text:'Ödül hakkı ekle. Oyundaki dükkânda aracına tak.'},
    {id:'files',name:'Yedekler',icon:'reset',title:'Kayıtların güvende olsun.',
            text:'Yedek oluştur, eski bir kayda dön veya dosyanın sağlığını kontrol et.'}
];

const M = {
    name: null, handle: null, original: null, working: null, mode: null, readOnly: false,
    undo: [], redo: [], tab: "overview", status: null, schedule: new Map(), templates: [], stages: new Map(),
    tuneRow: null, donor: null, donorName: null, raceChoice: new Set(), stageRank: 1, stageVariant: "chapter_start", found: []
};
const $ = {};
const equal = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);
const u16 = (d, at) => d[at] | d[at + 1] << 8;
const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;
const f32 = (d, at) => new DataView(d.buffer, d.byteOffset + at, 4).getFloat32(0, true);

// The MD5 + three CRCs take a few ms; every button asks "editable?" while a page is drawn, so the
// answer is kept per working copy (each edit makes a new array, so a changed save is re-checked).
const checkCache = new WeakMap();
const checks = () => {
    const w = M.working;
    if (!w) return null;
    if (!checkCache.has(w)) { let result;
        try { result = mw.inspectIntegrity(w); } catch { result = null; } checkCache.set(w, result); }
    return checkCache.get(w);
};
const valid = () => { const c = checks();
    return c != null && c.every(Boolean); };
const editable = () => M.working != null && !M.readOnly && valid();
const pending = () => M.working != null && !equal(M.working, M.original);
const safe = (read, fallback) => { try { return read(); } catch { return fallback; } };
const rank = () => M.working[0x4038];
const heatOf = at => { const v = f32(M.working, at + 0x0c);
    return Number.isFinite(v) ? Math.max(1, Math.min(5, v)) : 1; };
const heatText = at => "x" + heatOf(at).toLocaleString(locale(), {minimumFractionDigits:1,maximumFractionDigits:1});

// ---- Edits, undo, redo ---------------------------------------------------------------------
// work gets a copy of the working save and returns the new bytes (or edits the copy in place).
function edit(work, note, updateJobs) {
    if (!M.working || M.readOnly) return;
    try {
        const copy = M.working.slice();
        const next = work(copy) ?? copy;
        if (equal(next, M.working)) { if (note) toast("Değişiklik yok: kayıt zaten böyle.");
            return; }
        M.undo.push(M.working);
        if (M.undo.length > 32) M.undo.shift();
        M.redo = [];
        const previousJobs = jobsFor(M.working);
        M.working = next;
        jobStates.set(next, updateJobs ? updateJobs(previousJobs) : previousJobs);
        M.status = note ? { text: note, tone: "warn" } : null;
        refresh();
        toast(note || "Değişiklik hazır.", undo);
        $.save.classList.remove("pulse");
        void $.save.offsetWidth;
        $.save.classList.add("pulse");
    } catch (error) { message(friendlyError(error));
        refresh(); }
}
// Jobs belong to each undo snapshot, so ordinary undo and redo also restore their labels.
const jobStates = new WeakMap();
const jobsFor = bytes => jobStates.get(bytes) || [];
function jobPatch(before, after) {
    const changes = [];
    for (let i = 0x1c; i < before.length - 16; i++)
        if (before[i] !== after[i]) changes.push([i, before[i], after[i]]);
    return changes;
}
function prepareJob(kind, key, name, work, note) {
    let job;
    edit(d => {
        const before = d.slice();
        d = work(d) || d;
        job = { kind, key, name, changes: jobPatch(before, d) };
        return refreshed(d);
    }, note, jobs => jobs.concat(job));
}
function cancelJobs(kind, key) {
    const jobs = jobsFor(M.working).filter(j => j.kind === kind && j.key === key);
    if (!jobs.length) throw new mw.SaveError('Geri alınacak hazırlık bulunamadı.');
    edit(d => {
        for (const job of jobs.slice().reverse()) {
            if (job.kind === 'build' && job.changes.some(change => change[0] === 0x4034) && mw.garageSlots(d).length > 1) throw new mw.SaveError('Aktif araç olan bu hazırlığı çıkarmadan önce diğer kariyer araçlarını geri al.');
            for (const [at, before, after] of job.changes)
                if (d[at] !== after) throw new mw.SaveError('Bu hazırlığın kullandığı alanlar daha sonra değiştirildi. Diğer değişiklikleri korumak için önce bu değişiklikleri geri al.');
            for (const [at, before] of job.changes) d[at] = before;
        }
        return refreshed(d);
    }, 'Hazırlık geri alındı.', all => all.filter(j => !jobs.includes(j)));
}
function galleryCapacity(career) {
    const d = M.working.slice(), probe = new mw.CarBuild();
    Object.assign(probe, { career, pinkSlip: false, misc: 0, signature: new Uint8Array(8), parts: new Uint8Array(0x198) });
    let count = 0;
    try { while (count < 119) { probe.apply(d);
            count++; } } catch (e) { if (!(e instanceof mw.SaveError)) throw e; }
    return count;
}
function prepareBuilds(builds) {
    const available = galleryCapacity(!M.galleryMyCars);
    if (builds.length > available) throw new mw.SaveError('Bu hedefte yalnızca ' + available + ' araç için uygun boş yer var.');
    let added = [];
    edit(d => {
        for (const build of builds) {
            const before = d.slice();
            build.apply(d);
            const car = mw.ownedCars(d).find(c => !mw.ownedCars(before).some(old => old.row === c.row));
            if (!car) throw new mw.SaveError('Eklenen araç doğrulanamadı.');
            const changes=jobPatch(before,d), seen=new Set(changes.map(change=>change[0]));
            const ranges=[[car.row,20],[car.parts,0x198]];
            if(car.slot!==255){const slot=mw.garageSlots(d).find(at=>d[at]===car.slot);
                ranges.push([slot,0x38]);}
            for(const [start,size] of ranges)for(let at=start;at<start+size;at++)if(!seen.has(at))changes.push([at,before[at],
            d[at]]);
            added.push({kind:'build', key: Symbol(),
                    name: build.name, target: car.slot === 255 ? 'Arabalarım' : 'Kariyer yuvası ' + (car.slot + 1),
                changes});
        }
        return refreshed(d);
    }, 'Araçlar eklenmeye hazır.', jobs => jobs.concat(added));
}
const refreshed = d => { mw.refreshIntegrity(d);
    return d; };
function undo() { if (!M.undo.length) return;
    M.redo.push(M.working);
    M.working = M.undo.pop();
    M.status = null;
    refresh(); }
function redo() { if (!M.redo.length) return;
    M.undo.push(M.working);
    M.working = M.redo.pop();
    M.status = null;
    refresh(); }

// ---- Opening ----------------------------------------------------------------------------------
async function canDiscard() { return !pending() || ask("Kaydedilmemiş değişiklikler silinsin mi?"); }

async function openBytes(bytes, name, { handle = null, mode = "Dosya", readOnly = false } = {}) {
    if (bytes.length !== mw.SIZE) throw new mw.SaveError("Bu dosya Need for Speed: Most Wanted (PC v1.3) kaydı değil. Kayıt " + formatNumber(mw.SIZE) + " bayt olmalı.");
    if (!mw.recognizesHeader(u32(bytes, 0)) || u32(bytes, 4) !== mw.SIZE) throw new mw.SaveError("Kayıt başlığı tanınmadı.");
    if (!(await canDiscard())) return false;
    if (!readOnly && safe(() => mw.inspectIntegrity(bytes).every(Boolean), false)) {
        try { if (!(await backups.list('mw')).some(b => b.name === name)) await backups.add({game:'mw',name,bytes:bytes.slice()}); }
        catch (e) { throw new mw.SaveError('İlk yedek oluşturulamadı. Kayıt açılmadı: ' + friendlyError(e)); }
    }
    if (handle) { await rememberRecent("mw", [handle]).catch(() => {});
        try { M.diskModified = (await handle.getFile()).lastModified; } catch {} }
    Object.assign(M, { name, handle, original: bytes, working: bytes.slice(), mode, readOnly, undo: [], redo: [], tuneRow: null,
        raceChoice: new Set(),
        status: { text: name + " açıldı", tone: null } });
    refresh(true);
    return true;
}
async function chooseSave() {
    try {
        if (window.showOpenFilePicker) {
            try {
                const [handle] = await window.showOpenFilePicker({ id: "mw-save" });
                return await openBytes(await readFile(await handle.getFile()), handle.name, { handle });
            } catch (error) { if (error.name === "AbortError") return;
                if (!(error instanceof mw.SaveError)) throw error;
                else throw error; }
        }
        const [file] = await pickFiles();
        if (file) await openBytes(await readFile(file), file.name);
    } catch (error) { message(friendlyError(error)); }
}

// The browser edition keeps its saves in the browser's own file system: a LevelDB index
// ("Paths") names each file. The player picks that folder; we read the index and list saves.
async function scanDirectory(root) {
    const found = [];
    async function walk(dir, depth) {
        let paths = null;
        for await (const [name, item] of dir.entries()) if (name === "Paths" && item.kind === "directory") paths = item;
        if (paths) {
            const files = new Map();
            for await (const [name, item] of paths.entries())
                if (item.kind === "file" && name !== "LOCK") files.set(name, await readFile(await item.getFile()));
            if (!files.has("CURRENT")) return;
            let saves;
            try { saves = findSaves(readLevelDb(files)); } catch { return; }
            for (const save of saves) {
                let target = dir;
                const parts = save.file.split("/");
                try {
                    for (const part of parts.slice(0, -1)) target = await target.getDirectoryHandle(part);
                    const handle = await target.getFileHandle(parts[parts.length - 1]);
                    const file = await handle.getFile();
                    if (file.size > 0) found.push(Object.assign({}, save, { handle, modified: file.lastModified }));
                } catch { /* backing file missing */ }
            }
            return;
        }
        if (depth === 0) return;
        for await (const [, item] of dir.entries()) if (item.kind === "directory") await walk(item, depth - 1);
    }
    await walk(root, 6);
    return found;
}
async function scanFileList(list) {
    const byPath = new Map(list.map(f => [f.webkitRelativePath.replace(/\\/g, "/"), f]));
    const found = [];
    const indexes = new Set(list.map(f => f.webkitRelativePath.replace(/\\/g,
        "/")).filter(p => /\/Paths\/CURRENT$/.test(p)).map(p => p.slice(0, -"Paths/CURRENT".length)));
    for (const base of indexes) {
        const files = new Map();
        for (const [path, file] of byPath) if (path.startsWith(base + "Paths/") && !path.slice(base.length + 6).includes("/") && !path.endsWith("/LOCK"))
            files.set(path.slice(base.length + 6), await readFile(file));
        let saves;
        try { saves = findSaves(readLevelDb(files)); } catch { continue; }
        for (const save of saves) {
            const file = byPath.get(base + save.file);
            if (file && file.size > 0) found.push(Object.assign({}, save, { file, modified: file.lastModified }));
        }
    }
    return found;
}

function openFinder() {
    const list = h("div", { class: "list", style: { maxHeight: "300px" } });
    const draw = () => clear(list, M.found.length ? M.found.sort((a, b) => b.modified - a.modified).map(s => h("div", { class: "item",
        style: { cursor: "default" } },
        h("div", { class: "grow" }, h("strong", {},
            s.name), h("div", { class: "help" }, s.mode + (s.account ? "  ·  " + s.account : "") + "  ·  " + new Date(s.modified).toLocaleString(locale()))),
        s.mode === "Çevrimiçi" ? h("span", { class: "pill warn" }, "SALT OKUNUR") : null,
        button("Aç", async () => {
            try {
                const file = s.handle ? await s.handle.getFile() : s.file;
                if (await openBytes(await readFile(file), s.name, { handle: s.handle ?? null,
                        mode: s.mode, readOnly: s.mode === "Çevrimiçi" })) dialog.close();
            } catch (error) { message(friendlyError(error)); }
        }, { small: true, primary: true })))
        : h("div", { class: "empty" }, "Henüz klasör seçilmedi."));
    draw();
    // Chrome will not hand its own profile folder to the folder picker (it shows "contains
    // system files" and returns as if cancelled). The plain folder upload has no such limit,
    // so it is offered as a second way in; saves found that way are read-only and download on save.
    const scan = async (upload = false) => {
        try {
            if (window.showDirectoryPicker && !upload) {
                const root = await window.showDirectoryPicker({ id: "mw-browser", mode: "readwrite" });
                M.directory = root;
                M.source = "Tarayıcı";
                await files.put("mw-directory", root);
                await files.put("mw-source", M.source);
                M.tracking = true;
                clear(list, h("div", { class: "empty" }, "Klasör taranıyor…"));
                M.found = await scanDirectory(root);
            } else {
                const input = h("input", { type: "file", webkitdirectory: true, style: { display: "none" } });
                document.body.append(input);
                const files = await new Promise(resolve => { input.onchange = () => resolve(Array.from(input.files));
                    input.click(); });
                input.remove();
                clear(list, h("div", { class: "empty" }, "Klasör taranıyor…"));
                M.found = await scanFileList(files);
            }
            draw();
            refresh();
            if (!M.found.length) clear(list, h("div",
                { class: "empty" }, "Bu klasörde Most Wanted kaydı bulunamadı. Tarayıcı profilinin \"File System\" klasörünü seç."));
        } catch (error) {
            if (error.name === "AbortError") return;
            message(error.name === "SecurityError" || error.name === "NotAllowedError"
                ? "Tarayıcı bu klasörü açtırmadı. Chrome kendi profil klasörünü korur: oyunu Chrome'da oynuyorsan bu sayfayı Edge'de aç (ya da tersi)."
                : friendlyError(error));
            draw();
        }
    };
    const path = (label, text) => h("div", { style: { marginBottom: "10px" } }, h("div", { class: "tag" }, label), h("code",
    { style: { wordBreak: "break-all", color: "var(--text)" } }, text));
    const dialog = panel({ title: "Kaydını bul",
            text: "Most Wanted'ı tarayıcıda oynuyorsan kayıtların tarayıcının kendi klasöründe durur. O klasörü bir kez seç; kayıtlar listelenir. Seçmeden önce oyunu kapat veya ana menüye dön.",
        content: [path("Chrome", "%LOCALAPPDATA%\\Google\\Chrome\\User Data\\Default\\File System"),
            path("Edge", "%LOCALAPPDATA%\\Microsoft\\Edge\\User Data\\Default\\File System"),
            path("PC sürümü", "Belgeler\\NFS Most Wanted\\<profil>\\<profil>  (Kayıt aç ile doğrudan seç)"),
            h("div", { class: "row", style: { margin: "6px 0 6px" } }, button("Klasörü seç…", () => scan(false), { primary: true,
                icon: "open" }),
                button("Klasör açılmıyorsa: yükleyerek seç…", () => scan(true))),
            h("p", { class: "help", style: { margin: "0 0 14px" } },
                "Chrome kendi klasörünü \"sistem dosyaları içeriyor\" diyerek açtırmazsa ikinci düğmeyi kullan (tarayıcı \"dosyalar yüklensin mi\" diye sorar; hiçbir şey internete gitmez). " +
                "Bu yolla açılan kayıt kaydedilince indirilir. Doğrudan yazmak için bu sayfayı Edge'de açıp Chrome'un klasörünü seçebilirsin. Çevrimiçi kayıtlar yalnızca görüntülenir."),
            list] });
}

async function restoreDirectory(request = false) {
    try {
        M.directory = M.directory || await files.get("mw-directory");
        M.source = M.source || await files.get("mw-source");
        if (!M.directory || !await permitted(M.directory, request)) { M.tracking = false;
            refresh();
            return; }
        M.found = await scanDirectory(M.directory);
        M.tracking = true;
        refresh();
    } catch (e) { M.tracking = false;
        refresh();
        if (request) message(friendlyError(e)); }
}
function sourceMenu() {
    const selectBrowser = async name => { if (!(await canDiscard())) return;
        try {
            const root = await window.showDirectoryPicker({ id: "mw-" + name.toLowerCase(), mode: "readwrite" });
            M.directory = root;
            M.source = name;
            await files.put("mw-directory", root);
            await files.put("mw-source", name);
            await restoreDirectory(false);
            dialog.close();
        } catch (e) { if (e.name !== "AbortError") message(friendlyError(e)); }
    };
    const dialog = panel({ title: "Kayıt kaynağı", content: [
        button("Windows · kayıt dosyası aç", async () => { if (!(await canDiscard())) return;
            M.source = "Windows";
            M.tracking = false;
            M.directory = null;
            files.remove("mw-directory").catch(() => {});
            files.put("mw-source", "Windows").catch(() => {});
            M.found = [];
            refresh();
            dialog.close();
            chooseSave(); }),
        window.showDirectoryPicker ? button("Chrome · klasör seç", () => selectBrowser("Chrome")) : null,
        window.showDirectoryPicker ? button("Edge · klasör seç", () => selectBrowser("Edge")) : null,
        button("Hatırlanan klasöre izin ver ve tara", () => restoreDirectory(true))
        ] });
}
async function checkDisk() {
    const handle = M.handle, modified = M.diskModified;
    if (!handle || modified == null || document.hidden) return;
    try {
        if (!await permitted(handle)) return;
        const file = await handle.getFile();
        if (handle !== M.handle || file.lastModified === modified) return;
        M.diskModified = file.lastModified;
        if (preferences().autoRefresh && !pending()) {
            await openBytes(await readFile(file), M.name, { handle, mode: M.mode, readOnly: M.readOnly });
            toast("Kayıt diskte değişti ve yenilendi.");
            return;
        }
        M.status = { text: "Kayıt diskte değişti. Yeniden açmadan üzerine yazma.", tone: "warn" };
        refresh();
        message("Açık kayıt diskte değişti. Oyunda yapılan değişiklikleri görmek için kaydı yeniden aç. Hazırladığın değişiklikler korunur.",
        "Kayıt diskte değişti");
    } catch {}
}

// ---- Saving ---------------------------------------------------------------------------------
function reviewLines() {
    const a = M.original, b = M.working, lines = [];
    const bal = d => safe(() => mw.readBalance(d), u32(d, 0x4039));
    if (!safe(() => mw.inspectIntegrity(a).every(Boolean), false)) lines.push("Sağlama kodları yeniden hesaplanır");
    if (bal(a) !== bal(b)) lines.push("Para  " + formatNumber(bal(a)) + " → " + formatNumber(bal(b)));
    if (mw.readAlias(a) !== mw.readAlias(b)) lines.push("Profil adı  " + mw.readAlias(a) + " → " + mw.readAlias(b));
    if (a[0x4038] !== b[0x4038]) lines.push("Blacklist sırası  #" + a[0x4038] + " → #" + b[0x4038]);
    const markers = Array.from({ length: 19 }, (_, i) => markerId(i)).map(id => [id, mw.markerCount(a, id), mw.markerCount(b,
    id)]).filter(([, x, y]) => x !== y);
    if (markers.length) lines.push("Junkman  " + markers.map(([id, x, y]) => markerName(id) + " " + x + " → " + y).join(", "));
    const slotsA = safe(() => mw.garageSlots(a), []), slotsB = safe(() => mw.garageSlots(b), []);
    const cars = safe(() => mw.ownedCars(b), []);
    for (const at of slotsB) {
        const slot = b[at], old = slotsA.find(o => a[o] === slot);
        const name = (cars.find(c => c.slot === slot)?.name ?? "Kariyer aracı") + " · Yuva " + (slot + 1);
        if (old == null) { lines.push(name + "  eklendi");
            continue; }
        const parts = [];
        if (!equal(a.subarray(old + 0x0c, old + 0x10), b.subarray(at + 0x0c, at + 0x10))) parts.push("Heat");
        if (u32(a, old + 0x10) !== u32(b, at + 0x10)) parts.push("Bounty " + formatNumber(u32(a,
            old + 0x10)) + " → " + formatNumber(u32(b,
        at + 0x10)));
        if (u16(a, old + 0x14) !== u16(b, at + 0x14)) parts.push("Kaçış " + u16(a, old + 0x14) + " → " + u16(b, at + 0x14));
        if (u16(a, old + 0x16) !== u16(b, at + 0x16)) parts.push("Yakalanma " + u16(a, old + 0x16) + " → " + u16(b, at + 0x16));
        if (a[old + 3] !== b[at + 3]) parts.push("Haciz çizgileri " + a[old + 3] + " → " + b[at + 3]);
        if (parts.length) lines.push(name + "  " + parts.join("  ·  "));
    }
    const carsA = safe(() => mw.ownedCars(a), []);
    for (const car of cars) {
        const old = carsA.find(c => c.row === car.row && c.number === car.number);
        if (!old) lines.push(car.name + "  garaja eklendi");
        else if (old.slot !== car.slot) lines.push(car.name + (car.slot === 255 ? "  Arabalarım'a taşındı" : "  kariyer garajına taşındı"));
        else if (old.parts >= 0 && car.parts >= 0 && !equal(a.subarray(old.parts, old.parts + 0x198), b.subarray(car.parts,
        car.parts + 0x198))) lines.push(car.name + "  parçalar veya görünüm");
    }
    const pa = safe(() => mw.readBlacklist(a, M.schedule), null), pb = safe(() => mw.readBlacklist(b, M.schedule), null);
    if (pa && pb && pa.races && pb.races) {
        const done = pb.races.filter(r => r.done && !pa.races.find(o => o.hash === r.hash)?.done).length;
        if (done) lines.push(done + " Blacklist yarışı tamamlandı");
    }
    if (lines.length === 0 && pending()) lines.push("Kariyer verisinde değişiklik");
    return lines;
}
const reviewList = lines => h("ul", { class: "list", style: { listStyle: "none", margin: 0, padding: "4px 0", maxHeight: "320px" } },
    lines.length ? lines.map(line => h("li", { class: "item", style: { cursor: "default" } }, h("span", { class: "grow",
        style: { whiteSpace: "normal" } }, line)))
        : h("li", { class: "empty" }, "Kayda yazılacak değişiklik yok."));

async function save() {
    if (!M.working || $.save.disabled) return;
    const inPlace = M.handle && M.handle.createWritable;
    const go = !preferences().confirmSave || await panel({ title: "Yedekle ve kaydet", content: reviewList(reviewLines()),
        text: inPlace ? "Önce dosyanın eski hâli bu tarayıcıda saklanır, sonra kayıt güncellenir. Oyun açıksa önce ana menüye dön."
            : "Bu tarayıcı dosyanın üzerine yazamıyor. Düzenlenmiş kayıt indirilecek; oyundaki dosyanın yerine koy. Eski hâli bu tarayıcıda yedeklenir.",
        actions: [{ text: "Vazgeç", value: false }, { text: "Yedekle ve kaydet", primary: true, value: true, icon: "save" }] }).done;
    if (!go) return;
    try {
        mw.readBalance(M.working);
        // Permission and the "changed on disk" check come first, so a refused or stale save
        // leaves no backup behind.
        if (inPlace) {
            if ((await M.handle.queryPermission({ mode: "readwrite" })) !== "granted" &&
                (await M.handle.requestPermission({ mode: "readwrite" })) !== "granted")
                throw new mw.SaveError("Tarayıcı dosyaya yazma izni vermedi. Değişiklikler kaybolmadı; Kopyayı dışa aktar'ı kullanabilirsin.");
            const disk = await readFile(await M.handle.getFile());
            if (!equal(disk, M.original)) {
                const decision = await panel({title:'Dosya değişti',
                        text:'Kayıt diskte değişti; üzerine yazılmadı. Hazırlanan değişiklikleri kopya olarak indirebilirsin.',
                    actions:[{text:'Vazgeç',value:'cancel'},{text:'Kopyayı dışa aktar',value:'export'},{text:'Diskteki hâli aç',
                        value:'open'}]}).done;
                if (decision === 'export') download(M.working,M.name);
                if (decision === 'open' && await ask('Hazırladığın değişiklikler silinsin mi?')) {
                    M.working = M.original;
                    await openBytes(disk, M.name, { handle: M.handle, mode: M.mode, readOnly: M.readOnly });
                }
                return;
            }
        }
        try { await backups.add({ game: "mw", name: M.name, bytes: M.original }); }
        catch { download(M.original, M.name + ".bak"); }
        let note;
        if (inPlace) {
            const writer = await M.handle.createWritable();
            await writer.write(M.working);
            await writer.close();
            note = "Kaydedildi  ·  Eski hâli Yedekler'de";
        } else {
            download(M.working, M.name);
            note = "İndirildi: " + M.name + "  ·  Oyundaki dosyanın yerine koy";
        }
        M.original = M.working.slice();
        M.undo = [];
        M.redo = [];
        jobStates.set(M.working, []);
        if (inPlace) try { M.diskModified = (await M.handle.getFile()).lastModified; } catch {}
        M.status = { text: note, tone: "good" };
        refresh();
        $.health.classList.remove("flash");
        void $.health.offsetWidth;
        $.health.classList.add("flash");
    } catch (error) { message(friendlyError(error)); }
}

// ---- Desktop frame and artwork ---------------------------------------------------------------
registerArt(SHARED+'nav-art/', 'nav_career nav_garage nav_junkman nav_profile nav_save nav_tuning'.split(' '));
registerArt(SHARED+'reward-art/', 'apply_memory cat_bonus_markers cat_parts cat_performance cat_police cat_unknown cat_visual checksums open perf_brakes perf_engine perf_nos perf_supercharger perf_suspension perf_tires perf_transmission perf_turbo pink_slip pol_badge pol_impound_release pol_impound_strike pol_jail pol_money reset save vis_body vis_decal vis_gauge vis_hood vis_rims vis_roof vis_spoiler vis_spray vis_vinyl'.split(' '));
registerArt(SHARED+'career-art/', 'blacklist_top_15 boss_race_key_2 bounty circuit cops_damaged cops_taken_out cost_to_state drag heat infractions lap_knockout milestone_main pursuit_bounty pursuit_duration pursuit_maxtime pursuit_mintime race_events rival_race roadblocks speedtrap spikestrips sprint tollbooth'.split(' '));
aliasArt({car:'nav_garage',profile:'nav_profile',shield:'pol_badge',flag:'race_events',bolt:'cat_performance'});
const PART_ICONS = ['perf_tires','perf_brakes','perf_suspension','perf_transmission','perf_engine','perf_turbo','perf_nos'];
const REWARD_ICONS = ['', 'perf_brakes','perf_engine','perf_nos','perf_turbo','perf_suspension','perf_tires','perf_transmission',
'vis_body','vis_hood','vis_spoiler','vis_rims','vis_roof','vis_gauge','vis_vinyl','vis_decal','vis_spray','pol_jail','pink_slip',
'pol_money','pol_impound_strike','pol_impound_release'];
const REAL_NAMES = ['', 'Clarence Callahan','Toru Sato','Ronald McCrea','Joe Vega','Wes Allen','Hector Domingo','Kira Nakazato',
'Jade Barrett','Eugene James','Karl Smit','Lou Park','Isabel Diaz','Victor Vasquez','Vince Kilic','Ho Seun'];
const BOSS = 'BMW_M3_GTR Mercedes_SLR_McLaren Aston_Martin_DB9 Dodge_Viper_SRT10 Corvette_C6 Lamborghini_Gallardo Mercedes_CLK_500 Ford_Mustang_GT Mitsubishi_Lancer_EVO_VIII Porsche_Cayman_S Mitsubishi_Eclipse Mazda_RX_8 Toyota_Supra Lexus_IS300 VW_Golf_GTI'.split(' ');
const portrait = n => SHARED+'rival-runtime/rival_'+String(n).padStart(2,'0')+'_hero_fg.png';
const progress = () => mw.readBlacklist(M.working,M.schedule);
const cars = () => safe(()=>mw.ownedCars(M.working),[]);
const slots = () => safe(()=>mw.garageSlots(M.working),[]);
const row = (...nodes) => h('div',{class:'row'},nodes);
const card = (title,...nodes) => h('section',{class:'card mw-card'},title ? h('h2',{},title) : null,nodes);
const help = text => h('div',{class:'help'},text);
const tag = (text,tone='') => h('span',{class:'mw-tag '+tone},text);
function action(text,fn,options={}) { const b=button(text,async()=>{try {await fn();}catch(e){message(friendlyError(e));}},
    options);
    b.disabled=!editable();
    return b; }
const modify = (options,note) => edit(d=>mw.editSave(d,mw.readBalance(d),options),note);
function buildFrame() {
    document.body.classList.add('mw');
    $.profiles=choice([],{label:'Açık kayıt',onChange:async i=>{const s=M.found[i];
            if(!s)return;
            try{await openBytes(await readFile(s.handle?await s.handle.getFile():s.file),s.name,{handle:s.handle,mode:s.mode,
                    readOnly:s.mode==='Çevrimiçi'});}catch(e){message(friendlyError(e));}}});
    $.health=h('button',{class:'health',onclick:showIntegrity},h('i',{class:'dot'},'?'),h('span',{},'Kontrol yok'));
    $.state=h('div',{class:'state'});
    $.singlePlayer=button('Tek oyunculu kayıt seç',openFinder);
    $.tabs=h('nav',{class:'tabs',role:'tablist'});
    $.tabButtons=TABS.map((t,i)=>h('button',{class:'tab',role:'tab',onclick:()=>select(t.id),title:'Ctrl+'+(i+1)},icon(t.icon,
    28),h('span',{},t.name)));
    $.underline=h('div',{class:'underline',style:{transition:'none'}});
    $.tabs.append(...$.tabButtons,$.underline);
    const resources=button('Kaynaklar',openCredits);
    const settings=h('button',{class:'btn',onclick:openSettings},gear(),h('span',{},'Ayarlar'));
    $.page=h('main',{class:'page',id:'page'});
    $.status=h('div',{class:'status'});
    $.restore=button('Son yedeğe dön',restoreLatest,{icon:'reset'});
    $.undo=button('Geri al',undo);
    $.review=button('Değişiklikleri gör',()=>panel({title:'Kaydetmeden önce · Değişiklik özeti',content:[h('h3',{},
        'HAZIRLADIĞIN DEĞİŞİKLİKLER'),help('Seçili profil: '+mw.readAlias(M.working)+' · '+M.name),reviewList(reviewLines()),
        help('Kaydet düğmesi önce yedek oluşturur, sonra bu ayarları dosyaya yazar. İşlem bitince oyunda profilini yeniden yükle.')],
        actions:[{text:'Düzenlemeye dön',primary:true}]}),{icon:'milestone_main'});
    $.stage=button('Aşamayı hazırla',prepareStage,{primary:true});
    $.save=button('Yedekle ve kaydet',save,{icon:'apply_memory',primary:true});
    clear(document.getElementById('app'),h('div',{class:'app'},h('header',{class:'top'},
    h('div',{class:'head1'},h('a',{class:'brand',href:'index.html'},wordmark(),h('span',{class:'rule'}),h('span',{class:'game'},
    'Most Wanted')),h('div',{class:'grow'}),resources,settings,h('a',{class:'btn',href:'index.html'},'‹ Oyunlar')),
    h('div',{class:'head2'},button('Kaydını bul ▾',openFinder),$.source=button('Windows ▾',sourceMenu),h('div',{class:'grow'},
    $.profiles),recentButton(async item=>openBytes(await readFile(await item.handles[0].getFile()),
    item.handles[0].name,{handle:item.handles[0]}),
    'mw'),button('Kayıt aç',chooseSave),$.health),row($.state,$.singlePlayer),$.tabs),$.page,
    h('footer',{class:'foot'},h('div',{class:'card'},$.status,$.restore,$.undo,$.review,$.stage,$.save))));
    window.addEventListener('resize',placeUnderline);
}
function placeUnderline(){moveUnderline($.underline,$.tabButtons[TABS.findIndex(t=>t.id===M.tab)]);}
function select(id){if(!TABS.some(t=>t.id===id)||M.tab===id)return;
    const direction=Math.sign(TABS.findIndex(t=>t.id===id)-TABS.findIndex(t=>t.id===M.tab))||1;
    transitionPage($.page,()=>{M.tab=id;
        refresh();
        $.page.scrollTop=0;},direction);}
function refresh(){
    rememberSession();
    const w=M.working, ok=w&&valid();
    setButtonText($.source, (M.source || 'Windows')+' ▾');
    $.profiles.fill(M.found.length?M.found.map(s=>s.name+' · '+s.mode):[w?M.name+' · Yerel kayıt':'Kayıt seçilmedi'],Math.max(0,
    M.found.findIndex(s=>s.name===M.name)));
    $.health.className='health'+(w?(ok?' ok':' fix'):'');
    $.health.querySelector('span').textContent=w?(ok?'Kayıt sağlam':'Kayıtta sorun'):'Kontrol yok';
    $.health.querySelector('.dot').textContent=w?(ok?'✓':'!'):'?';
    $.singlePlayer.hidden=!M.readOnly;
    $.state.textContent=(M.tracking?'● PROFİL TAKİBİ AÇIK  ·  ':'')+(w?(M.readOnly?'ÇEVRİMİÇİ KAYIT · SALT OKUNUR':M.handle?'DOSYAYA DOĞRUDAN YAZILIR':'KAYDEDİNCE İNDİRİLİR'):'MOST WANTED · KAYIT SEÇ');
    $.state.className='state '+(M.readOnly?'warn':'good');
    $.tabButtons.forEach((b,i)=>{b.setAttribute('aria-selected',String(TABS[i].id===M.tab));});
    $.tabButtons.forEach(b=>b.classList.toggle('has-pending',pending()&&b.getAttribute('aria-selected')==='true'));
    setButtonText($.save,'Yedekle ve kaydet'+(pending()?' ('+Math.max(1,M.undo.length)+')':''));
    $.save.disabled=!(editable()&&pending());
    $.save.classList.toggle('primary',!$.save.disabled);
    $.undo.disabled=!M.undo.length;
    $.review.disabled=!w;
    $.restore.disabled=!editable();
    $.stage.disabled=!editable();
    $.stage.classList.toggle('hidden',M.tab!=='blacklist');
    $.status.textContent=M.status?.tone==='warn'?M.status.text:!w?'Bir Most Wanted kaydı aç.':M.readOnly?'Çevrimiçi kayıt salt okunur.':!ok?'Kayıtta checksum sorunu var. Kayıt sağlığı bölümünden kontrol et.':pending()?(M.status?.text||'Değişiklikler kaydedilmeyi bekliyor.'):M.status?.tone==='good'?M.status.text:'Kayıt hazır. Kaydetmeden önce oyunu kapat.';
    $.status.className='status'+(pending()?' warn':'');
    render();
}
function render(){const numbers=captureNumbers($.page),top=$.page.scrollTop,t=TABS.find(t=>t.id===M.tab);
    clear($.page,!M.working?emptyPage():h('div',{class:'mw-content'},t.title?h('div',{class:'page-title'},h('h1',{},t.title),
    h('p',{},t.text)):null,PAGES[M.tab]()));
    countNumbers(numbers,$.page);
    $.page.scrollTop=top;
    requestAnimationFrame(()=>{placeUnderline();
        const band=$.page.querySelector('.mw-rival');
        if(band)band.style.backgroundImage='url('+asphalt(band.clientWidth,band.clientHeight)+')';
        if(!editable())$.page.querySelectorAll('input,select').forEach(n=>n.disabled=true);});}
function emptyPage(){if(M.tab==='junkman')return h('div',{},h('div',{class:'page-title'},h('h1',{},'Junkman atölyesi'),
    h('p',{},'Ödül haklarını görmek ve eklemek için önce bir Most Wanted kaydı aç.')),row(button('Kaydını bul',
    openFinder,{primary:true}),button('Kayıt aç',chooseSave)));
    return h('div',{},h('div',{class:'page-title'},h('h1',{},'Kariyerin. Kontrol sende.'),
        h('p',{},'Bir kayıt seç; kariyerin burada özetlenir.')),
    h('div',{class:'hero mw-hero'},h('span',{class:'dossier'},'KARİYER DOSYASI'),h('div',{class:'name'},'KAYIT SEÇİLMEDİ'),
    help('Bir kayıt seç; kariyerin burada özetlenir.'),row(button('Kaydını bul',openFinder,{primary:true}),button('Kayıt aç',
    chooseSave))));}
function showIntegrity(){if(!M.working){message('Önce bir kayıt aç.');
        return;}panel({title:'Kayıt sağlığı / Checksums',content:checks()?.map((ok,i)=>row(tag(ok?'✓':'!',ok?'good':'warn'),
        h('strong',{},CHECKS[i]),help(ok?'Doğrulandı':'Uyuşmuyor'))),actions:[{text:'Kapat'},{text:'Sağlama kodlarını onar',
            primary:true,disabled:M.readOnly,onClick:()=>edit(refreshed,'Sağlama kodları onarıma hazır.')} ]});}
const PAGES={};
function meter(value,total,blue=false){return h('div',{class:'mw-meter'+(blue?' blue':'')},Array.from({length:Math.max(1,
        total)},(_,i)=>h('i',{class:i<value?'on':''})));}
function metric(label,value,total,blue=false,sub=null){return h('div',{class:'mw-metric'},h('div',{class:'tag'},label),h('strong',
    {},value+(total&&!blue?' / '+total:''),total&&!blue&&Number(value)>=total?h('span',{class:'mw-tick'},
        '✓'):null),meter(blue?Number(String(value).replace('x',
    '').replace(',','.')):Number(value),total||1,blue),sub?help(sub):null);}
PAGES.overview=()=>{
    const p=progress(),n=p.current||1, cs=cars(), gs=slots(),
        active=mw.activeGarageSlot(M.working,gs),at=gs.find(a=>M.working[a]===active),
    activeCar=cs.find(c=>c.slot===active),wins=(p.races||[]).filter(r=>r.rank===n&&!r.boss&&r.done).length,
    goals=(p.goals||[]).filter(r=>r.rank===n&&r.done).length;
    const money=numberField({value:mw.readBalance(M.working),max:4294967295,label:'Bakiye',onChange:v=>edit(d=>mw.editSave(d,
        v),'Bakiye değişikliği hazır.')}), alias=textField({value:mw.readAlias(M.working),
            label:'Profil adı',maxLength:mw.ALIAS_MAX_LENGTH,
        onInput:v=>{problem.textContent=mw.aliasProblem(v)||'';}}),problem=h('div',{class:'help warn'});
    const recent=h('div',{class:'help'},'Yedekler yükleniyor…');
    fileBackups().then(items=>{if(recent.isConnected)clear(recent,items.length?items.slice(0,
        3).map(b=>h('div',{},new Date(b.date).toLocaleString(locale()))):'Henüz yedek yok.');});
    const stats=[['BAKİYE','pol_money',formatNumber(mw.readBalance(M.working))+' $'],['TOPLAM ARANMA','bounty',formatNumber(gs.reduce((s,
    a)=>s+u32(M.working,a+16),0))],['KAÇIŞ','pursuit_duration',gs.reduce((s,a)=>s+u16(M.working,a+20),0)],['YAKALANMA','pol_jail',
    gs.reduce((s,a)=>s+u16(M.working,a+22),0)],['KARİYER ARAÇLARI','nav_career',gs.length+' / 25'],['PINK SLIP','pink_slip',
    cs.filter(c=>c.pinkSlip).length],['ARABALARIM','nav_garage',cs.filter(c=>c.slot===255).length]];
    return h('div',{},h('section',{class:'hero mw-hero'},
        h('img',{class:'mw-hero-portrait',src:portrait(n),
            alt:''}),h('b',{class:'mw-rank'},
    '#'+n),h('span',{class:'dossier'},'KARİYER DOSYASI'),h('div',{class:'name'},mw.readAlias(M.working)),h('div',{class:'mw-hero-sub'},
    p.endgame?'BLACKLIST TAMAMLANDI · #1 Razor yenildi':'BLACKLIST #'+n+' · '+RIVALS[n]),h('div',
    {class:'mw-measures'},metric('YARIŞ ZAFERİ',
    Math.min(wins,mw.REQUIRED_WINS[n]),mw.REQUIRED_WINS[n]),
        metric('POLİS HEDEFİ',Math.min(goals,mw.REQUIRED_GOALS[n]),
        mw.REQUIRED_GOALS[n]),
    h('div',{class:'mw-metric'},h('div',{class:'tag'},'BOUNTY · HEDEF '+(mw.REQUIRED_BOUNTY[n]/1e6).toLocaleString(locale())+' Mn'),
    h('strong',{},formatNumber(p.bounty),p.bounty>=mw.REQUIRED_BOUNTY[n]?h('span',{class:'mw-tick'},
    '✓'):null),meter(p.bounty>=mw.REQUIRED_BOUNTY[n]?1:0,
    1)),metric('HEAT · AKTİF ARAÇ',at?heatText(at):'x1,0',5,true,activeCar?.name||'—'))),
    h('div',{class:'mw-stats'},stats.map(([label,art,v])=>h('div',{class:'card mw-stat'},icon(art,34),h('div',{},h('div',{class:'tag'},
    label),h('strong',{},v))))),
    h('div',{class:'mw-two'},card('Profil ve bakiye',help('Oyunda görünen parayı ve profil adını düzenle.'),
    help('Mevcut profil adı: '+mw.readAlias(M.original)),
    money,row(...[500000,1000000,50000000,999000000].map(v=>action(formatNumber(v),()=>edit(d=>mw.editSave(d,
    v),'Bakiye değişikliği hazır.')))),
    row(alias,action('Uygula',()=>edit(d=>mw.setAlias(d,alias.input.value),'Profil adı değişikliği hazır.'))),problem),
    card('Bekleyen değişiklikler',pending()?reviewList(reviewLines()):help('Henüz hazırlanmış değişiklik yok.'))),
    h('div',{class:'mw-two mw-home-secondary'},at!=null?card('Aktif araç',h('strong',{class:'mw-active-car'},
    activeCar?.name||'Kariyer aracı'),
    help('Yuva '+(active+1)+' · Heat '+heatText(at)+' · Bounty '+formatNumber(u32(M.working,
    at+16))+' · Haciz '+M.working[at+3]+' / '+M.working[at+2]),
    button('Garajı aç',()=>select('garage'),{icon:'nav_garage'})):null,card('Son yedekler',recent,button('Yedek geçmişi…',
    backupHistory,{icon:'reset'}))));
};
function sectionTitle(text){return h('h2',{class:'mw-section-title'},text);}
PAGES.blacklist=()=>{
    const p=progress(),n=M.selectedRival||p.current||1,rs=(p.races||[]).filter(r=>r.rank===n),goals=(p.goals||[]).filter(r=>r.rank===n);
    const eventBoard=(events,race)=>{const selected=new Set(M.raceChoice);
        const rows=events.map(r=>{const can=race&&!r.done&&!r.boss&&!r.locked&&n===p.current&&!p.endgame&&editable();
            const check=checkBox(r.boss?'Rakip · '+r.name:r.name,{checked:selected.has(r.hash),
                onChange:v=>v?selected.add(r.hash):selected.delete(r.hash)});
            check.input.disabled=!can;
            return h('div',{class:'item'},check,button('Ayrıntı',()=>panel({title:r.name,
                    content:help((r.done?'Tamamlandı':r.locked?'Kilitli':'Tamamlanmadı')+' · '+(r.detail||'Ayrıntı bulunamadı.')),
                actions:[{text:'Kapat'}]})),help((r.done?'Tamamlandı':r.locked?'Kilitli':'Tamamlanmadı')+' · '+(r.detail||'')));});
        panel({title:'#'+n+' '+RIVALS[n]+' · '+(race?'Yarışlar':'Polis görevleri'),content:rows,
            actions:[{text:'Kapat',onClick:()=>{M.raceChoice=selected;
                    render();}}]});};
    const grouped=(events,race)=>events.filter((r,
        i)=>events.findIndex(x=>x.name===r.name&&x.icon===r.icon&&!!x.boss===!!r.boss)===i).map(r=>{const group=events.filter(x=>x.name===r.name&&x.icon===r.icon&&!!x.boss===!!r.boss),
        done=group.filter(x=>x.done).length;
        return h('button',{class:'mw-event',onclick:()=>eventBoard(events,race)},icon(r.boss?'rival_race':r.icon,56),h('b',{},
        r.boss?'Rakip':r.name),h('span',{class:done===group.length?'good':'muted'},done+' / '+group.length+' tamamlandı'));});
    return h('div',{class:'mw-blacklist'},help('Aşamayı hazırlamak için rakibi seç. Bölüm başı seçeneği o aşamaya geçer; rakip yarışına hazır seçeneği karşılaşma şartlarını hazırlar. Ardından yedekle ve kaydet.'),
    h('section',{class:'mw-rival card'},h('img',{class:'mw-signature',src:SHARED+'rival-signatures/rival_'+String(n).padStart(2,
        '0')+'_graf.png',alt:''}),h('img',{class:'mw-rival-portrait',src:portrait(n),alt:''}),p.defeated(n)?h('img',{class:'mw-defeated',
        src:SHARED+'rival-runtime/defeated_stamp.png',alt:'Yenildi'}):null,tag('Kayıttaki rakip · #'+p.current+' '+RIVALS[p.current],
    'mw-saved-rival'),h('div',{class:'tag mw-selected-label'},'SEÇİLİ RAKİP'),h('div',{class:'mw-rival-name'},'#'+String(n).padStart(2,
    '0')+' '+RIVALS[n]),help(REAL_NAMES[n]+' · '+BOSS[n-1].replaceAll('_',' ')),h('div',{class:'mw-rival-values'},[['Galibiyet',
    'race_events',rs.filter(r=>r.done).length+' / '+mw.REQUIRED_WINS[n]],['Polis görevi','pol_badge',
    goals.filter(r=>r.done).length+' / '+mw.REQUIRED_GOALS[n]], ['Aranma puanı','bounty',
    formatNumber(p.bounty)+' / '+formatNumber(mw.REQUIRED_BOUNTY[n])]].map(([t,i,v])=>h('div',
    {class:'card'},
    icon(i,28),h('div',{},help(t),h('strong',{},v)))))),
    h('div',{class:'card mw-timeline'},Array.from({length:15},(_,i)=>15-i).map(r=>h('button',
    {class:(p.defeated(r)?'done ':'')+(n===r?'selected':''),
        onclick:()=>{M.selectedRival=r;
            M.raceChoice.clear();
            render();}},h('i',{},p.defeated(r)?'✓':r),h('small',{},'#'+r),h('span',{},RIVALS[r])))),
    h('div',{class:'mw-blacklist-pair'},card(null,sectionTitle('YARIŞLAR'),h('div',{class:'mw-events'},rs.length?grouped(rs,
    true):help('Bu aşamada yarış bulunamadı veya etkinlikler okunamadı.')),
        M.raceChoice.size?action(M.raceChoice.size+' yarışı kazanılmış yap', ()=>{const hashes=[...M.raceChoice];
        edit(d=>{mw.completeRaces(d,hashes,M.schedule);
            return refreshed(d);},'Yarışlar tamamlanmaya hazır.');
        M.raceChoice.clear();},{primary:true}):null),card(null,sectionTitle('POLİS GÖREVLERİ'),h('div',{class:'mw-events'},
    goals.length?grouped(goals,false):help('Bu aşamada polis görevi bulunamadı veya etkinlikler okunamadı.')))),
    h('section',{class:'card mw-card mw-offers'},row(sectionTitle('ÖDÜL İŞARETLERİ'),
        help("6 karttan 2'sini seçersin · bonus kartlar önce")),
    h('div',{class:'mw-events'},n===1?help('Razor karşılaşmasında ödül işareti teklifi yok.'):mw.rewardOffers(n).map(id=>h('button',
    {class:'mw-event mw-offer',type:'button',onclick:()=>message((id===18?'Rakibin aracı: '+BOSS[n-1].replaceAll('_',
        ' '):id===19?'Ekstra para ödülü. Tutar oyun tarafından belirlenir.':MARKER_HELP[id<=17?id-1:id-3])+'\n\nRakip yenilince altı kart kapalı olarak dizilir, ikisini seçersin. Oyun hangi kartları seçtiğini kayıtta saklamaz.',
        markerName(id))},h('span',{class:'tag'},['BONUS','GÖRSEL','PARÇA','PERFORMANS'][mw.markerGroup(id)]),icon(REWARD_ICONS[id],
    48),h('b',{},markerName(id))))),action('Şablon dosyası seç…',openStageFile)));
};
function checkStageConflict(){const a=safe(()=>mw.readBlacklist(M.original,M.schedule).races,[]),b=safe(()=>mw.readBlacklist(M.working,
    M.schedule).races,[]);
    if(M.raceChoice.size||b.some(r=>r.done!==a.find(x=>x.hash===r.hash)?.done))throw new mw.SaveError('Bekleyen yarış değişikliklerini kaydet veya geri al; ardından aşamayı hazırla.');}
async function prepareStage(){try{checkStageConflict();}catch(e){message(friendlyError(e));
        return;}const n=M.selectedRival||rank();
    const variant=await panel({title:'#'+n+' '+RIVALS[n]+' · Aşamayı hazırla',text:'Hazırlanacak kariyer aşamasını seç.',
        actions:[{text:'Vazgeç'},{text:'Bölüm başı',value:'chapter_start'},{text:'Rakip yarışına hazır',value:'boss_ready',
            primary:true}]}).done;
    if(!variant)return;
    try{const name=mw.CareerStage.templateName(n,variant);
        const response=await fetch(SHARED+'career-stages/'+name+'.json');
        if(!response.ok)throw new mw.SaveError('Aşama şablonu açılamadı.');
        const stage=mw.CareerStage.read(await response.text(),n,variant);
        edit(d=>{return refreshed(stage.apply(d));},'Kariyer aşaması hazır.');}catch(e){message(friendlyError(e));}}
async function openStageFile(){checkStageConflict();
    const n=M.selectedRival||rank(),original=M.working;
    const variant=await panel({title:'#'+n+' '+RIVALS[n]+' · Şablon dosyası',text:'Dosyanın ait olduğu kariyer aşamasını seç.',
        actions:[{text:'Vazgeç'},{text:'Bölüm başı',value:'chapter_start'},{text:'Rakip yarışına hazır',value:'boss_ready',
            primary:true}]}).done;
    if(!variant)return;
    const [file]=await pickFiles({accept:'.json'});
    if(!file)return;
    if(file.size>100000)throw new mw.SaveError('Şablon dosyası çok büyük.');
    const stage=mw.CareerStage.read(await file.text(),n,variant);
    if(M.working!==original)throw new mw.SaveError('Kayıt bu arada değişti. Şablonu yeniden seç.');
    edit(d=>refreshed(stage.apply(d)),'Kariyer aşaması hazır.');}
PAGES.garage=()=>{
    const filter=choice(['Tüm araçlar','Kariyer','Arabalarım','Pink Slip'],{label:'Araç filtresi',onChange:i=>{M.garageFilter=i;
            draw();}});
    filter.value=M.garageFilter||0;
    const search=textField({value:M.garageSearch||'',placeholder:'Model ara...',label:'Model ara',onInput:v=>{M.garageSearch=v;
            draw();}}),grid=h('div',{class:'mw-garage-grid'});
    function draw(){const matches=cars().filter(c=>(!M.garageFilter||M.garageFilter===1&&c.slot!==255||M.garageFilter===2&&c.slot===255||M.garageFilter===3&&c.pinkSlip)&&c.name.toLocaleLowerCase('tr').includes((M.garageSearch||'').toLocaleLowerCase('tr')));
        clear(grid,matches.length?matches.map(c=>garageCard(c)):help('Bu filtreyle eşleşen araç bulunamadı.'));}draw();
    const policeChanges=[];
    const heatCounts=new Map();
    let strikes=0;
    for(const at of slots()){const old=safe(()=>mw.garageSlots(M.original).find(a=>M.original[a]===M.working[at]),null);
        if(old==null)continue;
        if(f32(M.original,old+12)!==f32(M.working,at+12)){const value=heatText(at);
            heatCounts.set(value,(heatCounts.get(value)||0)+1);}if(M.original[old+3]>0&&M.working[at+3]===0)strikes++;}for(const [value,
    count] of heatCounts)policeChanges.push(count+' araçta Heat '+value+' olacak');
    if(strikes)policeChanges.push(strikes+' araçta çizgiler silinecek');
    return h('div',{},policeChanges.length?help('Bekleyen polis ayarları: '+policeChanges.join(' · ')):null,
    h('div',{class:'mw-garage-actions'},
    action('Tüm Heat’leri sıfırla',()=>modify({resetHeat:true},'Tüm kariyer araçlarının Heat değeri sıfırlanmaya hazır.'),
    {icon:'heat'}),...Array.from({length:mw.maxHeat(rank())},(_,i)=>{
        // Short "x1" label inside the segmented control; the full name stays for tooltips and screen readers.
        const b=action('x'+(i+1),()=>modify({heatLevel:i+1},'Tüm kariyer araçları için Heat x'+(i+1)+' hazır.'),{icon:'heat'});
        b.title='Tümüne x'+(i+1); b.setAttribute('aria-label','Tümüne x'+(i+1)); return b;}),action('Tüm haciz çizgilerini sil',()=>{const count=slots().filter(at=>!M.working[at+4]&&M.working[at+3]>0).length;
        if(!count)throw new mw.SaveError('Silinecek haciz çizgisi bulunamadı.');
        modify({clearStrikes:true},count+' aracın haciz çizgileri temizlenmeye hazır.');},{icon:'pol_impound_release'})),
    h('div',{class:'mw-filters'},filter,search),grid);
};
const transferLabel = c => jobsFor(M.working).some(j => j.kind === 'transfer' && j.key === c.row) ? 'Taşımayı geri al' : c.slot === 255 ? 'Kariyere taşı' : 'Arabalarıma taşı';
function transferCarJob(c) {
    if (jobsFor(M.working).some(j => j.kind === 'transfer' && j.key === c.row)) return cancelJobs('transfer', c.row);
    prepareJob('transfer', c.row, c.name, d => mw.transferCar(d,c), 'Araç aktarımı hazır.');
}
function garageCard(c){
    const head=row(tag(c.slot===255?'Arabalarım':'Kariyer #'+(c.slot+1),c.slot===255?'':'accent'),h('div',{class:'grow'}),
    c.pinkSlip?tag('Pink Slip','warn'):null),go=()=>{M.tuneRow=c.row;
        select('workshop');},transfer=()=>transferCarJob(c);
    const diagnostic=at=>{const detail=help(at==null?'Kayıt satırı 0x'+c.row.toString(16).toUpperCase()+' · Parça bloğu '+(c.parts<0?'bağlı değil':'0x'+c.parts.toString(16).toUpperCase()):'Yuva '+(c.slot+1)+' · Ofset 0x'+at.toString(16).toUpperCase()+' · Heat ham '+f32(M.working,
        at+12).toFixed(3)+' · Haciz '+M.working[at+3]+' / '+M.working[at+2]+' · Hacizde '+(M.working[at+4]?'evet':'hayır')+' · Kaçış '+u16(M.working,
        at+20)+' · Yakalanma '+u16(M.working,at+22));
        detail.hidden=true;
        const toggle=button('Teşhis ▾',()=>{detail.hidden=!detail.hidden;
            setButtonText(toggle,detail.hidden?'Teşhis ▾':'Teşhis ▴');},{small:true});
        return h('div',{class:'garage-diagnostic'},toggle,detail);};
    if(c.slot===255)return card(null,head,h('h2',{},c.name),help('Performans kaydı bağlı.'),row(action('Performans',go),
    action(transferLabel(c),transfer),diagnostic(null)));
    const at=slots().find(a=>M.working[a]===c.slot);
    if(at==null)return card(c.name,help('Garaj kaydı doğrulanamadı.'));
    const original=safe(()=>mw.garageSlots(M.original).find(a=>M.original[a]===c.slot),null),
    saved=(offset,size)=>original==null?'—':formatNumber(size===2?u16(M.original,
    original+offset):u32(M.original,original+offset));
    const field=(label,value,offset,size,change,compact=false)=>h('div',{},h('div',{class:'tag'},label),numberField({value,
        max:size===2?65535:4294967295,compact,label,onChange:change}),help('kayıtta '+saved(offset,size)));
    return h('section',{class:'card mw-garage-card'},head,h('h2',{},c.name),row(icon('heat',18),h('span',{class:'tag'},'HEAT'),
    help('kayıtta '+(original==null?'—':'x'+Math.max(1,f32(M.original,original+12)).toLocaleString(locale(),
    {minimumFractionDigits:1}))+' · sınır x'+mw.maxHeat(rank()))),
    h('div',{class:'mw-heat',onkeydown:e=>{if(e.key!=='ArrowLeft'&&e.key!=='ArrowRight')return;
            e.preventDefault();
            const n=Math.max(1,Math.min(mw.maxHeat(rank()),Math.round(heatOf(at))+(e.key==='ArrowRight'?1:-1)));
            modify({garageSlot:c.slot,heatLevel:n},'Heat değişikliği hazır.');
            requestAnimationFrame(()=>{const cards=$.page.querySelectorAll('.mw-garage-card');
                for(const card of cards){if(card.querySelector('h2')?.textContent===c.name){card.querySelector('.mw-heat button.on')?.focus();
                        break;}}});}},[1,2,3,4,5].map(n=>{const b=action('x'+n,()=>modify({garageSlot:c.slot,
                                heatLevel:n},'Heat değişikliği hazır.'));
        b.classList.toggle('on',Math.round(heatOf(at))===n);
        b.disabled||=n>mw.maxHeat(rank());
        return b;})),
    h('div',{class:'mw-police-fields'},field('BOUNTY',u32(M.working,at+16),16,4,v=>modify({garageSlot:c.slot,bounty:v})),field('KAÇIŞ',
    u16(M.working,at+20),20,2,v=>edit(d=>mw.setPursuitCounts(d,c.slot,v,u16(d,at+22))),true),field('YAKALANMA',u16(M.working,
    at+22),22,2,v=>edit(d=>mw.setPursuitCounts(d,c.slot,u16(d,at+20),v)),true)),
    row(h('span',{class:'tag'},'HACİZ'),h('b',{},M.working[at+3]+' / '+M.working[at+2]),M.working[at+4]?tag('Hacizde','warn'):null,
    h('div',{class:'grow'}),(()=>{const prepared=jobsFor(M.working).some(j=>j.kind==='strikes'&&j.key===c.slot);
        const b=action(prepared?'Çizgi silmeyi geri al':'Çizgileri sil',()=>prepared?cancelJobs('strikes',c.slot):prepareJob('strikes',
        c.slot,c.name,d=>mw.editSave(d,mw.readBalance(d),{garageSlot:c.slot,clearStrikes:true}),'Haciz çizgileri silinmeye hazır.'),
        {small:true});
        b.disabled||=!prepared&&(!!M.working[at+4]||!M.working[at+3]);
        return b;})()),row(action('Performans',go),action(transferLabel(c),transfer),diagnostic(at)));
}
// ---- Workshop -------------------------------------------------------------------------------
const levelsOf=c=>PART_ICONS.map((_,i)=>c.parts<0?0:u32(M.working,c.parts+0x118+4*i));
function tuning(c,levels,mask){edit(d=>{mw.applyTuning(d,c.row,c.number,levels,mask);
        return refreshed(d);},'Performans değişikliği hazır.');}
function tuneDialog(c){if(c.parts<0||!c.limits){panel({title:'Parçaları düzenle · '+c.name,
            content:help('Bu aracın parça bağlantısı veya model sınırı doğrulanamadı.'),
            actions:[{text:'Kapat'}]});
        return;}const levels=levelsOf(c),mask=c.parts<0?0:M.working[c.parts+0x134],fields=mw.PART_NAMES.map((name,
            i)=>{const select=choice(Array.from({length:(c.limits?.[i]||0)+1}, (_,j)=>j===0?'Stok':'Seviye '+j),
                {label:name,onChange:v=>levels[i]=v});
        select.value=levels[i];
        const check=checkBox('Junkman',{checked:!!(mask&1<<i)});
        const update=()=>{check.input.disabled=!c.limits?.[i]||(i>=5&&levels[i]===0);
            if(check.input.disabled)check.input.checked=false;};
        select.addEventListener('change',()=>{levels[i]=Number(select.value);
            update();});
        update();
        return {node:row(icon(PART_ICONS[i],26),h('b',{class:'grow'},name),select,check),check};});
    panel({title:'Parçaları düzenle · '+c.name,content:fields.map(f=>f.node),actions:[{text:'Vazgeç'},{text:'Hazırla',
            primary:true,onClick:()=>tuning(c,levels,fields.reduce((m,f,i)=>m|(f.check.input.checked?1<<i:0),0))}]});}
function visualDialog(c){let donor=M.working, sources=[],selected=Array(10).fill(false);
    const list=choice([],{label:'Kaynak araç'}),body=h('div'),note=help('Aynı modeldeki bir araçtan görsel parçaları seç.');
    const draw=()=>{sources=mw.VisualParts.donors(M.working,c,donor);
        note.textContent=!sources.length?'Aynı modelde uygun kaynak araç bulunamadı.':!mw.VisualParts.paintCompatible(M.working,
        donor)?'Bu kaynakla boya kopyalanamaz; diğer parçaları seçebilirsin.':'Aynı modeldeki bir araçtan görsel parçaları seç.';
        list.fill(sources.length?sources:['Uyumlu araç bulunamadı']);
        clear(body,note,list,mw.VisualParts.NAMES.map((name,i)=>checkBox(name,{onChange:v=>selected[i]=v})));};
    draw();
    panel({title:'Görsel parçalar · '+c.name,content:[row(button('Aynı kayıttan',()=>{donor=M.working;
            draw();}),button('Başka kayıttan…',async()=>{const [f]=await pickFiles();
            if(f){try{const bytes=await readFile(f);
                    if(bytes.length!==mw.SIZE||!mw.recognizesHeader(u32(bytes,
                        0))||u32(bytes,4)!==mw.SIZE||!mw.inspectIntegrity(bytes).every(Boolean))throw new mw.SaveError('Kaynak dosya geçerli ve sağlıklı bir Most Wanted kaydı değil.');
                    donor=bytes;
                    draw();}catch(e){message(friendlyError(e));}}})),
                        body],actions:[{text:'Vazgeç'},
                        ...(jobsFor(M.working).some(j=>j.kind==='visual'&&j.key===c.row)?[{text:'Hazırlığı geri al',
            onClick:()=>{try{cancelJobs('visual',c.row);}catch(e){message(friendlyError(e));
                    return false;}}}]:[]),{text:'Hazırla',
                            primary:true,onClick:()=>{try{if(!selected.some(Boolean))throw new mw.SaveError('Önce en az bir parça seç.');
                    const prepared=mw.VisualParts.prepare(M.working,c,donor,sources[Number(list.value)],selected);
                    if(!prepared.changedParts.length)throw new mw.SaveError('Seçilen parçalar zaten aynı.');
                    prepareJob('visual',c.row,c.name,d=>prepared.apply(d),'Görsel parçalar hazır.');}catch(e){message(friendlyError(e));
                    return false;}}}]});}
PAGES.workshop=()=>{
    const cs=cars(),active=mw.activeGarageSlot(M.working,slots()),c=cs.find(c=>c.row===M.tuneRow)||cs.find(c=>c.slot===active)||cs[0];
    if(!c)return card('Mevcut aracım',help('Garajda araç yok.'));
    const pick=choice(cs,{label:'Mevcut aracım',onChange:i=>{M.tuneRow=cs[i].row;
            render();}});
    pick.value=cs.indexOf(c);
    const levels=levelsOf(c),mask=c.parts<0?0:M.working[c.parts+0x134];
    const left=card('01 / Mevcut aracım',help('ÖDÜL HAKKI MI, TAKILI PARÇA MI? Junkman bölümünde dükkânda kullanacağın hakları eklersin. Burada seçili araca takılı parçaları düzenlersin.'),
    pick,help(c.parts<0||!c.limits?'Bu aracın parça bağlantısı veya model sınırı doğrulanamadı.':c.name+' · Parçaları veya hazır performans ayarlarını seçebilirsin.'),
    h('div',{class:'mw-four'},(()=>{const b=action('Parçaları düzenle…',()=>tuneDialog(c));
        b.disabled||=c.parts<0||!c.limits;
        return b;})(),action('Görsel parçalar…',()=>visualDialog(c)),action(transferLabel(c),()=>transferCarJob(c)),
        action('Dışa aktar…', ()=>download(mw.CarBuild.export(M.working,c),c.name+'.json',
        'application/json'))), (preferences().partDiagnostics ?? true) && c.parts>=0?h('details',
        {},h('summary',{},'Parça bloğu teşhisi'),h('code',
    {style:{wordBreak:'break-all'}},Array.from(M.working.subarray(c.parts,c.parts+0x138),v=>v.toString(16).padStart(2,
    '0').toUpperCase()).join(' '))):c.parts<0?help('Parça bloğu bulunamadı.'):null,
    h('div',{class:'mw-parts'},mw.PART_NAMES.map((name,i)=>h('div',{class:'mw-part'},icon(PART_ICONS[i],
    26),h('b',{},name),help(levels[i]+' / '+(c.limits?.[i]??'—')),
    h('div',{class:'mw-bar'},h('i',{style:{width:(100*levels[i]/(c.limits?.[i]||1))+'%'}}))))),
    h('div',{class:'mw-four'},action('En üst performans',()=>tuning(c,c.limits,mask)),action('Stok',()=>tuning(c,Array(7).fill(0),
    0)),action('Junkman tak',()=>{const next=levels.map((v,i)=>i>=5&&c.limits[i]>0?Math.max(1,v):v);
        tuning(c,next,next.reduce((m,v,i)=>m|(c.limits[i]>0&&(i<5||v>0)?1<<i:0),0));}),action('Junkman kaldır',()=>tuning(c,
    levels,0))));
    const grid=h('div',{class:'mw-gallery-grid'}),selection=M.gallerySelection??=new Set(),filters=h('div',{class:'mw-gallery-filters'}),
    galleryStatus=help(''),capacity=galleryCapacity(!M.galleryMyCars);
    let prepareButton;
    const draw=()=>{const all=[...BOSS.map((name,i)=>({key:'boss'+i,name:name.replaceAll('_',
            ' '),label:'BLACKLIST #'+(i+1)+' · '+RIVALS[i+1],
            boss:i})),...M.templates.map(file=>({key:file,name:file.replace('car_build_snapshot_','').replace('.json','').replaceAll('_',
            ' '),label:'BONUS',file}))];
        clear(grid,all.filter(x=>(!M.galleryFilter||M.galleryFilter===1&&x.boss!=null||M.galleryFilter===2&&x.file)&&(x.name+' '+x.label).toLocaleLowerCase('tr').includes((M.gallerySearch||'').toLocaleLowerCase('tr'))).map(x=>h('button',
        {class:'mw-gallery-item'+(selection.has(x.key)?' picked':''),disabled:!selection.has(x.key)&&selection.size>=capacity,
            title:selection.size>=capacity?'Bu hedefte uygun boş yer yok.':'',
                onclick:()=>{selection.has(x.key)?selection.delete(x.key):selection.add(x.key);
                draw();}},h('div',{class:'tag accent'},
                    x.label),h('strong',{},x.name),
                    h('i',{class:'mw-radio'},selection.has(x.key)?'✓':''))));
        if(!grid.children.length)grid.append(help('Bu filtreyle eşleşen araç bulunamadı.'));
        galleryStatus.textContent=selection.size+' araç seçildi · '+(M.galleryMyCars?'Arabalarım':'Kariyer')+' için '+capacity+' uygun boş yer'+(selection.size>=capacity?' · Daha fazla araç seçmek için boş yer gerekli.':'');
        if(prepareButton)prepareButton.disabled=!editable()||!selection.size||selection.size>capacity;};
    ['Tümü','Blacklist','Bonus'].forEach((t,i)=>filters.append(button(t,()=>{M.galleryFilter=i;
        render();},{primary:(M.galleryFilter||0)===i})));
    filters.append(h('div',{class:'grow'}),button('Kariyer',()=>{M.galleryMyCars=false;
        selection.clear();
        render();},{primary:!M.galleryMyCars}),button('Arabalarım',()=>{M.galleryMyCars=true;
        selection.clear();
        render();},{primary:!!M.galleryMyCars}));
    draw();
    prepareButton=action('Seçilenleri hazırla',()=>loadGallery(selection),{primary:true});
    prepareButton.disabled=!editable()||!selection.size||selection.size>capacity;
    const prepared=jobsFor(M.working).filter(j=>j.kind==='build');
    const preparedList=h('div',{class:'mw-prepared'},h('h3',{},'Hazırlanan araçlar'),prepared.length?prepared.map(j=>row(h('span',
    {class:'grow'},j.name+' · '+j.target),action('×',()=>cancelJobs('build',j.key),{small:true,
        title:'Bu aracı çıkar'}))):help('Henüz araç hazırlamadın.'));
    const right=card('02 / Araç galerisi',preparedList,filters,textField({value:M.gallerySearch||'',
        placeholder:'Araç ara... (model veya rakip adı)',
        label:'Araç ara',onInput:v=>{M.gallerySearch=v;
            draw();}}),galleryStatus,grid,row(prepareButton,
                action('JSON dosyası ekle…',async()=>{const files=await pickFiles({accept:'.json',
            multiple:true});
        const builds=[];
        for(const f of files){if(f.size>64000)throw new mw.SaveError(f.name+': Araç şablonu 64.000 bayt sınırını aşıyor.');
            try{builds.push(mw.CarBuild.read(await f.text(),
                    !M.galleryMyCars));}catch(e){throw new mw.SaveError(f.name+': '+friendlyError(e));}}if(builds.length)prepareBuilds(builds);})));
    return h('div',{class:'mw-two mw-workshop'},left,right);
};
async function loadGallery(selection){const original=M.working,career=!M.galleryMyCars;
    try{if(selection.size>galleryCapacity(career))throw new mw.SaveError('Seçilen araçlar için yeterli uygun boş yer yok.');
        const builds=[];
        for(const key of selection){let url,expected;
            if(key.startsWith('boss')){const i=Number(key.slice(4));
                url='https://raw.githubusercontent.com/sprintstate/nfs-mw-save-editor/'+TEMPLATE_COMMIT+'/nfs_mw_save_editor/assets/unique_cars/blacklist/boss_car_snapshot_'+BOSS[i]+'.json';
                expected=BOSS_HASHES[i];}else url=SHARED+'bonus-art/'+key;
            const response=await fetch(url);
            if(!response.ok)throw new mw.SaveError('Araç şablonu indirilemedi. JSON dosyasını elle seçebilirsin.');
            const bytes=await response.arrayBuffer();
            if(expected){const actual=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),v=>v.toString(16).padStart(2,
                '0')).join('');
                if(actual!==expected)throw new mw.SaveError('Araç şablonunun SHA-256 doğrulaması başarısız.');}builds.push(mw.CarBuild.read(new TextDecoder().decode(bytes),
            career));}if(M.working!==original)throw new mw.SaveError('Kayıt bu arada değişti. Araçları yeniden seçip tekrar hazırla.');
        if(builds.length)prepareBuilds(builds);
        if(builds.length && M.working!==original){selection.clear();
            render();}}catch(e){message(friendlyError(e));}}
// ---- Junkman --------------------------------------------------------------------------------
function addedMarkerSlots(id=null){return mw.freeMarkers(M.original).filter(at=>M.working[at+8]===1&&(id==null||M.working[at]===id));}
function removeMarkers(id=null,all=false){edit(d=>{const ats=addedMarkerSlots(id);
        for(const at of all?ats:ats.slice(-1))d.fill(0,at,at+12);
        return refreshed(d);},'Eklenen ödül hakları güncellendi.');}
PAGES.junkman=()=>{
    const selectedInfo=help('Bir ödül kartına tıklayarak bilgisini seç.');
    const grid=h('div',{class:'mw-junk-grid'}),filter=M.markerFilter??1,free=mw.freeMarkers(M.working).length;
    const amount=numberField({value:M.markerAmount||1,min:1,max:9,label:'Eklenecek adet',onChange:v=>{M.markerAmount=v;
            render();}});
    const draw=()=>{clear(grid,MARKERS.map((name,i)=>({name,i,id:markerId(i)})).filter(({name,
            i,id})=>(!filter||filter===(i<7?1:i<12?2:i<16?3:4))&&name.toLocaleLowerCase('tr').includes((M.markerSearch||'').toLocaleLowerCase('tr'))&&(!M.onlyAdded||addedMarkerSlots(id).length)).map(({name,
            i,id})=>{const count=addedMarkerSlots(id).length,minus=action('−',()=>removeMarkers(id),{small:true});
            minus.disabled||=!count;
            return h('section',{class:'card mw-reward',onclick:e=>{if(e.target.closest('button'))return;
                    selectedInfo.textContent=name+' · '+MARKER_HELP[i];}},
                        row(icon(REWARD_ICONS[id],
                        42),h('h2',{},name)),help(MARKER_HELP[i]),
            h('div',{class:'mw-reward-count'},h('div',{class:'muted'},'ŞİMDİ  '+mw.markerCount(M.original,id)+' hak'),h('div',
            {class:'accent'},'KAYDEDİNCE  '+mw.markerCount(M.working,id)+' hak')),row(minus,h('b',
            {},'+'+count),(()=>{const b=action('+', ()=>modify({markerType:id,markerCount:M.markerAmount||1},
                name+' hakkı eklenmeye hazır.'),{small:true});
                b.disabled||=free<(M.markerAmount||1);
                return b;})(),h('div',{class:'grow'}),
                    button('?',()=>message(MARKER_HELP[i]+'\n\n'+(i<7?'Oyunda performans dükkânının Backroom bölümünde uyumlu araca uygula.':i<16?'Oyunda ilgili parça veya görünüm dükkânında kullan.':'Oyunda ilgili polis durumunda kullan.'),
            name),{small:true})));}));
        if(!grid.children.length)grid.append(help('Bu filtreyle eşleşen ödül bulunamadı.'));};
    draw();
    const filters=row(...['Tümü','Performans','Gövde','Görünüm','Polis'].map((t,i)=>button(t,()=>{M.markerFilter=i;
        render();},{primary:filter===i,icon:['cat_bonus_markers','cat_performance','cat_parts','cat_visual','cat_police'][i]}))),
    added=addedMarkerSlots().length;
    return h('div',{class:'mw-junk-layout'},h('div',{},filters,row(textField({value:M.markerSearch||'',placeholder:'Ödül ara...',
        label:'Ödül ara',onInput:v=>{M.markerSearch=v;
            draw();}}),checkBox('Eklediklerim',{checked:M.onlyAdded,onChange:v=>{M.onlyAdded=v;
            draw();}})),grid),h('aside',{class:'card mw-inventory'},h('h3',{class:'accent'},'ENVANTER'),selectedInfo,h('b',{},
    'BOŞ YUVA   '+free+' / 63'),h('div',{class:'mw-bar'},h('i',{style:{width:100*(63-free)/63+'%'}})),h('b',{class:'help accent'},
    added?added+' hak eklenecek':'Henüz ekleme hazırlamadın.'),
        amount,(()=>{const b=action('7 performans türüne ekle',()=>modify({junkmanPerType:M.markerAmount||1},
        '7 performans hakkı eklenmeye hazır.'),{icon:'cat_performance'});
        b.disabled||=free<7*(M.markerAmount||1);
        return b;})(),action('Bu eklemeleri sıfırla',()=>removeMarkers(null,true),{icon:'reset'}),
        help('+1 bir kullanım hakkı ekler. Kaydetmeden önce sayıları kontrol et.'),
    button('Nasıl kullanılır?',()=>message('Önce ödül hakkını seçip ekle ve kaydı kaydet. Oyunu açıp profilini yükle. Performans haklarını uyumlu araçla performans dükkânındaki Backroom bölümünde kullan; diğer hakları ilgili dükkânda veya polis durumunda kullan. Hak eklemek parçayı otomatik takmaz.'))));
};
// ---- Backups --------------------------------------------------------------------------------
async function fileBackups(){return (await backups.list('mw')).filter(b=>b.name===M.name);}
async function restoreBackup(b){if(!M.working||M.readOnly)throw new mw.SaveError('Geri yüklemek için düzenlenebilir bir kayıt aç.');
    if(!await ask(M.name+' seçilen yedekten geri yüklensin mi?','Yedeği geri yükle'))return;
    await backups.add({game:'mw',name:M.name,bytes:M.working.slice()});
    edit(()=>new Uint8Array(b.bytes).slice(),'Yedekten dönüş hazır. Kaydetmeden önce gözden geçir.');}
async function restoreLatest(){const [b]=await fileBackups();
    if(!b)return message('Bu kayıt için henüz yedek yok.');
    await restoreBackup(b);}
async function backupHistory(){const list=await fileBackups();
    panel({title:'Yedek geçmişi',content:list.length?h('div',{class:'list'},list.map(b=>h('div',{class:'item',tabIndex:0,
            onkeydown:e=>{if(e.key==='Enter'&&e.target===e.currentTarget){e.preventDefault();
                    restoreBackup(b).catch(err=>message(friendlyError(err)));}},
                        ondblclick:e=>{if(!e.target.closest('button'))restoreBackup(b).catch(err=>message(friendlyError(err)));}},
        h('span',{class:'grow'},new Date(b.date).toLocaleString(locale())),button('Geri yükle',()=>restoreBackup(b)),
            button('İndir', ()=>download(b.bytes,M.name+'.bak'))))):help('Bu kayıt için henüz yedek yok.')});}
async function importBackup(sameProfile){const [f]=await pickFiles();
    if(!f)return;
    try{const bytes=await readFile(f);
        if(bytes.length!==mw.SIZE||!mw.recognizesHeader(u32(bytes,
            0))||u32(bytes,4)!==mw.SIZE)throw new mw.SaveError('Most Wanted kayıt dosyası doğrulanamadı.');
        if((mw.readAlias(bytes)!==mw.readAlias(M.working)||u32(bytes,
            0)!==u32(M.working,0)))throw new mw.SaveError('Profil adı veya kayıt başlığı eşleşmiyor.');
        if(!mw.inspectIntegrity(bytes).every(Boolean))throw new mw.SaveError('Yedeğin sağlama kodları doğrulanamadı.');
        await restoreBackup({bytes});}catch(e){message(friendlyError(e));}}
PAGES.files=()=>{
    const list=h('div',{class:'list mw-backup-list'},help('Yedekler yükleniyor…'));
    fileBackups().then(items=>{if(!list.isConnected)return;
        clear(list,items.length?items.map(b=>h('button',{class:'item',ondblclick:()=>restoreBackup(b),
            title:'Geri yüklemek için çift tıkla'},
        new Date(b.date).toLocaleString(locale()))):h('div',{class:'empty'},'Henüz yedek yok.'));});
    const group=(title,note,buttons)=>card(title,note?help(note):null,h('div',{class:'mw-three'},buttons));
    return h('div',{class:'mw-files-layout'},help('Yedeğini nasıl kullanırsın? Şimdi yedek al ile kaydı sakla. Yedek geçmişinden bir tarih seç veya son yedeğe dön. Geri yükledikten sonra oyunda profili yeniden aç.'),
    h('div',{class:'mw-file-groups'},group('Yedekle',null,[action('Şimdi yedek al',async()=>{await backups.add({game:'mw',name:M.name,
            bytes:M.working.slice()});
        toast('Yedek alındı.');
        render();},{primary:true}),action('Kopyayı dışa aktar…',()=>download(M.working,M.name)),button('Kaydını bul…',
    openFinder)]),group('Geri yükle','Geri yüklemeden önce mevcut kayıt otomatik yedeklenir.',[action('Yedek geçmişi…',
    backupHistory),button('Harici yedekten kurtar…',()=>importBackup(false),{disabled:!M.working||M.readOnly}),
    action('Aynı profile içe aktar…', ()=>importBackup(true))]),group('Dosya ve denetim',
    null,[button('Kayıt dosyası aç…',chooseSave),button('Kayıt klasörü seç…',
    openFinder),button('Kayıt sağlığı / Checksums',showIntegrity)])),card('Son yedekler',help('Geri yüklemek için çift tıkla.'),
    list,help('Oyunu açıp profili yeniden yükle. Checksum onarımı yeni bir kopya oluşturur; bozulmuş kariyer verisinin kurtarılması anlamına gelmez.')));
};
async function localFixture(){const q=new URLSearchParams(location.search);
    if(location.hostname!=='localhost'||!q.has('fixture'))return;
    const name=q.get('fixture');
    if(!/^MW[1-7]$/.test(name))return;
    const r=await fetch(new URL('../../reference/mw/'+name,import.meta.url));
    if(!r.ok)throw new mw.SaveError('Test kaydı bulunamadı.');
    await openBytes(new Uint8Array(await r.arrayBuffer()),name);
    if(q.has('tab'))select(q.get('tab'));}
let reloadAllowed = false;
async function boot(){await Promise.race([initI18n(), new Promise(resolve => setTimeout(resolve, 1000))]);
    document.documentElement.classList.remove('i18n-loading');
    const initialTab=new URLSearchParams(location.search).get('tab');
    if(location.hostname==='localhost'&&TABS.some(t=>t.id===initialTab))M.tab=initialTab;
    await restoreAccent();
    buildFrame();
    showIntro();
    refresh();
    askLanguageOnce();
    restoreDirectory();
    setInterval(checkDisk,3000);
    window.pursuitLab={hasPending:pending,allowReload:()=>{reloadAllowed=true;},state:M,open:async(file,
        handle)=>openBytes(await readFile(file),
        file.name,{handle}),select,scanFileList,scanDirectory};
    document.addEventListener('keydown',e=>{if(!(e.ctrlKey||e.metaKey))return;
        const key=e.key.toLowerCase();
        if(['s','o','z','y','1','2','3','4','5','6'].includes(key))e.preventDefault();
        if(key==='f'){const input=$.page.querySelector('input[placeholder*="ara" i], input[aria-label*="ara" i]');
            if(input){e.preventDefault();
                input.focus();}}else if(key==='s')save();
        else if(key==='o')chooseSave();
        else if(key==='z')e.shiftKey?redo():undo();
        else if(key==='y')redo();
        else if(/^[1-6]$/.test(key))select(TABS[Number(key)-1].id);});
    const toLibrary=watchLibraryLinks('mw',rememberSession);
    window.addEventListener('beforeunload',e=>{if(pending()&&!reloadAllowed&&!toLibrary()){e.preventDefault();
            e.returnValue='';}});
    document.addEventListener('dragover',e=>e.preventDefault());
    document.addEventListener('drop',async e=>{e.preventDefault();
        const f=e.dataTransfer.files[0];
        if(f)try{await openBytes(await readFile(f),f.name);}catch(err){message(friendlyError(err));}});
    try{const r=await fetch(SHARED+'career-races.tsv');
        if(r.ok)M.schedule=mw.parseRaceSchedule(await r.text());
        const t=await fetch(DATA+'mw-templates.json');
        if(t.ok)M.templates=await t.json();
        await localFixture();
        const selected=await takeLibraryFiles();
        if(selected.length)await openBytes(await readFile(selected[0].file),selected[0].file.name,{handle:selected[0].handle});
        if(!M.working)await resumeSession();
        refresh();}catch(e){message(friendlyError(e));}}
const TEMPLATE_COMMIT = '39f5829e950de1f42d60f91c6c647092b71da03a';
const BOSS_HASHES = ["3f5c5c68059d182b1f04c8cae733718af664ff566294ea7842a2fcfd88ea5769",
    "f51d138fb21048ecf60113e99cad9902f2b08c5ffc921bc49d491ffbd1980a5a",
"54faea1b5ea5f4d400fe15d427f4b7bd5393915e17f0f40b633a56d1f6f51dbd","66cf911a25fde4c3efe9181ada9674f25e341ec7607472c9f631d233c1c49dcd",
"4190b8a6fb104ae1cbaca3b05e0f526f0ed03d50f65ca1b876f731d2270ab3dd","bfa5c7b85047f8c85646f64d5d335a991e24347527ab0f7e92e401e064dc9db4",
"76a3dce5aee86459347db589bd894e72f4e6c6c443b928371ba6621ec428ddde","312064523a4156e921ba677a6f7862f253ac40d5e355469ba3a14baeced3e9f6",
"257c1f6e8bedbe8a5a0999866241e73c1fde5db8456b07554c7e8d2dab8bebb4","72688992c5dceac9be7f9dcd2e050b8f64acfad85d1b58c0706c0f9efed648e6",
"10a02ca4f862631008750b16dcc26fe584473e62dc2b582b15b026c7b68e5777","f146153f8c93ade80bb6ff1832953121b04368caed2ed451a0cfc48b32542ff3",
"eebdad33dde79eeac26d41629efe50cf4a7f221bb8d2aabf2878af93ee6d44e0","beca5c77da680ac9dcb12031cc28de6f7e5a5426812d061d3a0209343dfcc3d4",
"b9d87d9b64574a78f20f0896535f230fd361798f75db95e0aced028fdb952ecb"];
boot();
// Deterministic asphalt texture used by the desktop rival band, generated locally.
var asphaltCache=new Map();
function asphalt(width,height){const key=width+':'+height;
    if(asphaltCache.has(key))return asphaltCache.get(key);
    const canvas=document.createElement('canvas');
    canvas.width=width;
    canvas.height=height;
    const ctx=canvas.getContext('2d'),pixels=ctx.createImageData(width,height);
    let seed=2005;
    const random=max=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;
        return seed%max;};
    for(let y=0;y<height;y++)for(let x=0;x<width;x++){const grit=random(100);
        let shade=18+Math.floor(grit/7)+(grit>94?10+random(20):0);
        const stripe=x-(width*.73+(height-y)*.65);
        if((stripe>0&&stripe<26||stripe>48&&stripe<74)&&grit>31)shade+=10+Math.floor(grit/4);
        const at=(y*width+x)*4;
        pixels.data[at]=pixels.data[at+1]=pixels.data[at+2]=shade;
        pixels.data[at+3]=255;}ctx.putImageData(pixels,0,0);
    for(let crack=0;crack<13;crack++){let x=width/3+random(Math.floor(width*2/3)),y=random(height+20)-20;
        for(let step=0;step<16;step++){const nx=x+random(33)-19,ny=y+random(13)+4;
            ctx.strokeStyle='rgba(6,6,7,.85)';
            ctx.lineWidth=2;
            ctx.beginPath();
            ctx.moveTo(x,y);
            ctx.lineTo(nx,ny);
            ctx.stroke();
            ctx.strokeStyle='rgba(100,100,105,.3)';
            ctx.lineWidth=1;
            ctx.beginPath();
            ctx.moveTo(x+1,y);
            ctx.lineTo(nx+1,ny);
            ctx.stroke();
            x=nx;
            y=ny;}}const fade=ctx.createLinearGradient(0,0,width,0);
    fade.addColorStop(0,'rgba(13,14,17,.95)');
    fade.addColorStop(1,'rgba(13,14,17,.06)');
    ctx.fillStyle=fade;
    ctx.fillRect(0,0,width,height);
    const url=canvas.toDataURL();
    asphaltCache.set(key,url);
    return url;}
