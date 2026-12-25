// Need for Speed Most Wanted (2005, PC v1.3) save code for the browser: port of
// shared/most-wanted/NfsmwoMoney.cs, SaveProfile.cs, NfsmwoCareer.cs, NfsmwoGarage.cs and
// the read side of BlacklistProgress.cs. Every edit takes the original bytes and returns new
// bytes with the MD5 and the three CRCs rewritten, exactly as the desktop app does.
import { SaveError } from "./ug2-save.js";

export { SaveError };
export const SIZE = 0xf86c;

const u16 = (d, at) => d[at] | d[at + 1] << 8;
const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;
const put16 = (d, at, v) => { d[at] = v & 255; d[at + 1] = v >>> 8 & 255; };
const put32 = (d, at, v) => { d[at] = v & 255; d[at + 1] = v >>> 8 & 255; d[at + 2] = v >>> 16 & 255; d[at + 3] = v >>> 24 & 255; };
const f32 = (d, at) => new DataView(d.buffer, d.byteOffset + at, 4).getFloat32(0, true);
const putF32 = (d, at, v) => new DataView(d.buffer, d.byteOffset + at, 4).setFloat32(0, v, true);
const same = (d, at, expected) => at >= 0 && at + expected.length <= d.length && expected.every((v, i) => d[at + i] === v);
const ascii = (d, at, n) => { let s = ""; for (let i = 0; i < n; i++) s += d[at + i] < 128 ? String.fromCharCode(d[at + i]) : "?"; return s; };

// ---- MD5 (the browser's crypto has no MD5) ----
const MD5_K = Array.from({ length: 64 }, (_, i) => Math.floor(Math.abs(Math.sin(i + 1)) * 2 ** 32) >>> 0);
const MD5_S = [7, 12, 17, 22, 5, 9, 14, 20, 4, 11, 16, 23, 6, 10, 15, 21];
export function md5(data, start = 0, length = data.length - start) {
    const padded = new Uint8Array(((length + 8) >> 6) + 1 << 6);
    padded.set(data.subarray(start, start + length));
    padded[length] = 0x80;
    put32(padded, padded.length - 8, length * 8 >>> 0);
    put32(padded, padded.length - 4, Math.floor(length / 0x20000000));
    let a0 = 0x67452301, b0 = 0xefcdab89, c0 = 0x98badcfe, d0 = 0x10325476;
    const m = new Uint32Array(16);
    for (let block = 0; block < padded.length; block += 64) {
        for (let i = 0; i < 16; i++) m[i] = u32(padded, block + i * 4);
        let a = a0, b = b0, c = c0, d = d0;
        for (let i = 0; i < 64; i++) {
            let f, g;
            if (i < 16) { f = (b & c) | (~b & d); g = i; }
            else if (i < 32) { f = (d & b) | (~d & c); g = (5 * i + 1) & 15; }
            else if (i < 48) { f = b ^ c ^ d; g = (3 * i + 5) & 15; }
            else { f = c ^ (b | ~d); g = (7 * i) & 15; }
            const s = MD5_S[(i >> 4) * 4 + (i & 3)];
            const sum = (a + f + MD5_K[i] + m[g]) >>> 0;
            a = d; d = c; c = b;
            b = (b + ((sum << s) | (sum >>> (32 - s)))) >>> 0;
        }
        a0 = (a0 + a) >>> 0; b0 = (b0 + b) >>> 0; c0 = (c0 + c) >>> 0; d0 = (d0 + d) >>> 0;
    }
    const out = new Uint8Array(16);
    [a0, b0, c0, d0].forEach((v, i) => put32(out, i * 4, v));
    return out;
}

// ---- Money, integrity, Junkman markers, police (NfsmwoMoney.cs) ----
const BALANCE = 0x4039, DIGEST = SIZE - 16;
const MARKER_20CM = 0x4d433032, MARKER_MC02 = 0x3230434d;
export const GARAGE_CAPACITY = 25, JUNKMAN_CAPACITY = 63;
const GARAGE_START = 0xe2ed, GARAGE_STRIDE = 0x38, JUNKMAN_START = 0x5739, JUNKMAN_STRIDE = 12;

function digest(d) { return md5(d, 0x34, DIGEST - 0x34); }

function crc(d, start, end, insertLowByte) {
    let value = ~((d[start] << 24 | d[start + 1] << 16 | d[start + 2] << 8 | d[start + 3]) >>> 0) >>> 0;
    for (let i = start + 4; i < end; i++) {
        if (!insertLowByte) value = (value ^ d[i] << 24) >>> 0;
        for (let bit = 0; bit < 8; bit++)
            value = (value & 0x80000000) === 0 ? (value << 1) >>> 0 : ((value << 1) ^ 0x04c11db7) >>> 0;
        if (insertLowByte) value = (value ^ d[i]) >>> 0;
    }
    return ~value >>> 0;
}

export function recognizesHeader(header) { return header === MARKER_20CM || header === MARKER_MC02; }

function checks(d) {
    const low = u32(d, 0) === MARKER_20CM;
    return [same(d, DIGEST, digest(d)), u32(d, 0x10) === crc(d, 0x1c, 0x24, low),
        u32(d, 0x14) === crc(d, 0x24, SIZE, low), u32(d, 0x18) === crc(d, 0, 0x18, low)];
}

export function readBalance(d) {
    if (d.length !== SIZE || u32(d, 4) !== SIZE)
        throw new SaveError("Kayıt, desteklenen NFS MW 2005 PC v1.3 biçimiyle eşleşmiyor.");
    if (!recognizesHeader(u32(d, 0))) throw new SaveError("Kayıt başlığı tanınmadı.");
    if (!checks(d).every(Boolean)) throw new SaveError("Kayıt bütünlük kontrolünü geçemedi.");
    return u32(d, BALANCE);
}

export function inspectIntegrity(d) {
    if (d.length !== SIZE || u32(d, 4) !== SIZE || !recognizesHeader(u32(d, 0)))
        throw new SaveError("Dosya boyutu veya başlığı desteklenmiyor. Otomatik checksum onarımı yapılamaz.");
    return checks(d);
}

export function refreshIntegrity(d) {
    const low = u32(d, 0) === MARKER_20CM;
    d.set(digest(d), DIGEST);
    put32(d, 0x10, crc(d, 0x1c, 0x24, low));
    put32(d, 0x14, crc(d, 0x24, SIZE, low));
    put32(d, 0x18, crc(d, 0, 0x18, low));
    readBalance(d);
}

export function maxHeat(rank) {
    if (rank < 1 || rank > 15) return 1;
    if (rank <= 4) return 5;
    if (rank <= 8) return 4;
    return rank <= 12 ? 3 : 2;
}

export function markerCount(d, type) {
    let owned = 0;
    for (let slot = 0; slot < JUNKMAN_CAPACITY; slot++) {
        const at = JUNKMAN_START + slot * JUNKMAN_STRIDE;
        if (d[at] === type && d[at + 8] === 1) owned++;
    }
    return owned;
}

export function freeMarkers(d) {
    const free = [];
    for (let slot = 0; slot < JUNKMAN_CAPACITY; slot++) {
        const at = JUNKMAN_START + slot * JUNKMAN_STRIDE;
        if (d.subarray(at, at + JUNKMAN_STRIDE).every(v => v === 0)) free.push(at);
    }
    return free;
}

export function garageSlots(d) {
    const slots = [];
    for (let slot = 0; slot < GARAGE_CAPACITY; slot++) {
        const at = GARAGE_START + slot * GARAGE_STRIDE;
        if (d[at] === 0xff) continue;
        if (d[at] !== slot || d[at + 1] !== 0xcd || d[at + 7] !== 0 || d[at + 8] !== 0 || d[at + 9] !== 0 ||
            d[at + 10] !== 0xcd || d[at + 11] !== 0xcd)
            throw new SaveError("Garaj kaydı doğrulanamadı.");
        slots.push(at);
    }
    return slots;
}

export function activeGarageSlot(d, occupied) {
    const row = d[0x4034] - 81;
    if (row < 0 || row >= 119) return null;
    const at = 0x6219 + row * 0x14, flags = u16(d, at + 0x0c), slot = d[at + 0x11];
    if (u32(d, at) !== d[0x4034] || d[at + 0x12] !== 0xcd || d[at + 0x13] !== 0xcd ||
        (flags !== 0x02 && flags !== 0x42) || !occupied.some(o => d[o] === slot)) return null;
    return slot;
}

function addMarkers(d, perType, markerType, count) {
    const types = 7;
    if (perType < 0 || perType > 9) throw new SaveError("Junkman hakkı 0 ile 9 arasında olmalı.");
    if (count < 0 || count > JUNKMAN_CAPACITY ||
        (count !== 0 && !((markerType >= 1 && markerType <= 17) || markerType === 20 || markerType === 21)))
        throw new SaveError("Seçilen ödül veya hak adedi geçersiz.");
    const free = freeMarkers(d);
    if (free.length < types * perType + count)
        throw new SaveError("Junkman envanterinde " + free.length + " boş yuva var. Daha az hak ekle.");
    let next = 0;
    for (let type = 1; type <= types; type++)
        for (let item = 0; item < perType; item++, next++) { d[free[next]] = type; d[free[next] + 8] = 1; }
    for (let item = 0; item < count; item++, next++) { d[free[next]] = markerType; d[free[next] + 8] = 1; }
}

// options: junkmanPerType, resetHeat, heatLevel, clearStrikes, garageSlot, bounty, markerType, markerCount
export function editSave(original, value, options = {}) {
    const o = Object.assign({ junkmanPerType: 0, resetHeat: false, heatLevel: null, clearStrikes: false,
        garageSlot: null, bounty: null, markerType: 0, markerCount: 0 }, options);
    readBalance(original);
    const d = original.slice();
    put32(d, BALANCE, value);
    if (o.junkmanPerType !== 0 || o.markerCount !== 0) addMarkers(d, o.junkmanPerType, o.markerType, o.markerCount);
    if (o.resetHeat || o.heatLevel != null || o.clearStrikes || o.bounty != null) {
        if (o.heatLevel != null && (o.heatLevel < 1 || o.heatLevel > maxHeat(d[0x4038])))
            throw new SaveError("Bu kariyer sırası seçilen Heat seviyesini desteklemiyor.");
        const targets = garageSlots(d).filter(at => o.garageSlot == null || d[at] === o.garageSlot);
        if (targets.length === 0) throw new SaveError("Düzenlenecek kariyer aracı bulunamadı.");
        if (o.bounty != null && targets.length !== 1) throw new SaveError("Aranma puanı için tek bir araç seç.");
        for (const at of targets) {
            if (o.resetHeat) d.fill(0, at + 0x0c, at + 0x10);
            if (o.heatLevel != null) putF32(d, at + 0x0c, o.heatLevel);
            if (o.clearStrikes && d[at + 4] === 0) d[at + 3] = 0;
            if (o.bounty != null) put32(d, at + 0x10, o.bounty);
        }
    }
    refreshIntegrity(d);
    return d;
}

// ---- Profile name and pursuit counters (SaveProfile.cs) ----
const ALIAS = 0x5a31, ALIAS_SIZE = 36;
export const ALIAS_MAX_LENGTH = ALIAS_SIZE - 1;

export function readAlias(d) {
    let n = 0;
    while (n < ALIAS_SIZE && d[ALIAS + n] !== 0) n++;
    let s = "";
    for (let i = 0; i < n; i++) s += d[ALIAS + i] < 128 ? String.fromCharCode(d[ALIAS + i]) : "?";
    return s;
}

export function aliasProblem(alias) {
    if (!alias) return "Profil adı boş olamaz.";
    if (alias.length > ALIAS_MAX_LENGTH) return "Profil adı en fazla " + ALIAS_MAX_LENGTH + " karakter olabilir.";
    for (let i = 0; i < alias.length; i++) {
        const c = alias.charCodeAt(i);
        if (c < 0x20 || c > 0x7e) return "Oyun yalnızca İngilizce harf, rakam ve işaretleri saklar (ş, ğ, ı, ö, ü, ç olmaz).";
    }
    return null;
}

export function setAlias(original, alias) {
    const problem = aliasProblem(alias);
    if (problem != null) throw new SaveError(problem);
    readBalance(original);
    const d = original.slice();
    d.fill(0, ALIAS, ALIAS + ALIAS_SIZE);
    for (let i = 0; i < alias.length; i++) d[ALIAS + i] = alias.charCodeAt(i);
    refreshIntegrity(d);
    return d;
}

export function setPursuitCounts(original, slot, escapes, busts) {
    if (escapes < 0 || escapes > 65535 || busts < 0 || busts > 65535)
        throw new SaveError("Kaçış ve yakalanma 0 ile 65.535 arasında olmalı.");
    readBalance(original);
    const d = original.slice();
    const targets = garageSlots(d).filter(at => d[at] === slot);
    if (targets.length !== 1) throw new SaveError("Düzenlenecek kariyer aracı bulunamadı.");
    put16(d, targets[0] + 0x14, escapes);
    put16(d, targets[0] + 0x16, busts);
    refreshIntegrity(d);
    return d;
}

// ---- Blacklist stage templates (NfsmwoCareer.cs) ----
const STAGE_BOUNDARIES = [0x34, 0x4034, 0x4038, 0x4039, 0x403d, 0x429d, 0x42b9, 0x5241,
    0x5241, 0x5739, 0x5b41, 0x5b42, 0x5b62, 0x5b64];
const SOLD_BOUNTY = 0xe865;

function validGameBlock(d, offset) {
    const start = offset + 16;
    if (d[start] !== 0x47 || d[start + 1] !== 0x61 || d[start + 2] !== 0x6d || d[start + 3] !== 0x65) return false;
    return same(d, offset, md5(d, start, 0x4034 - 0x44));
}

function parseHex(text, count, message) {
    if (text.length !== count * 2 || !/^[0-9a-fA-F]*$/.test(text)) throw new SaveError(message);
    const out = new Uint8Array(count);
    for (let i = 0; i < count; i++) out[i] = parseInt(text.substr(i * 2, 2), 16);
    return out;
}

export class CareerStage {
    constructor(blocks, bounty, rank, variant) { this.blocks = blocks; this.bounty = bounty; this.rank = rank; this.variant = variant; }

    static templateName(rank, variant) { return "stage" + String(rank).padStart(2, "0") + "_" + variant; }

    static read(json, rank, variant) {
        if (rank < 1 || rank > 15 || (variant !== "chapter_start" && variant !== "boss_ready") || json.length > 100000)
            throw new SaveError("Geçerli bir Blacklist aşaması seç.");
        let doc;
        try { doc = JSON.parse(json); } catch { doc = null; }
        const pairs = STAGE_BOUNDARIES.length / 2;
        if (!doc || doc.kind !== "career_stage_snapshot_v1" || doc.schema_version !== 1 || doc.stage_bin !== rank ||
            doc.variant !== variant || doc.snapshot_id !== CareerStage.templateName(rank, variant) ||
            !(doc.donor_total_bounty >= 0 && doc.donor_total_bounty <= 0xffffffff) ||
            !Array.isArray(doc.spans) || doc.spans.length !== pairs)
            throw new SaveError("Şablon seçtiğin rakip veya aşamayla eşleşmiyor.");
        const blocks = doc.spans.map((span, i) => {
            if (!span || span.start !== STAGE_BOUNDARIES[i * 2] || span.end !== STAGE_BOUNDARIES[i * 2 + 1] ||
                typeof span.normalized_hex !== "string" || span.normalized_hex.length !== (span.end - span.start) * 2)
                throw new SaveError("Şablondaki kariyer alanları tanınmadı.");
            return parseHex(span.normalized_hex, span.end - span.start, "Şablondaki kariyer alanları tanınmadı.");
        });
        if (blocks[1][0] !== rank || !validGameBlock(blocks[0], 0))
            throw new SaveError("Şablonun kariyer bütünlüğü doğrulanamadı.");
        return new CareerStage(blocks, doc.donor_total_bounty, rank, variant);
    }

    apply(source) {
        readBalance(source);
        if (!validGameBlock(source, 0x34)) throw new SaveError("Seçili kaydın kariyer bölümü doğrulanamadı.");
        const garage = garageSlots(source);
        if (activeGarageSlot(source, garage) == null) throw new SaveError("Geçerli bir aktif kariyer aracı gerekiyor.");
        const d = source.slice();
        this.blocks.forEach((block, i) => d.set(block, STAGE_BOUNDARIES[i * 2]));
        const sold = u32(source, SOLD_BOUNTY);
        const total = garage.reduce((sum, at) => sum + u32(source, at + 0x10), 0) + sold;
        if (this.bounty > total) put32(d, SOLD_BOUNTY, (sold + (this.bounty - total)) >>> 0);
        refreshIntegrity(d);
        return d;
    }
}

// ---- Garage: owned cars, parts, transfers, car templates (NfsmwoGarage.cs) ----
const REGISTRY_START = 0x6219, REGISTRY_SIZE = 0x14, REGISTRY_COUNT = 119;
const PARTS_START = 0x9ccd, PARTS_SIZE = 0x198, FIRST_PARTS_SLOT = 31;
const CAREER_START = 0xe2ed, CAREER_SIZE = 0x38;
const UPGRADE_START = 0x118, MASK_OFFSET = 0x134, PARTS_MARKER = 0x194;
export const PART_NAMES = ["Lastik", "Fren", "Süspansiyon", "Şanzıman", "Motor", "Turbo", "NOS"];

function hexBytes(text, count) {
    return parseHex(String(text ?? "").replace(/\s/g, ""), count, "Araç şablonundaki veri boyutu tanınmadı.");
}
const toHex = bytes => Array.from(bytes, b => b.toString(16).toUpperCase().padStart(2, "0")).join(" ");

const MODELS = [
    ["6A1CB6A46A1CB6A4", "Aston Martin DB9", "2323323"], ["7BC1727BE514C4D5", "Audi A3 Quattro", "3434433"],
    ["7B4BF6F8BF427E9B", "Audi A4 Quattro", "3434433"], ["C88B3A19C88B3A19", "Audi TT Quattro", "3434433"],
    ["4E4ACC23B35F084E", "BMW M3 GTR", "0000003"], ["4E4ACC23F8E0DA39", "BMW M3 GTR (prolog)", "0000003"],
    ["A6FEC2813F0888CD", "BMW M3 Street Version", "0000003"], ["206518DF206518DF", "Cadillac CTS", "3434433"],
    ["1945949019459490", "Chevrolet Camaro SS", "0000003"], ["9540785A9540785A", "Chevrolet Cobalt SS", "3434433"],
    ["CF82E522E48C1146", "Corvette C6", "2212213"], ["9E5765019E576501", "Corvette C6.R", "0000003"],
    ["08D4BE6E08D4BE6E", "Dodge Viper SRT10", "2212213"], ["117AEEA6117AEEA6", "Fiat Punto", "3434433"],
    ["EAA5C042EAA5C042", "Ford GT", "1111113"], ["4DFD939B4DFD939B", "Ford Mustang GT", "2323323"],
    ["0BC42C7B0BC42C7B", "Lamborghini Gallardo", "2212213"], ["EB77CDC1EB77CDC1", "Lamborghini Murcielago", "1111113"],
    ["B02FFF5BB02FFF5B", "Lexus IS300", "3434433"], ["36493D3136493D31", "Lotus Elise", "2323323"],
    ["33C8098E33C8098E", "Mazda RX-7", "2323323"], ["374433D6374433D6", "Mazda RX-8", "3434433"],
    ["2FAF77822FAF7782", "Mercedes CLK 500", "2323323"], ["BBB500A8BBB500A8", "Mercedes SL 500", "3434433"],
    ["A1F94771A1F94771", "Mercedes SL65 AMG", "0000003"], ["BBD92AE3BBD92AE3", "Mercedes SLR McLaren", "1111113"],
    ["BD0BD7A2BD0BD7A2", "Mitsubishi Eclipse", "3434433"], ["B6FBEECCB6FBEECC", "Mitsubishi Lancer EVO VIII", "2323323"],
    ["C63D48AAC63D48AA", "Pontiac GTO", "2323323"], ["DAA74D3CDAA74D3C", "Porsche 911 Carrera S", "2323323"],
    ["6FF43E9B6FF43E9B", "Porsche 911 GT2", "0000000"], ["8D5B7DD28D5B7DD2", "Porsche 911 Turbo S", "2212213"],
    ["929986C4D43D0667", "Porsche Carrera GT", "1111113"], ["EB5B5541EB5B5541", "Porsche Cayman S", "2323323"],
    ["EB6718EBEB6718EB", "Renault Clio V6", "3434433"], ["34898C190D563B5F", "Subaru Impreza WRX STI", "2323323"],
    ["3434F1663434F166", "Toyota Supra", "3434433"], ["534B0579534B0579", "VW Golf GTI", "3434433"],
    ["A1E1D3D8A1E1D3D8", "Vauxhall Monaro VXR", "2323323"]
].map(([sig, name, caps]) => ({ signature: hexBytes(sig, 8), name, caps: Array.from(caps, c => c.charCodeAt(0) - 48) }));

export function registryRows(d) {
    const rows = [];
    for (let row = 0; row < REGISTRY_COUNT; row++) {
        const at = REGISTRY_START + REGISTRY_SIZE * row;
        if (d[at + 18] !== 0xcd || d[at + 19] !== 0xcd) break;
        rows.push(at);
    }
    return rows;
}

export function partsOffset(slot) {
    if (slot < FIRST_PARTS_SLOT) return -1;
    const at = PARTS_START + (slot - FIRST_PARTS_SLOT) * PARTS_SIZE;
    return at + PARTS_SIZE <= CAREER_START ? at : -1;
}

export function ownedCars(d) {
    const rows = registryRows(d);
    const live = rows.filter(row => u32(d, row) !== 0xffffffff);
    const garage = garageSlots(d).map(at => d[at]);
    return live.filter(row => {
        const flags = u16(d, row + 12);
        return (flags === 4 && d[row + 17] === 255) || ((flags === 2 || flags === 66) && garage.includes(d[row + 17]));
    }).map(row => {
        const model = MODELS.find(m => same(d, row + 4, m.signature));
        const partsSlot = d[row + 16], offset = partsOffset(partsSlot);
        const linked = offset >= 0 && rows.filter(other => d[other + 16] === partsSlot).length === 1 &&
            same(d, offset + PARTS_MARKER, [partsSlot, 0xcd, 0xcd, 0xcd]);
        const number = u32(d, row), slot = d[row + 17];
        const name = model ? model.name : "Araç #" + number;
        return { row, number, slot, parts: linked ? offset : -1, pinkSlip: u16(d, row + 12) === 0x42, name,
            limits: model ? model.caps.slice() : null,
            toString() { return name + (slot === 255 ? "   ·   Arabalarım" : "   ·   Kariyer yuvası " + (slot + 1)); } };
    });
}

// levels: seven upgrade levels; junkman: bit mask of parts fitted with a Junkman part.
export function applyTuning(d, row, number, levels, junkman) {
    const car = single(ownedCars(d).filter(c => c.row === row && c.number === number));
    if (car == null || car.parts < 0 || car.limits == null) throw new SaveError("Aracın parça kaydı doğrulanamadı.");
    for (let part = 0; part < 7; part++) {
        if (levels[part] < 0 || levels[part] > car.limits[part] ||
            (((junkman >> part) & 1) !== 0 && (car.limits[part] === 0 || (part >= 5 && levels[part] === 0))))
            throw new SaveError("Parça seviyesi veya Junkman seçimi bu araca uygun değil.");
        put32(d, car.parts + UPGRADE_START + 4 * part, levels[part]);
    }
    d[car.parts + MASK_OFFSET] = (d[car.parts + MASK_OFFSET] & 0x80) | junkman;
}

function single(list) {
    if (list.length > 1) throw new SaveError("Araç kaydı birden çok kez eşleşti.");
    return list.length ? list[0] : null;
}

function hasVisualSidecar(d, car, signature) {
    const next = car.row + REGISTRY_SIZE;
    return next < REGISTRY_START + REGISTRY_COUNT * REGISTRY_SIZE && u32(d, next) === 0xffffffff &&
        same(d, next + 4, signature) && d[next + 16] === ((d[car.row + 16] + 1) & 0xffffffff);
}

const VISUAL_FIELDS = [[0x02e], [0x084, 0x085], [0x058, 0x059], [0x07c], [0x07e], [0x09a, 0x09b],
    [0x0a6, 0x0a7, 0x0b6, 0x0b7, 0x0d0, 0x0d1, 0x0d2, 0x0d3, 0x0d4, 0x0d5,
        0x0e0, 0x0e1, 0x0e2, 0x0e3, 0x0e4, 0x0e5, 0x0e6, 0x0e7, 0x0f6, 0x0f7],
    [0x106], [0x108, 0x10a, 0x10c, 0x10e], [0x098]];
const VISUAL_TABLE = 0x5577, VISUAL_TABLE_SIZE = 57 * 8;
const signatureOf = (d, row) => d.slice(row + 4, row + 12);

export class VisualParts {
    static NAMES = ["Gövde kiti", "Jant", "Spoiler", "Tavan", "Kaput", "Vinil", "Çıkartmalar", "Cam filmi", "Göstergeler", "Boya"];
    static PAINT_CHOICE = 9;

    static paintCompatible(target, donor) {
        return target === donor || same(target, VISUAL_TABLE, donor.subarray(VISUAL_TABLE, VISUAL_TABLE + VISUAL_TABLE_SIZE));
    }

    static supports(d, car) {
        return car != null && car.parts >= 0 && car.limits != null && !hasVisualSidecar(d, car, signatureOf(d, car.row));
    }

    static donors(d, target, donor) {
        if (u32(d, 0) !== u32(donor, 0)) return [];
        const model = signatureOf(d, target.row);
        return ownedCars(donor).filter(car => VisualParts.supports(donor, car) && same(donor, car.row + 4, model) &&
            (d !== donor || car.row !== target.row));
    }

    static prepare(d, target, donor, source, selected) {
        if (!VisualParts.supports(d, target) || source == null ||
            !VisualParts.donors(d, target, donor).some(c => c.row === source.row && c.number === source.number && c.parts === source.parts))
            throw new SaveError("Görsel parçalar için uyumlu araç doğrulanamadı.");
        if (selected[VisualParts.PAINT_CHOICE] && !VisualParts.paintCompatible(d, donor))
            throw new SaveError("Bu iki kayıt arasında boya kopyalama doğrulanamadı.");
        const edit = new VisualParts();
        edit.row = target.row; edit.number = target.number; edit.signature = signatureOf(d, target.row);
        edit.values = VISUAL_FIELDS.map(() => null);
        edit.paintContext = null;
        VISUAL_FIELDS.forEach((offsets, i) => {
            if (!selected[i]) return;
            const next = offsets.map(o => donor[source.parts + o]);
            if (!next.every((v, j) => v === d[target.parts + offsets[j]])) edit.values[i] = next;
        });
        if (edit.values[VisualParts.PAINT_CHOICE] != null) edit.paintContext = d.slice(VISUAL_TABLE, VISUAL_TABLE + VISUAL_TABLE_SIZE);
        return edit;
    }

    get changedParts() { return VisualParts.NAMES.filter((_, i) => this.values[i] != null); }

    apply(d) {
        const car = single(ownedCars(d).filter(c => c.row === this.row && c.number === this.number));
        if (!VisualParts.supports(d, car) || !same(d, car.row + 4, this.signature))
            throw new SaveError("Görsel parçalar için uyumlu araç doğrulanamadı.");
        if (this.paintContext != null && !same(d, VISUAL_TABLE, this.paintContext))
            throw new SaveError("Kayıt değiştiği için boya yeniden hazırlanmalı.");
        VISUAL_FIELDS.forEach((offsets, i) => {
            if (this.values[i] != null) offsets.forEach((o, j) => { d[car.parts + o] = this.values[i][j]; });
        });
    }
}

function reusableSlot(d, at) {
    return d[at + 1] === 0xcd && d[at + 2] === 3 && d[at + 3] === 0 &&
        d.subarray(at + 4, at + 10).every(v => v === 0) && d[at + 10] === 0xcd && d[at + 11] === 0xcd &&
        f32(d, at + 12) === 1 && d.subarray(at + 16, at + CAREER_SIZE).every(v => v === 0);
}

// Moves a car between "my cars" and the career garage (GarageData.Transfer).
export function transferCar(d, car) {
    const row = car.row, number = car.number, toCareer = car.slot === 255;
    const current = single(ownedCars(d).filter(c => c.row === row && c.number === number));
    if (!VisualParts.supports(d, current) || current.pinkSlip || (current.slot === 255) !== toCareer)
        throw new SaveError("Araç bu garaj taşımasına uygun değil.");
    const occupied = garageSlots(d);
    const active = activeGarageSlot(d, occupied);
    if (active == null) throw new SaveError("Taşıma için aktif kariyer aracı doğrulanamadı.");
    const links = new Map();
    for (const at of registryRows(d))
        if (u32(d, at) !== 0xffffffff && d[at + 17] !== 255) links.set(d[at + 17], (links.get(d[at + 17]) || 0) + 1);
    if (links.size !== occupied.length || occupied.some(at => links.get(d[at]) !== 1))
        throw new SaveError("Garaj yuvaları ile araç kayıtları eşleşmiyor.");
    if (toCareer) {
        let slot = -1;
        for (let i = 0; i < GARAGE_CAPACITY && slot < 0; i++) {
            const at = CAREER_START + i * CAREER_SIZE;
            if (!links.has(i) && d[at] === 255 && reusableSlot(d, at)) slot = i;
        }
        if (slot < 0) throw new SaveError("Taşıma için temiz ve boş kariyer yuvası bulunamadı.");
        d[CAREER_START + slot * CAREER_SIZE] = slot;
        d[row + 12] = 2;
        d[row + 17] = slot;
    } else {
        const at = CAREER_START + current.slot * CAREER_SIZE;
        if (active === current.slot || !reusableSlot(d, at))
            throw new SaveError("Aktif araç veya polis istatistiği olan araç taşınamaz.");
        d[at] = 255;
        d[row + 12] = 4;
        d[row + 17] = 255;
    }
}

// Car templates ("car_build_snapshot_v2" JSON), GarageData.Build.
export class CarBuild {
    static read(json, career) {
        let doc;
        try { doc = JSON.parse(json); } catch { doc = null; }
        if (!doc || (doc.kind !== "car_build_snapshot_v2" && doc.kind !== "boss_car_build_snapshot_v2") ||
            doc.primary_owned_record_template == null || doc.primary_build_block == null)
            throw new SaveError("Araç şablonu biçimi tanınmadı.");
        if (doc.optional_visual_sidecar != null)
            throw new SaveError("Ek görsel kayıt gerektiren araç şablonları bu sürümde desteklenmiyor.");
        const template = doc.primary_owned_record_template;
        const signature = hexBytes(template.signature_hex, 8);
        const model = MODELS.find(m => m.signature.every((v, i) => v === signature[i]));
        const misc = template.misc_bits ?? 0, location = template.location_bits ?? 0;
        if (model == null || misc < 0 || misc > 65535) throw new SaveError("Araç modeli veya sahiplik alanı doğrulanamadı.");
        const parts = hexBytes(doc.primary_build_block.normalized_hex, PARTS_SIZE);
        for (let part = 0; part < 7; part++)
            if (u32(parts, UPGRADE_START + part * 4) > model.caps[part])
                throw new SaveError("Şablondaki performans düzeyi model sınırını aşıyor.");
        const build = new CarBuild();
        Object.assign(build, { name: model.name, career, pinkSlip: location === 66, misc, signature, parts });
        return build;
    }

    static export(d, car) {
        if (car.parts < 0 || car.limits == null) throw new SaveError("Araç yapısı doğrulanamadı.");
        const signature = signatureOf(d, car.row);
        if (hasVisualSidecar(d, car, signature)) throw new SaveError("Bu araç dışa aktarma için ek görsel kayıt gerektiriyor.");
        const payload = d.slice(car.parts, car.parts + PARTS_SIZE);
        payload.fill(0, PARTS_MARKER, PARTS_MARKER + 4);
        return JSON.stringify({ kind: "car_build_snapshot_v2", display_name: car.name,
            primary_owned_record_template: { signature_hex: toHex(signature), location_bits: u16(d, car.row + 12), misc_bits: u16(d, car.row + 14) },
            primary_build_block: { normalized_hex: toHex(payload) }, optional_visual_sidecar: null });
    }

    apply(d) {
        const rows = registryRows(d);
        if (rows.length !== REGISTRY_COUNT) throw new SaveError("Araç tablosu doğrulanamadı.");
        const numbers = rows.map(row => u32(d, row));
        const emptyRow = hexBytes("FFFFFFFF000000000000000000000000FFFFCDCD", REGISTRY_SIZE);
        const rowIndex = rows.findIndex(row => same(d, row, emptyRow) && !numbers.includes(81 + (row - REGISTRY_START) / REGISTRY_SIZE));
        if (rowIndex < 0) throw new SaveError("Doğrulanmış boş araç kaydı bulunamadı.");
        const reserved = rows.filter(row => !same(d, row, emptyRow)).map(row => d[row + 16]);
        let partsSlot = FIRST_PARTS_SLOT;
        for (; partsOffset(partsSlot) >= 0; partsSlot++) {
            const at = partsOffset(partsSlot);
            if (!reserved.includes(partsSlot) && same(d, at + PARTS_MARKER, [0xff, 0xcd, 0xcd, 0xcd]) &&
                d.subarray(at, at + 0x116).every(v => v === 0xff) && d[at + 0x116] === 0xcd && d[at + 0x117] === 0xcd &&
                d.subarray(at + UPGRADE_START, at + PARTS_MARKER).every(v => v === 0)) break;
        }
        const targetParts = partsOffset(partsSlot);
        if (targetParts < 0) throw new SaveError("Doğrulanmış boş parça yuvası bulunamadı.");
        let slot = 255;
        const occupied = garageSlots(d);
        if (this.career) {
            const referenced = rows.filter(row => u32(d, row) !== 0xffffffff).map(row => d[row + 17]);
            slot = 0;
            for (let i = 0; i < GARAGE_CAPACITY; i++)
                if (!referenced.includes(i) && d[CAREER_START + i * CAREER_SIZE] === 255) { slot = i; break; }
            if (referenced.includes(slot) || d[CAREER_START + slot * CAREER_SIZE] !== 255)
                throw new SaveError("Kariyer garajında doğrulanmış boş yuva yok.");
            const at = CAREER_START + slot * CAREER_SIZE;
            d.fill(0, at, at + CAREER_SIZE);
            d[at] = slot;
            d[at + 1] = d[at + 10] = d[at + 11] = 0xcd;
            d[at + 2] = 3;
            putF32(d, at + 12, 1);
            if (activeGarageSlot(d, occupied) == null) {
                if (occupied.length !== 0) throw new SaveError("Aktif kariyer aracı doğrulanamadı.");
                d[0x4034] = (81 + rowIndex) & 255;
            }
        }
        const at = rows[rowIndex];
        put32(d, at, 81 + rowIndex);
        d.set(this.signature, at + 4);
        put16(d, at + 12, this.career ? (this.pinkSlip ? 66 : 2) : 4);
        put16(d, at + 14, this.misc);
        d[at + 16] = partsSlot;
        d[at + 17] = slot;
        d.set(this.parts.subarray(0, PARTS_MARKER), targetParts);
        d[targetParts + PARTS_MARKER] = partsSlot;
    }
}

// ---- Blacklist progress (read side of BlacklistProgress.cs) ----
export const REQUIRED_WINS = [0, 9, 8, 8, 7, 7, 7, 7, 5, 5, 5, 5, 4, 4, 4, 3];
export const REQUIRED_GOALS = [0, 5, 5, 5, 5, 4, 4, 4, 4, 4, 4, 3, 3, 3, 3, 3];
export const REQUIRED_BOUNTY = [0, 10000000, 7550000, 5550000, 4050000, 3050000, 2300000, 1680000,
    1180000, 790000, 500000, 300000, 180000, 100000, 50000, 20000];
const KNOWN_REWARDS = [[], [],
    [13, 4, 17, 18, 21, 14], [20, 17, 18, 11, 6, 12], [8, 19, 2, 18, 21, 14],
    [20, 9, 4, 17, 18, 14], [19, 5, 17, 18, 11, 14], [17, 18, 21, 10, 6, 14],
    [20, 8, 17, 18, 7, 10], [20, 9, 4, 18, 21, 13], [20, 5, 17, 18, 12, 9],
    [19, 17, 18, 10, 6, 11], [20, 8, 4, 18, 21, 14], [19, 19, 13, 18, 7, 8],
    [20, 19, 5, 9, 18, 14], [1, 19, 17, 18, 11, 14]];

export function markerGroup(marker) {
    if (marker >= 17) return 0;
    if (marker >= 13) return 1;
    if (marker >= 8) return 2;
    return 3;
}

export function rewardOffers(rank) {
    return KNOWN_REWARDS[rank].map((marker, i) => ({ marker, i }))
        .sort((a, b) => markerGroup(a.marker) - markerGroup(b.marker) || a.i - b.i).map(x => x.marker);
}

// career-races.tsv: hash, rank, boss flag, event id.
export function parseRaceSchedule(text) {
    const schedule = new Map();
    for (const line of text.split(/\r?\n/)) {
        if (line.length === 0) continue;
        const f = line.split("\t");
        schedule.set(parseInt(f[0], 16) >>> 0, { rank: parseInt(f[1], 10), boss: f[2] === "1", id: f[3] });
    }
    return schedule;
}

const RACE_START = 0x42c1, RACE_STRIDE = 16, RACE_COUNT = 248, RACE_DONE = 0x0a;

export function completeRaces(d, hashes, schedule) {
    const rank = d[0x4038];
    const offsets = [];
    for (const hash of hashes) {
        const race = schedule.get(hash);
        if (!race || race.rank !== rank || race.boss || (u16(d, 0x4040) & 0x1000) !== 0)
            throw new SaveError("Sadece kayıttaki rakibin normal yarışları düzenlenebilir.");
        const matching = [];
        for (let i = 0; i < RACE_COUNT; i++) if (u32(d, RACE_START + RACE_STRIDE * i) === hash) matching.push(RACE_START + RACE_STRIDE * i);
        if (matching.length !== 1) throw new SaveError("Yarış kaydı tek bir etkinlikle eşleştirilemedi.");
        offsets.push(matching[0] + 4);
    }
    for (const at of offsets) d[at] |= RACE_DONE;
}

function readRaces(d, currentRank, schedule) {
    const entries = [], matched = new Set();
    for (let i = 0; i < RACE_COUNT; i++) {
        const at = RACE_START + RACE_STRIDE * i, hash = u32(d, at);
        const race = schedule.get(hash);
        if (!race) continue;
        if (matched.has(hash)) return null;
        matched.add(hash);
        const flags = u32(d, at + 4);
        const [name, icon] = ({ "1": ["Tur yarışı", "circuit"], "2": ["Sprint", "sprint"], "3": ["Elemeli tur", "lap_knockout"],
            "4": ["Kontrol noktası", "tollbooth"], "5": ["Hız kamerası", "speedtrap"], "7": ["Drag", "drag"] })[race.id.split(".")[1]] ??
            ["Yarış", "race_events"];
        entries.push({ rank: race.rank, hash, boss: race.boss, name, icon, done: (flags & RACE_DONE) === RACE_DONE,
            locked: race.rank < currentRank, detail: "Etkinlik " + race.id + (race.boss ? "  ·  Rakip serisi" : "") });
    }
    return schedule.size > 0 && matched.size > 0 ? entries : null;
}

const KNOWN_GOAL_TYPES = [0x033fa23a, 0x2377e50d, 0x5392e4fd, 0x850a64bc, 0xa61cac24, 0xcdf36fc2, 0xeb45f99d, 0xfd989a3a];
const GOAL_NAMES = new Map([
    [0x033fa23a, ["Takip süresi", "pursuit_duration", " sn"]], [0x2377e50d, ["Takip puanı", "pursuit_bounty", ""]],
    [0x5392e4fd, ["Kaçış süresi", "pursuit_mintime", " sn"]], [0x850a64bc, ["Polis hasarı", "cops_damaged", ""]],
    [0xa61cac24, ["İhlaller", "infractions", ""]], [0xcdf36fc2, ["Çivili şerit", "spikestrips", ""]],
    [0xeb45f99d, ["Barikat", "roadblocks", ""]], [0xfd989a3a, ["Kamu zararı", "cost_to_state", " $"]]]);

function findGoalTable(d, goals, traps) {
    let found = -1;
    const span = (goals + traps) * 20;
    for (let start = 0x44; start + span <= 0x4034; start++) {
        let valid = true;
        for (let i = 0; i < goals && valid; i++) {
            const at = start + 20 * i, rank = u16(d, at + 10);
            valid = rank >= 1 && rank <= 15 && KNOWN_GOAL_TYPES.includes(u32(d, at));
        }
        for (let i = 0; i < traps && valid; i++) {
            const packed = u32(d, start + goals * 20 + 20 * i + 4), rank = packed >>> 16;
            valid = rank >= 1 && rank <= 15 && (packed & 0xffff) <= 5;
        }
        if (!valid) continue;
        if (found >= 0) return -1;
        found = start;
    }
    return found;
}

// .NET Framework's float.ToString("N0", tr-TR): seven significant digits, then whole
// numbers rounded half away from zero, dots between thousands.
export function formatWhole(value) {
    const seven = Number(Math.fround(value).toPrecision(7));
    const whole = Math.sign(seven) * Math.floor(Math.abs(seven) + 0.5);
    const text = String(Math.abs(whole)).replace(/\B(?=(\d{3})+(?!\d))/g, ".");
    return whole < 0 ? "-" + text : text;
}
const show = (value, unit) => Number.isFinite(value) ? formatWhole(value) + unit : "—";

function indexOfBytes(d, start, end, pattern) {
    outer: for (let i = start; i + pattern.length <= end; i++) {
        for (let j = 0; j < pattern.length; j++) if (d[i + j] !== pattern[j]) continue outer;
        return i;
    }
    return -1;
}

function readGoals(d) {
    if (ascii(d, 0x44, 4) !== "Game") return null;
    const timers = u32(d, 0x50), types = u32(d, 0x54), goals = u32(d, 0x58), traps = u32(d, 0x5c);
    if (timers === 0 || timers > 64 || types === 0 || types > 128 || goals === 0 || goals > 256 || traps > 128) return null;
    const anchorAt = indexOfBytes(d, 0x44, 0x4034, Array.from("cellusage\0", c => c.charCodeAt(0)));
    const anchor = anchorAt < 0 ? -1 : anchorAt - 0x44;
    const start = anchor >= 12 ? 0x44 + anchor - 12 + timers * 32 + types * 16 : findGoalTable(d, goals, traps);
    if (start < 0) return null;
    const trapStart = start + goals * 20;
    if (trapStart + traps * 20 > 0x4034) return null;
    const events = [];
    for (let i = 0; i < goals; i++) {
        const at = start + 20 * i, rank = u16(d, at + 10);
        if (rank < 1 || rank > 15) return null;
        const [name, icon, unit] = GOAL_NAMES.get(u32(d, at)) ?? ["Polis görevi", "milestone_main", ""];
        const done = d[at + 8] === 4;
        const required = f32(d, at + 12), recorded = f32(d, at + 16);
        events.push({ rank, hash: null, name, icon, done, boss: false, locked: false,
            detail: "Hedef  " + show(required, unit) + (done ? "\r\nKaydedilen  " + show(recorded, unit) : "") });
    }
    const kmh = Math.fround(3.6);
    for (let i = 0; i < traps; i++) {
        const at = trapStart + 20 * i, packed = u32(d, at + 4), rank = packed >>> 16;
        if (rank < 1 || rank > 15 || (packed & 0xffff) > 5) return null;
        const best = Math.fround(f32(d, at) * kmh), goal = Math.fround(f32(d, at + 16) * kmh);
        events.push({ rank, hash: null, name: "Hız noktası", icon: "speedtrap", done: (packed & 0xffff) === 5, boss: false, locked: false,
            detail: "Hedef  " + show(goal, " km/sa") + "\r\nKaydedilen en iyi hız  " + (best > 0 ? show(best, " km/sa") : "—") });
    }
    return events;
}

export function readBlacklist(d, schedule) {
    const progress = { current: 0, endgame: false, bounty: 0, races: null, goals: null };
    progress.defeated = rank => progress.current > 0 && (progress.endgame || rank > progress.current);
    if (d == null || d.length !== 63596) return progress;
    const rank = d[0x4038];
    if (rank < 1 || rank > 15) return progress;
    progress.current = rank;
    progress.endgame = (u16(d, 0x4040) & 0x1000) !== 0;
    progress.bounty = garageSlots(d).reduce((sum, at) => sum + u32(d, at + 0x10), 0) + u32(d, SOLD_BOUNTY);
    progress.races = readRaces(d, rank, schedule);
    progress.goals = readGoals(d);
    return progress;
}
