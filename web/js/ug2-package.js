// Underground 2 save packages and Pursuit Lab preset files, for the browser.
// Port of SavePackage.cs (raw career save, career + GARAGE.DAT pair, nfsu2-web ZIP),
// TuningPreset.cs and AppearancePreset.cs file formats.
//
// ZIP: read with the browser's own decompressor, written with its compressor. The bytes of
// a written ZIP differ from .NET's (different deflate encoder), but names, contents, dates and
// attributes match exactly; that is what the tests compare.
import { UndergroundSave, SaveError, GARAGE_SIZE } from "./ug2-save.js";

const LIMIT = 64 * 1024 * 1024;
const fail = message => { throw new SaveError(message); };
const u16 = (d, at) => d[at] | d[at + 1] << 8;
const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;
const w16 = (d, at, v) => { d[at] = v & 255; d[at + 1] = v >>> 8 & 255; };
const w32 = (d, at, v) => { v >>>= 0; d[at] = v & 255; d[at + 1] = v >>> 8 & 255; d[at + 2] = v >>> 16 & 255; d[at + 3] = v >>> 24 & 255; };

// --- CRC-32 (ZIP, reflected 0xEDB88320) ----------------------------------------------
const CRC_TABLE = (() => {
    const table = new Uint32Array(256);
    for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; table[n] = c >>> 0; }
    return table;
})();
export function crc32(bytes) {
    let c = 0xffffffff;
    for (let i = 0; i < bytes.length; i++) c = CRC_TABLE[(c ^ bytes[i]) & 255] ^ (c >>> 8);
    return (c ^ 0xffffffff) >>> 0;
}

async function pipe(bytes, stream) {
    const out = new Response(new Blob([bytes]).stream().pipeThrough(stream));
    return new Uint8Array(await out.arrayBuffer());
}
const inflate = bytes => pipe(bytes, new DecompressionStream("deflate-raw"));
const deflate = bytes => pipe(bytes, new CompressionStream("deflate-raw"));

// DOS date/time <-> local Date (2-second resolution), as ZipArchive does.
export function dosToDate(date, time) {
    return new Date(1980 + (date >> 9), ((date >> 5) & 15) - 1, date & 31, time >> 11, (time >> 5) & 63, (time & 31) * 2);
}
export function dateToDos(value) {
    let d = value;
    if (d.getFullYear() < 1980) d = new Date(1980, 0, 1, 0, 0, 0);
    if (d.getFullYear() > 2107) d = new Date(2107, 11, 31, 23, 59, 58);
    return { date: (d.getFullYear() - 1980) << 9 | (d.getMonth() + 1) << 5 | d.getDate(),
        time: d.getHours() << 11 | d.getMinutes() << 5 | (d.getSeconds() >> 1) };
}

// ZIP names without the UTF-8 flag are in the old DOS code page 437, which browsers'
// TextDecoder does not offer.
const CP437_HIGH = "ÇüéâäàåçêëèïîìÄÅÉæÆôöòûùÿÖÜ¢£¥₧ƒáíóúñÑªº¿⌐¬½¼¡«»░▒▓│┤╡╢╖╕╣║╗╝╜╛┐└┴┬├─┼╞╟╚╔╩╦╠═╬╧╨╤╥╙╘╒╓╫╪┘┌█▄▌▐▀αßΓπΣσµτΦΘΩδ∞φε∩≡±≥≤⌠⌡÷≈°∙·√ⁿ²■\u00a0";
function decodeCp437(bytes) {
    let out = "";
    for (const b of bytes) out += b < 0x80 ? String.fromCharCode(b) : CP437_HIGH[b - 0x80];
    return out;
}

// Entries: { name, data, date, time, attributes } (date/time are the raw DOS fields).
export async function readZip(bytes) {
    let end = -1;
    for (let at = bytes.length - 22; at >= Math.max(0, bytes.length - 22 - 0xffff); at--)
        if (u32(bytes, at) === 0x06054b50) { end = at; break; }
    if (end < 0) fail("ZIP arşivi okunamadı.");
    const count = u16(bytes, end + 10), size = u32(bytes, end + 12);
    let at = u32(bytes, end + 16);
    if (at + size > end) fail("ZIP arşivi okunamadı.");
    const entries = [], names = new Set();
    let total = 0;
    const utf8 = new TextDecoder("utf-8"), dos = { decode: decodeCp437 };
    for (let i = 0; i < count; i++) {
        if (u32(bytes, at) !== 0x02014b50) fail("ZIP arşivi okunamadı.");
        const flags = u16(bytes, at + 8), method = u16(bytes, at + 10), time = u16(bytes, at + 12), date = u16(bytes, at + 14);
        const crc = u32(bytes, at + 16), packed = u32(bytes, at + 20), length = u32(bytes, at + 24);
        const nameLength = u16(bytes, at + 28), extra = u16(bytes, at + 30), comment = u16(bytes, at + 32);
        const attributes = u32(bytes, at + 38) | 0, local = u32(bytes, at + 42);
        const raw = bytes.subarray(at + 46, at + 46 + nameLength);
        const name = (flags & 0x800 ? utf8 : dos).decode(raw);
        at += 46 + nameLength + extra + comment;
        total += length;
        const key = name.toLowerCase();
        if (entries.length >= 2048 || length > LIMIT || total > LIMIT || names.has(key))
            fail("ZIP sınırı aşıldı veya arşivde çakışan dosya adları var.");
        names.add(key);
        if (u32(bytes, local) !== 0x04034b50) fail("ZIP girdisi eksik.");
        const start = local + 30 + u16(bytes, local + 26) + u16(bytes, local + 28);
        const stored = bytes.subarray(start, start + packed);
        if (stored.length !== packed) fail("ZIP girdisi eksik.");
        let data;
        if (method === 0) data = stored.slice();
        else if (method === 8) data = await inflate(stored);
        else fail("ZIP girdisi desteklenmeyen sıkıştırma kullanıyor.");
        if (data.length < length) fail("ZIP girdisi eksik.");
        if (data.length > length) fail("ZIP girdisi beklenen boyutu aşıyor.");
        if (crc32(data) !== crc) fail("ZIP girdisinin bütünlük kontrolü başarısız.");
        entries.push({ name, data, date, time, attributes });
    }
    return entries;
}

export async function writeZip(entries) {
    const encoder = new TextEncoder();
    const parts = [], central = [];
    let offset = 0;
    for (const entry of entries) {
        const name = encoder.encode(entry.name);
        const ascii = /^[\x20-\x7e]*$/.test(entry.name);
        const packed = await deflate(entry.data);
        const crc = crc32(entry.data);
        const local = new Uint8Array(30 + name.length);
        w32(local, 0, 0x04034b50); w16(local, 4, 20); w16(local, 6, ascii ? 0 : 0x800); w16(local, 8, 8);
        w16(local, 10, entry.time); w16(local, 12, entry.date); w32(local, 14, crc);
        w32(local, 18, packed.length); w32(local, 22, entry.data.length); w16(local, 26, name.length);
        local.set(name, 30);
        const head = new Uint8Array(46 + name.length);
        w32(head, 0, 0x02014b50); w16(head, 4, 20); w16(head, 6, 20); w16(head, 8, ascii ? 0 : 0x800); w16(head, 10, 8);
        w16(head, 12, entry.time); w16(head, 14, entry.date); w32(head, 16, crc);
        w32(head, 20, packed.length); w32(head, 24, entry.data.length); w16(head, 28, name.length);
        w32(head, 38, entry.attributes); w32(head, 42, offset);
        head.set(name, 46);
        parts.push(local, packed);
        central.push(head);
        offset += local.length + packed.length;
    }
    const centralSize = central.reduce((s, p) => s + p.length, 0);
    const tail = new Uint8Array(22);
    w32(tail, 0, 0x06054b50); w16(tail, 8, entries.length); w16(tail, 10, entries.length);
    w32(tail, 12, centralSize); w32(tail, 16, offset);
    const out = new Uint8Array(offset + centralSize + 22);
    let at = 0;
    for (const p of parts.concat(central, [tail])) { out.set(p, at); at += p.length; }
    return out;
}

// --- Save package ------------------------------------------------------------------
const RESERVED = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
    "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];
const INVALID_FILE_CHARS = /["<>|\u0000-\u001f:*?\\/]/;

export class SavePackage {
    constructor() {
        this.name = null; this.original = null; this.entries = []; this.profiles = []; this.isPaired = false;
    }
    get isZip() { return this.entries.length > 0 && !this.isPaired; }
    get exportsZip() { return this.entries.length > 0; }

    // A raw career save, optionally with its GARAGE.DAT (the browser cannot look into the
    // folder, so the person picks both). Dates are the files' last-modified times.
    static fromPair(name, career, careerModified, garage = null, garageModified = null) {
        const pack = new SavePackage();
        pack.name = name; pack.original = career;
        if (career.length > LIMIT) fail("Dosya 64 MB sınırını aşıyor.");
        if (!UndergroundSave.recognizes(career)) fail("Underground 2 kariyer kaydı veya yedek ZIP seç.");
        if (garage == null) {
            pack.profiles.push({ name, career: { data: career }, garage: null, note: null });
            return pack;
        }
        pack.isPaired = true;
        const prefix = "NFS Underground 2/" + name + "/";
        const careerEntry = Object.assign({ name: prefix + name, data: career, attributes: 0 }, dateToDos(careerModified));
        const valid = garage.length === GARAGE_SIZE && UndergroundSave.garageMatches(career, garage);
        const garageEntry = valid ? Object.assign({ name: prefix + "GARAGE.DAT", data: garage, attributes: 0 }, dateToDos(garageModified)) : null;
        pack.entries.push(careerEntry);
        if (valid) pack.entries.push(garageEntry);
        pack.profiles.push({ name, career: careerEntry, garage: garageEntry,
            note: valid ? null : "GARAGE.DAT bu kayıtla eşleşmiyor. Düzenlemek için eşleşen iki dosyayı aç." });
        return pack;
    }

    // Any single file: a raw career save or an nfsu2-web backup ZIP.
    static async fromBytes(name, bytes) {
        if (bytes.length > LIMIT) fail("Dosya 64 MB sınırını aşıyor.");
        if (UndergroundSave.recognizes(bytes)) return SavePackage.fromPair(name, bytes, new Date());
        if (bytes.length < 4 || u32(bytes, 0) !== 0x04034b50) fail("Underground 2 kariyer kaydı veya yedek ZIP seç.");
        const pack = new SavePackage();
        pack.name = name; pack.original = bytes;
        pack.entries = await readZip(bytes);
        for (const entry of pack.entries.filter(item => UndergroundSave.recognizes(item.data))) {
            const slash = entry.name.lastIndexOf("/");
            if (slash < 1) continue;
            const prefix = entry.name.substring(0, slash), file = entry.name.substring(slash + 1);
            if (prefix.substring(prefix.lastIndexOf("/") + 1).toLowerCase() !== file.toLowerCase()) continue;
            const garage = pack.entries.find(item => item.name.toLowerCase() === (prefix + "/GARAGE.DAT").toLowerCase());
            const valid = garage != null && UndergroundSave.garageMatches(entry.data, garage.data);
            pack.profiles.push({ name: prefix, career: entry, garage: valid ? garage : null,
                note: garage != null && !valid ? "Eşleşmeyen GARAGE.DAT bulundu. Bu profilde düzenleme kapalı." : null });
        }
        if (pack.profiles.length === 0) fail("ZIP içinde Underground 2 kariyer profili bulunamadı.");
        return pack;
    }

    open(profile) { return new UndergroundSave(profile.career.data, profile.garage == null ? null : profile.garage.data); }

    // The edited save as a file: the career bytes, or a ZIP with every other entry kept.
    async build(profile, save) {
        if (profile == null || !this.profiles.includes(profile) || save == null) fail("Dışa aktarmak için açık paketin bir profilini seç.");
        if (profile.note != null) fail(profile.note);
        if ((profile.garage != null) !== (save.garage != null)) fail("Düzenlenen kaydın garaj dosyası açık profille eşleşmiyor.");
        save.finish();
        if (!this.exportsZip) return save.career.slice();

        const oldPrefix = profile.career.name.substring(0, profile.career.name.lastIndexOf("/")) + "/";
        let newPrefix = oldPrefix;
        const renamed = save.driver !== this.open(profile).driver;
        if (renamed) {
            if (this.isPaired) {
                const name = save.driver, stem = name.split(".")[0];
                if (!name.trim() || INVALID_FILE_CHARS.test(name) || name.replace(/[ .]+$/, "") !== name ||
                    RESERVED.includes(stem.toUpperCase()))
                    fail("Yeni profil adı Windows’ta dosya adı olarak kullanılamıyor.");
            } else if (save.driver.length > 7 || !/^[A-Za-z0-9]*$/.test(save.driver))
                fail("Web profili adı 1–7 ASCII harf veya rakam olmalı.");
            const parent = oldPrefix.replace(/\/+$/, "");
            newPrefix = parent.substring(0, parent.lastIndexOf("/") + 1) + save.driver + "/";
        }
        const names = new Set(), out = [];
        for (const entry of this.entries) {
            let name = entry.name;
            if (renamed && name.toLowerCase().startsWith(oldPrefix.toLowerCase()))
                name = newPrefix + (entry === profile.career ? save.driver : name.substring(oldPrefix.length));
            if (names.has(name.toLowerCase())) fail("Bu profil adı ZIP içinde zaten kullanılıyor.");
            names.add(name.toLowerCase());
            const data = entry === profile.career ? save.career : entry === profile.garage ? save.garage : entry.data;
            out.push({ name, data, date: entry.date, time: entry.time, attributes: entry.attributes });
        }
        return writeZip(out);
    }
}

// --- Preset files ------------------------------------------------------------------
const sha256 = async bytes => new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
const same = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);
const APPEARANCE_MAGIC = 0x32534c50, TUNING_MAGIC = 0x32554c50;
const A_HEADER = 12, A_VALUES = 680, A_FLAGS = 12, A_PAYLOAD = A_HEADER + A_VALUES + A_FLAGS;
const T_HEADER = 12, T_PAYLOAD = 54 + 9 + 205, T_SIZE = T_HEADER + T_PAYLOAD + 32, T_APPEARANCE = A_PAYLOAD + 32;

// .plu2style: model, 170 visual values and 12 body flags, sealed with SHA-256.
export class AppearancePreset {
    constructor(model, parts, flags) {
        if (model === 0 || parts.length !== 170 || flags.length !== A_FLAGS || Array.from(flags).some(f => f > 1))
            fail("Görünüm dosyasındaki değerler doğrulanamadı.");
        this.model = model >>> 0; this.parts = Array.from(parts, v => v >>> 0); this.flags = Uint8Array.from(flags);
    }
    async encode() {
        const bytes = new Uint8Array(A_PAYLOAD + 32);
        w32(bytes, 0, APPEARANCE_MAGIC); bytes[4] = 1; w32(bytes, 8, this.model);
        this.parts.forEach((v, i) => w32(bytes, A_HEADER + i * 4, v));
        bytes.set(this.flags, A_HEADER + A_VALUES);
        bytes.set(await sha256(bytes.subarray(0, A_PAYLOAD)), A_PAYLOAD);
        return bytes;
    }
    static async decode(bytes) {
        if (bytes.length !== A_PAYLOAD + 32 || u32(bytes, 0) !== APPEARANCE_MAGIC || u32(bytes, 4) !== 1)
            fail("Görünüm dosyası biçimi desteklenmiyor.");
        if (!same(await sha256(bytes.subarray(0, A_PAYLOAD)), bytes.subarray(A_PAYLOAD)))
            fail("Görünüm dosyasının bütünlük kontrolü başarısız.");
        const values = Array.from({ length: 170 }, (_, i) => u32(bytes, A_HEADER + i * 4));
        return new AppearancePreset(u32(bytes, 8), values, bytes.slice(A_HEADER + A_VALUES, A_PAYLOAD));
    }
}

// .plu2preset: model, 54 regular parts, 9 special parts, 205 dyno bytes, optional appearance.
export class TuningPreset {
    constructor(model, regular, unique, dyno, appearance = null) {
        if (model === 0 || appearance != null && appearance.model !== model || regular.length !== 54 || unique.length !== 9 || dyno.length !== 205 ||
            Array.from(regular).some(v => v > 1) || Array.from(unique).some(v => v > 1) || Array.from(dyno).some(v => v > 200))
            fail("Ayar dosyasındaki değerler doğrulanamadı.");
        this.model = model >>> 0;
        this.regular = Uint8Array.from(regular); this.unique = Uint8Array.from(unique); this.dyno = Uint8Array.from(dyno);
        this.appearance = appearance;
    }
    async encode() {
        const bytes = new Uint8Array(this.appearance == null ? T_SIZE : T_SIZE + T_APPEARANCE);
        w32(bytes, 0, TUNING_MAGIC); bytes[4] = this.appearance == null ? 1 : 2; w32(bytes, 8, this.model);
        bytes.set(this.regular, T_HEADER); bytes.set(this.unique, T_HEADER + 54); bytes.set(this.dyno, T_HEADER + 63);
        if (this.appearance != null) bytes.set(await this.appearance.encode(), T_HEADER + T_PAYLOAD);
        const digest = bytes.length - 32;
        bytes.set(await sha256(bytes.subarray(0, digest)), digest);
        return bytes;
    }
    static async decode(bytes) {
        if (bytes == null || (bytes.length !== T_SIZE && bytes.length !== T_SIZE + T_APPEARANCE) || u32(bytes, 0) !== TUNING_MAGIC ||
            u32(bytes, 4) !== (bytes.length === T_SIZE ? 1 : 2))
            fail("Ayar dosyası biçimi desteklenmiyor.");
        const digest = bytes.length - 32;
        if (!same(await sha256(bytes.subarray(0, digest)), bytes.subarray(digest)))
            fail("Ayar dosyasının bütünlük kontrolü başarısız.");
        const appearance = bytes.length === T_SIZE ? null : await AppearancePreset.decode(bytes.slice(T_HEADER + T_PAYLOAD, T_HEADER + T_PAYLOAD + T_APPEARANCE));
        return new TuningPreset(u32(bytes, 8), bytes.slice(T_HEADER, T_HEADER + 54), bytes.slice(T_HEADER + 54, T_HEADER + 63),
            bytes.slice(T_HEADER + 63, T_HEADER + 63 + 205), appearance);
    }
}
