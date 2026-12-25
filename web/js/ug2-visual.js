// Underground 2 visual parts catalogue, read from the player's own GLOBAL\GLOBALB.BUN,
// with the rules the game applies when a part is fitted (widebody doors and decals, carbon
// hood vinyls, rims, trunk audio, body-kit flags). Line-for-line port of VisualCatalog.cs;
// the slot table is assets/visual-slots.tsv.
import { SaveError } from "./ug2-save.js";
import { gameHash } from "./ug2-career.js";

const LABELS = new Map([[1, "Ön tampon"], [2, "Arka tampon"], [6, "Geniş gövde kiti"], [7, "Tavan"], [9, "Kaput"],
    [11, "Yan etek"], [12, "Spoiler"], [14, "Farlar"], [15, "Stop lambaları"], [16, "Egzoz"],
    [29, "Jant"], [31, "Dönen jant kapağı"], [34, "Bagaj ses sistemi"], [63, "Gövde boyası"],
    [68, "Motor boyası"], [69, "Spoiler boyası"], [73, "Jant boyası"], [153, "Cam filmi"],
    [154, "Gövde neonu"], [155, "Motor neonu"], [156, "Kabin neonu"], [157, "Bagaj neonu"],
    [159, "Far ampulü"], [160, "Kapı stili"], [161, "Hidrolik"], [162, "NOS tahliyesi"], [163, "Gösterge seti"]]);

const COUNT = 170;
const UG1 = new Set([0x3455d6b, 0x163087, 0xdb7c, 0xdc00, 0xac6d1, 0x150fb80, 0x290c04d, 0x2ca04df,
    0x72b2e513, 0x3b8c48a, 0x4fd0522, 0x545aec60, 0x7502da84, 0x79aebfec, 0xbe48375e]);
const UG2 = new Set([0x30236ee, 0xacc9, 0x453, 0x6e7, 0xa86e, 0xdc01, 0x293fad7, 0x4b10070a, 0x9d2eff6, 0x2d7c9b5d,
    0x35165819, 0xcf4458f8, 0xf77c13eb]);
const SUV = new Set([0x219c94a, 0x6126dd4d, 0xcf704771]);

const invalid = () => new SaveError("Underground 2 GLOBALB.BUN parça tabloları okunamadı.");
const fail = message => { throw new SaveError(message); };
const u16 = (d, at) => d[at] | d[at + 1] << 8;
const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;
const cp1252 = new TextDecoder("windows-1252");
const indexOfZero = (d, start, count) => { for (let i = start; i < start + count; i++) if (d[i] === 0) return i; return -1; };

function titleCase(text) {
    let out = "", start = true;
    for (const c of text) {
        const letter = /\p{L}/u.test(c);
        out += letter && start ? c.toUpperCase() : c;
        start = !(letter || /\p{N}/u.test(c) || c === "'");
    }
    return out;
}

function section(slot) {
    if ([1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 29, 31, 32].includes(slot) || slot >= 93 && slot <= 96) return "Gövde ve jant";
    if (slot === 63 || slot >= 68 && slot <= 76 || slot === 153) return "Boya ve cam filmi";
    if (slot >= 64 && slot <= 67 || slot >= 77 && slot <= 92 || slot >= 105 && slot <= 152) return "Vinil ve çıkartma";
    if (slot >= 34 && slot <= 46 || slot >= 154 && slot <= 157 || slot >= 159 && slot <= 166) return "Özel donanım";
    return null;
}

export function slotName(slot) {
    if (LABELS.has(slot.index)) return LABELS.get(slot.index);
    if (slot.index >= 64 && slot.index <= 67) return "Vinil katmanı " + (slot.index - 63);
    if (slot.index >= 77 && slot.index <= 92) return "Vinil " + (Math.floor((slot.index - 77) / 4) + 1) + " · Renk " + ((slot.index - 77) % 4 + 1);
    return titleCase(slot.key.toLowerCase().replace(/_/g, " "));
}

class Part {
    constructor(fields) { Object.assign(this, fields); }
    attribute(name) { return this.first(gameHash(name)); }
    first(key) { const values = this.attributes.get(key); return values ? values[0] : 0; }
    has(key, value) { const values = this.attributes.get(key); return values != null && values.includes(value); }
    // Raw RGB of a paint, or null when the part is not a paint.
    get swatch() {
        const keys = [gameHash("RED"), gameHash("GREEN"), gameHash("BLUE")];
        if (!keys.every(k => this.attributes.has(k))) return null;
        const rgb = keys.map(k => this.first(k));
        return rgb.every(v => v <= 255) ? { r: rgb[0], g: rgb[1], b: rgb[2] } : null;
    }
    toString() { return this.name.replace(/_/g, " "); }
}

function scan(data, start, end, chunks, depth) {
    if (depth > 24) throw invalid();
    for (let at = start; at < end;) {
        if (end - at < 8) throw invalid();
        const id = u32(data, at), size = u32(data, at + 4);
        if (size > end - at - 8) throw invalid();
        const begin = at + 8;
        if ((id & 0x80000000) !== 0) scan(data, begin, begin + size, chunks, depth + 1);
        else if (id === 0x34600 || id >= 0x34603 && id <= 0x3460c) {
            if (chunks.has(id)) throw invalid();
            chunks.set(id, { offset: begin, count: size });
        }
        at = begin + size;
    }
}
function chunk(chunks, id, stride) {
    const s = chunks.get(id);
    if (!s || s.count === 0 || s.count % stride !== 0) throw invalid();
    return s;
}
function readAttributes(data, attrs, lists, index) {
    const values = new Map();
    if (index === 65535) return values;
    const first = index * 2;
    if (first > lists.count - 2) throw invalid();
    const count = u16(data, lists.offset + first);
    if (first + 2 + count * 2 > lists.count) throw invalid();
    for (let i = 0; i < count; i++) {
        const offset = u16(data, lists.offset + first + 2 + i * 2) * 8;
        if (offset > attrs.count - 8) throw invalid();
        const at = attrs.offset + offset, key = u32(data, at);
        if (!values.has(key)) values.set(key, []);
        values.get(key).push(u32(data, at + 4));
    }
    return values;
}

export class VisualCatalog {
    // data: GLOBALB.BUN bytes; slotTable: text of assets/visual-slots.tsv.
    constructor(data, slotTable) {
        const lines = slotTable.split(/\r?\n/);
        this.slots = Array.from({ length: COUNT }, (_, index) => {
            const line = lines[index];
            if (line == null) throw invalid();
            const fields = line.split("\t");
            if (fields.length !== 2) throw invalid();
            return { index, key: fields[0], type: parseInt(fields[1], 10), group: section(index) };
        });
        this.cars = new Map();
        this.overrides = new Map();
        this.optionCache = new Map();
        this.defaults = new Uint32Array(COUNT * 2);

        const chunks = new Map();
        scan(data, 0, data.length, chunks, 0);
        const carTable = chunk(chunks, 0x34600, 1);
        let carStart = carTable.offset;
        while (carStart < carTable.offset + Math.min(16, carTable.count) && data[carStart] === 0x11) carStart++;
        for (let at = carStart; at <= carTable.offset + carTable.count - 0x890; at += 0x890) {
            const model = u32(data, at + 0xd0), end = indexOfZero(data, at, 32);
            if (model !== 0 && end > at) this.cars.set(model, Array.from(data.subarray(at, end), b => b < 128 ? String.fromCharCode(b) : "?").join(""));
        }
        if (this.cars.size === 0) throw invalid();

        const header = chunk(chunks, 0x34603, 4), descriptors = chunk(chunks, 0x34604, 1), attrs = chunk(chunks, 0x34605, 8);
        const strings = chunk(chunks, 0x34606, 1), tables = chunk(chunks, 0x34607, 1), groups = chunk(chunks, 0x3460b, 4), lists = chunk(chunks, 0x3460c, 2);
        if (header.count !== 60 || tables.count < COUNT * 8 || (tables.count - COUNT * 8) % 16 !== 0) throw invalid();
        const count = u32(data, header.offset + 56);
        if (count === 0 || count > Math.floor(descriptors.count / 14) || descriptors.count - count * 14 > 3) throw invalid();
        for (let i = 0; i < this.defaults.length; i++) this.defaults[i] = u32(data, tables.offset + i * 4);
        for (let i = COUNT * 8; i < tables.count; i += 16) {
            const at = tables.offset + i, id = u32(data, at + 4);
            if (id >= COUNT) throw invalid();
            this.overrides.set(u32(data, at) + ":" + id, [u32(data, at + 8), u32(data, at + 12)]);
        }
        this.parts = new Map();
        for (let i = 0; i < count; i++) {
            const at = descriptors.offset + i * 14;
            const nameOffset = u16(data, at + 8) * 4, groupOffset = data[at + 7] * 4;
            if (nameOffset >= strings.count || groupOffset > groups.count - 4 || data[at + 4] > 68) throw invalid();
            const nameAt = strings.offset + nameOffset;
            const end = indexOfZero(data, nameAt, strings.count - nameOffset);
            if (end < 0) throw invalid();
            const part = new Part({ hash: u32(data, at), name: cp1252.decode(data.subarray(nameAt, end)), type: data[at + 4],
                level: data[at + 5] >> 5, variant: data[at + 5] & 31, group: u32(data, groups.offset + groupOffset),
                attributes: readAttributes(data, attrs, lists, u16(data, at + 10)) });
            if (!this.parts.has(part.group)) this.parts.set(part.group, []);
            this.parts.get(part.group).push(part);
        }
        this.partCount = count;
    }

    get editableSlots() { return this.slots.filter(slot => slot.group != null); }

    options(model, index) {
        if (!this.cars.has(model)) return [];
        const key = model + ":" + index;
        if (this.optionCache.has(key)) return this.optionCache.get(key);
        let groups = this.overrides.get(key);
        if (!groups) groups = [this.defaults[2 * index], this.defaults[2 * index + 1]].map(v => v === 0xffffffff ? model : v);
        const result = [...new Set(groups)].flatMap(group => this.parts.get(group) || [])
            .filter(part => part.type === this.slots[index].type &&
                !(UG1.has(part.group) && part.attribute("EXCLUDE_UG1") !== 0) &&
                !(UG2.has(part.group) && part.attribute("EXCLUDE_UG2") !== 0) &&
                !(SUV.has(part.group) && part.attribute("EXCLUDE_SUV") !== 0));
        this.optionCache.set(key, result);
        return result;
    }
    find(model, index, hash) { return this.options(model, index).find(part => part.hash === hash) || null; }
    level(model, index, hash) { const part = this.find(model, index, hash); return part == null ? 0 : part.level; }

    selectable(model, index) {
        if (index < 0 || index >= COUNT || this.slots[index].group == null) return [];
        let filter = null;
        if ([63, 69, 75, 76].includes(index)) filter = [0x2daab07, 0x3437a52, 0x3797533];
        else if (index === 68) filter = [0x16bdce];
        else if (index === 70) filter = [0xd6640dff];
        else if (index === 71) filter = [0x66350f0];
        else if (index === 73 || index === 74) filter = [0xda27];
        else if (index >= 77 && index <= 92) filter = [0x3e871f1];
        return this.options(model, index).filter(part => part.hash !== 0 && (filter == null || filter.includes(part.first(0xebb03e66))));
    }

    hidden(model, installed, index) {
        if (index === 69) return false;
        if (this.level(model, 6, installed[6]) > 0 && [1, 2, 5, 11, 23, 24].includes(index)) return true;
        const key = gameHash(this.slots[index].key);
        for (let i = 0; i < installed.length; i++) {
            if (installed[i] === 0) continue;
            const part = this.find(model, i, installed[i]);
            if (part != null && part.has(0xe80a3b62, key)) return true;
        }
        return false;
    }

    apply(save, carSlot, index, hash) {
        if (!save.hasCar(carSlot) || save.locked(carSlot)) fail("Dolu ve açık bir araç yuvası seç.");
        const model = save.model(carSlot);
        const selected = this.selectable(model, index).find(part => part.hash === hash);
        if (selected == null) fail("Bu parça seçili araç ve kategoriyle uyumlu değil.");
        const visual = save.readVisual(carSlot);
        if (this.hidden(model, visual, index)) fail("Takılı parçalar bu yuvayı kapatıyor.");
        visual[index] = hash;
        if (index === 29) visual[30] = hash;
        if (index === 34)
            for (let i = 35; i <= 46; i++) visual[i] = hashOf(this.options(model, i).find(part => part.level === 0));
        if (index === 9) {
            visual[25] = hashOf(this.find(model, 25, selected.attribute("HOODUNDER")) ?? this.options(model, 25)[0]);
            if (selected.attribute("CARBONFIBRE") !== 0) this.clearVinyls(model, visual, part => part.variant === 20);
        }
        if (index === 6) this.applyWidebody(model, visual, selected);
        if ((index === 6 || index === 93) && this.level(model, 93, visual[93]) > 0) {
            const wide = this.level(model, 6, visual[6]) > 0 || index === 6;
            this.clearVinyls(model, visual, part => wide ? part.variant !== 20 : [14, 15, 21, 22, 23, 24, 25, 26].includes(part.variant));
        }
        let flags = null;
        if ([1, 2, 6, 11, 12].includes(index)) {
            flags = new Uint8Array(12);
            const slotIndices = [1, 11, 2, 12];
            const wide = this.level(model, 6, visual[6]) > 0;
            for (let i = 0; i < slotIndices.length; i++) {
                const slot = slotIndices[i], level = wide ? 3 : Math.min(3, this.level(model, slot, visual[slot]));
                if (level > 0) flags[i * 3 + level - 1] = 1;
            }
        }
        save.writeVisual(carSlot, visual, flags);
    }

    applyWidebody(model, visual, selected) {
        const wide = selected.level !== 0;
        const prefix = this.cars.get(model) + "_";
        const doors = ["LEFT", "RIGHT", "PANEL_LEFT", "PANEL_RIGHT", "SILL_LEFT", "SILL_RIGHT"];
        for (let i = 0; i < doors.length; i++) {
            const index = 17 + i;
            const hash = wide ? gameHash(prefix + "KITW0" + selected.variant + "_DOOR_" + doors[i]) : 0;
            visual[index] = hashOf(this.options(model, index).find(part => !wide || part.hash === hash));
        }
        if (!wide) return;
        const decals = ["LEFT_DOOR", "RIGHT_DOOR", "LEFT_QUARTER", "RIGHT_QUARTER"];
        for (let i = 0; i < decals.length; i++)
            visual[59 + i] = hashOf(this.find(model, 59 + i, gameHash(prefix + "WIDE" + selected.variant + "_DECAL_" + decals[i] + "_RECT_MEDIUM")));
    }

    clearVinyls(model, visual, predicate) {
        for (let i = 64; i <= 67; i++) {
            const part = this.find(model, i, visual[i]);
            if (part != null && predicate(part)) visual[i] = 0;
        }
    }
}

const hashOf = part => part == null ? 0 : part.hash;
