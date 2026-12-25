// Need for Speed: Underground 2 career save (20CM, 54,966 bytes) with optional GARAGE.DAT.
// Line-for-line port of src/UndergroundSave.cs: same offsets, same checks, same messages.
// Every write method changes the working copy only; finish() refreshes the three CRCs and
// the GARAGE.DAT fingerprint before the bytes are saved.

export const SIZE = 54966;
export const GARAGE_SIZE = 32 + 5 * 0x7f2;
const HEADER = 28, PAYLOAD = 36, NAME_OFFSET = 0xd225, MONEY_OFFSET = 0xa16a;

export const UNIQUE_NAMES = ["Ağırlık azaltma", "Şanzıman", "NOS", "Motor", "Turbo", "Süspansiyon", "Fren", "ECU ve yakıt", "Lastik"];
export const VISUAL_GROUPS = ["Gövde, kaput ve karbon", "Jantlar ve jant boyası", "Gövde ve parça boyası", "Vinil katmanları ve renkleri",
    "Çıkartmalar", "Cam filmi", "Neon ve far ışığı", "Bagaj ses sistemi", "Göstergeler", "Kapı ve özel donanım"];
export const UNLOCK_NAMES = ["Gövde parçaları", "Özel donanım", "Grafikler", "Performans"];
export const DYNO_SETUPS = ["Tur yarışı", "Drag", "Drift", "Street X", "URL"];

const range = (start, count) => Array.from({ length: count }, (_, i) => start + i);
const VISUAL_SLOTS = [
    range(0, 29).concat([32], range(59, 4), range(93, 4)),
    [29, 30, 31, 73, 74, 168],
    [63, 68, 69, 70, 71, 72, 75, 76],
    range(64, 4).concat(range(77, 16)),
    range(52, 7).concat(range(97, 56)),
    [153], range(154, 6), range(34, 13),
    range(163, 4), [160, 161, 162]
];
const ranges = (...bounds) => {
    const out = [];
    for (let i = 0; i < bounds.length; i += 2) for (let v = bounds[i]; v <= bounds[i + 1]; v++) out.push(v);
    return out;
};
const UNLOCK_OFFSETS = [
    ranges(0x462, 0x475, 0x47e, 0x485, 0x59a, 0x5fd, 0x61e, 0x64d, 0x696, 0x6b1, 0x6b6, 0x6bd, 0x6c2, 0x6c9),
    ranges(0x486, 0x495, 0x49a, 0x49d, 0x4a2, 0x4ad, 0x4b6, 0x4bd, 0x5fe, 0x61d, 0x7da, 0x7e1),
    ranges(0x4ce, 0x53d), ranges(0x586, 0x58d)
];
const DYNO_START = 0x354, DYNO_LENGTH = 41, CURVE_POINTS = 9;
const REGULAR_PART_IDS = range(0, 56).filter(id => id !== 33 && id !== 34);

export class SaveError extends Error {
    constructor(message) { super(message); this.name = "SaveError"; }
}
const fail = message => { throw new SaveError(message); };

const read = (bytes, offset) =>
    (bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24) >>> 0;
const put = (bytes, offset, value) => {
    value >>>= 0;
    bytes[offset] = value & 0xff; bytes[offset + 1] = value >>> 8 & 0xff;
    bytes[offset + 2] = value >>> 16 & 0xff; bytes[offset + 3] = value >>> 24 & 0xff;
};
const readInt = (bytes, offset) => read(bytes, offset) | 0;
const equal = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);

// Latin-1 (ISO 8859-1), the encoding the game uses for the driver name.
const latin1Decode = bytes => Array.from(bytes, b => String.fromCharCode(b)).join("");
const latin1Encode = text => {
    const out = new Uint8Array(text.length);
    for (let i = 0; i < text.length; i++) {
        const code = text.charCodeAt(i);
        if (code > 0xff) return null;
        out[i] = code;
    }
    return out;
};

export class UndergroundSave {
    // career: Uint8Array (copied); garage: optional Uint8Array of the matching GARAGE.DAT.
    constructor(career, garage = null) {
        if (!UndergroundSave.recognizes(career)) fail("Desteklenen Underground 2 kariyer kaydı bulunamadı.");
        this.career = new Uint8Array(career);
        this.garage = null;
        if (garage == null) return;
        if (!UndergroundSave.garageMatches(career, garage)) fail("GARAGE.DAT bu profilin geçerli garaj dosyasıyla eşleşmiyor.");
        this.garage = new Uint8Array(garage);
    }

    static recognizes(data) {
        return data != null && data.length === SIZE && read(data, 0) === 0x4d433032 &&
            read(data, 4) === SIZE && read(data, 8) === 8 && read(data, 12) === SIZE - PAYLOAD &&
            read(data, HEADER) === 0x10d && read(data, HEADER + 4) === SIZE - PAYLOAD;
    }

    get slotCount() { return this.garage == null ? 5 : 10; }
    get money() { return readInt(this.career, MONEY_OFFSET); }
    get stage() { return read(this.career, 0xa175); }
    get driver() {
        const block = this.career.subarray(NAME_OFFSET, NAME_OFFSET + 32);
        const end = block.indexOf(0);
        return latin1Decode(block.subarray(0, end < 0 ? 32 : end));
    }

    changeProfile(name, money) {
        if (money < 0 && money !== this.money) fail("Para değeri sıfır ile 2.147.483.647 arasında olmalı.");
        if (name !== this.driver) {
            if (!name || !name.trim() || /[\u0000-\u001f\u007f-\u009f]/.test(name)) fail("Geçerli bir sürücü adı gir.");
            const encoded = latin1Encode(name);
            if (encoded == null) fail("Sürücü adında oyunun desteklediği Latin-1 karakterleri kullan.");
            if (encoded.length > 31) fail("Sürücü adı en fazla 31 karakter olabilir.");
            this.career.fill(0, NAME_OFFSET, NAME_OFFSET + 32);
            this.career.set(encoded, NAME_OFFSET);
        }
        put(this.career, MONEY_OFFSET, money);
    }

    slotAt(slot) {
        if (slot < 0 || slot >= this.slotCount) throw new RangeError("slot");
        return slot < 5 ? 0x5870 + slot * 0x7f2 : 40 + (slot - 5) * 0x7f2;
    }
    slotData(slot) { return slot < 5 ? this.career : this.garage; }
    model(slot) { return read(this.slotData(slot), this.slotAt(slot) + 0x14); }
    locked(slot) { return this.slotData(slot)[this.slotAt(slot) + 0x428] !== 0; }
    hasCar(slot) { return this.slotData(slot)[this.slotAt(slot) + 0x429] === 1 && this.model(slot) !== 0; }
    unlock(slot) { this.slotData(slot)[this.slotAt(slot) + 0x428] = 0; }
    lockEmptySlot(slot) {
        if (!this.emptySlot(slot)) fail("Yalnızca boş yuvalar kilitlenebilir.");
        this.slotData(slot)[this.slotAt(slot) + 0x428] = 1;
    }

    unique(slot, part) {
        if (part < 0 || part >= UNIQUE_NAMES.length) throw new RangeError("part");
        return read(this.slotData(slot), this.slotAt(slot) + 0x2e8 + part * 4);
    }
    setUnique(slot, part, enabled) {
        if (this.locked(slot) || !this.hasCar(slot) || this.unique(slot, part) > 1)
            fail("Bu araç veya özel parça alanı doğrulanamadı.");
        put(this.slotData(slot), this.slotAt(slot) + 0x2e8 + part * 4, enabled ? 1 : 0);
    }

    installed(slot, part) {
        if (part < 0 || part >= 56 || part === 33 || part === 34) throw new RangeError("part");
        return this.slotData(slot)[this.slotAt(slot) + 0x310 + part];
    }
    ownsPerformancePart(slot, part) {
        if (part < 0 || part >= 56 || part === 33 || part === 34) throw new RangeError("part");
        return (this.slotData(slot)[this.slotAt(slot) + 0x586 + (part >> 3)] & (1 << (part & 7))) !== 0;
    }
    performanceSpending(slot) { return read(this.slotData(slot), this.slotAt(slot) + 0x6be); }
    setInstalled(slot, part, enabled, conflicts) {
        if (enabled && conflicts == null) throw new TypeError("conflicts");
        if (this.locked(slot) || !this.hasCar(slot) || this.installed(slot, part) > 1 ||
            enabled && conflicts.some(index => this.installed(slot, index) > 1))
            fail("Bu performans parçası veya çakışan parça doğrulanamadı.");
        const bytes = this.slotData(slot), start = this.slotAt(slot) + 0x310;
        if (enabled) for (const index of conflicts) bytes[start + index] = 0;
        bytes[start + part] = enabled ? 1 : 0;
    }

    unlockCount(slot, category) {
        const at = this.slotAt(slot), data = this.slotData(slot);
        return UNLOCK_OFFSETS[category].filter(offset => data[at + offset] === 255).length;
    }
    static unlockCapacity(category) { return UNLOCK_OFFSETS[category].length; }
    unlockParts(slot, category, enabled = true) {
        if (!this.hasCar(slot) || this.locked(slot)) fail("Parçaları açmak için kullanılabilir araç seç.");
        const at = this.slotAt(slot), data = this.slotData(slot);
        for (const offset of UNLOCK_OFFSETS[category]) data[at + offset] = enabled ? 255 : 0;
    }

    applyCareerData(staged) {
        if (!UndergroundSave.recognizes(staged)) fail("Kariyer değişikliği doğrulanamadı.");
        this.career.set(staged);
    }
    setStage(stage) {
        if (stage < 0 || stage > 6) throw new RangeError("stage");
        put(this.career, 0xa175, stage);
    }

    swapCars(first, second) {
        if (first === second || !this.hasCar(first) || !this.hasCar(second) || this.locked(first) || this.locked(second))
            fail("Yer değiştirmek için iki farklı, açık ve dolu yuva seç.");
        this.exchangeSlotPayloads(first, second);
    }
    moveCar(source, destination) {
        if (source === destination || !this.hasCar(source) || !this.emptySlot(destination) || this.locked(source) || this.locked(destination))
            fail("Taşımak için dolu bir kaynak ve boş, kilidi açık bir hedef seç.");
        this.exchangeSlotPayloads(source, destination);
    }
    exchangeSlotPayloads(first, second) {
        const a = this.slotAt(first), b = this.slotAt(second), payload = 0x7f2 - 8;
        const firstData = this.slotData(first), secondData = this.slotData(second);
        const saved = firstData.slice(a, a + payload);
        firstData.set(secondData.slice(b, b + payload), a);
        secondData.set(saved, b);
    }
    emptySlot(slot) { return this.slotData(slot)[this.slotAt(slot) + 0x429] === 0; }

    withCars(slots, cars) {
        if (slots == null || cars == null || slots.length === 0 || slots.length !== cars.length || cars.some(car => car == null) ||
            new Set(slots).size !== slots.length || slots.some(slot => slot < 0 || slot >= this.slotCount || !this.emptySlot(slot)))
            fail("Her araç için ayrı bir boş garaj yuvası gerekiyor.");
        const career = this.career.slice();
        const garage = this.garage == null ? null : this.garage.slice();
        if (garage != null) writeFingerprint(garage, UndergroundSave.fingerprint(career));
        const copy = new UndergroundSave(career, garage);
        for (let i = 0; i < slots.length; i++) copy.installCar(slots[i], cars[i]);
        return copy;
    }

    installCar(slot, template, replace = false) {
        const at = this.slotAt(slot), data = this.slotData(slot);
        if (template == null || template.blocks == null || template.blocks.length !== 3 ||
            template.blocks.some(block => block == null) || template.blocks[0].length < 24 ||
            template.blocks[0].length > 0x120 || template.blocks[1].length !== 64 ||
            template.blocks[2].length !== 16 || template.model === 0)
            fail("Araç şablonundaki veri doğrulanamadı.");
        if (replace) {
            if (!this.hasCar(slot) || this.locked(slot)) fail("Değiştirmek için açık ve dolu bir yuva seç.");
        }
        else if (data[at + 0x429] !== 0) fail("Araç eklemek için boş bir garaj yuvası seç.");
        data.fill(0, at + 0x18, at + 0x18 + 170 * 4);
        const offsets = [0, 0xe0, 0x2b0];
        for (let i = 0; i < offsets.length; i++) data.set(template.blocks[i], at + offsets[i]);
        for (const part of VISUAL_SLOTS[3].concat(VISUAL_SLOTS[4], VISUAL_SLOTS[6])) put(data, at + 0x18 + part * 4, 0);
        data.fill(0, at + 0x2e8, at + 0x2e8 + 9 * 4);
        data.fill(0, at + 0x310, at + 0x310 + 68);
        if (replace) {
            data.fill(0, at + 0x586, at + 0x586 + 8);
            data.fill(0, at + 0x6be, at + 0x6be + 4);
        }
        data.fill(100, at + DYNO_START, at + DYNO_START + DYNO_LENGTH * DYNO_SETUPS.length);
        data[at + 0x428] = 0;
        data[at + 0x429] = 1;
    }

    readBodyFlags(slot) { const at = this.slotAt(slot) + 0x310 + 56; return this.slotData(slot).slice(at, at + 12); }
    visualDiffers(slot, other, otherSlot, group) {
        const a = this.slotAt(slot) + 0x18, b = other.slotAt(otherSlot) + 0x18;
        return VISUAL_SLOTS[group].some(part => read(this.slotData(slot), a + part * 4) !== read(other.slotData(otherSlot), b + part * 4)) ||
            group === 0 && !equal(this.readBodyFlags(slot), other.readBodyFlags(otherSlot));
    }
    exportAppearance(slot) {
        if (!this.hasCar(slot) || this.locked(slot)) fail("Açık ve dolu bir araç yuvası seç.");
        return { model: this.model(slot), parts: this.readVisual(slot), flags: this.readBodyFlags(slot) };
    }
    copyVisual(slot, source, sourceSlot, groups) { this.importAppearance(slot, source.exportAppearance(sourceSlot), groups); }
    importAppearance(slot, preset, groups) {
        if (preset == null || groups == null || !this.hasCar(slot) || this.locked(slot) || this.model(slot) !== preset.model ||
            groups.length !== VISUAL_GROUPS.length || preset.parts.length !== 170 || preset.flags.length !== 12 ||
            Array.from(preset.flags).some(flag => flag > 1))
            fail("Görünüm aktarımı için aynı modelde kullanılabilir bir araç seç.");
        const data = this.slotData(slot), target = this.slotAt(slot);
        for (let group = 0; group < groups.length; group++) {
            if (!groups[group]) continue;
            for (const part of VISUAL_SLOTS[group]) put(data, target + 0x18 + part * 4, preset.parts[part]);
        }
        if (groups[0]) data.set(preset.flags, target + 0x310 + 56);
    }
    readVisual(slot) {
        const at = this.slotAt(slot) + 0x18, bytes = this.slotData(slot);
        return range(0, 170).map(index => read(bytes, at + index * 4));
    }
    writeVisual(slot, values, flags) {
        if (values == null || values.length !== 170 || flags != null && (flags.length !== 12 || Array.from(flags).some(flag => flag > 1)))
            throw new RangeError("Görsel alan boyutu veya donanım değeri geçersiz.");
        if (!this.hasCar(slot) || this.locked(slot)) fail("Görünümü düzenlemek için açık ve dolu bir yuva seç.");
        const at = this.slotAt(slot), bytes = this.slotData(slot);
        for (let i = 0; i < values.length; i++) put(bytes, at + 0x18 + i * 4, values[i]);
        if (flags != null) bytes.set(flags, at + 0x310 + 56);
    }

    dynoInstalled(slot) { const at = this.slotAt(slot) + 0x310; return Array.from(this.slotData(slot).slice(at, at + 68), v => v !== 0); }
    curveAt(slot, setup, turbo) {
        if (setup < 0 || setup >= DYNO_SETUPS.length) throw new RangeError("setup");
        return this.slotAt(slot) + DYNO_START + setup * DYNO_LENGTH + (turbo ? 0x20 : 0x17);
    }
    readCurve(slot, setup, turbo) { const at = this.curveAt(slot, setup, turbo); return Array.from(this.slotData(slot).slice(at, at + CURVE_POINTS)); }
    setCurve(slot, setup, turbo, values) {
        if (values == null || !this.hasCar(slot) || this.locked(slot) || values.length !== CURVE_POINTS || values.some(value => value < 0 || value > 200))
            fail("Dyno eğrisi için kullanılabilir araç ve 0–200 arasında dokuz değer gerekli.");
        const at = this.curveAt(slot, setup, turbo), data = this.slotData(slot);
        for (let i = 0; i < values.length; i++) data[at + i] = values[i];
    }
    copyDynoSetup(slot, source, targets, parameters, curves) {
        if (targets == null || !this.hasCar(slot) || this.locked(slot) || targets.length === 0 || (!parameters && !curves) ||
            targets.includes(source) || new Set(targets).size !== targets.length)
            fail("Kaynak ayarı ve farklı hedef yarış türlerini seç.");
        const start = this.curveAt(slot, source, false) - 23 + (parameters ? 0 : 23);
        const length = parameters ? (curves ? DYNO_LENGTH : 23) : 2 * CURVE_POINTS;
        const data = this.slotData(slot);
        const values = data.slice(start, start + length);
        const destinations = targets.map(setup => this.curveAt(slot, setup, false) - 23 + (parameters ? 0 : 23));
        if (values.some(value => value > 200)) fail("Kaynak ayarda 0–200 dışında değer var.");
        for (const destination of destinations) data.set(values, destination);
    }
    readDynoParameters(slot, setup) { const at = this.curveAt(slot, setup, false) - 0x17; return this.slotData(slot).slice(at, at + 23); }
    setDynoParameters(slot, setup, values) {
        if (values == null || !this.hasCar(slot) || this.locked(slot) || values.length !== 23)
            fail("Dyno ayarları için açık bir araç yuvası seç.");
        const at = this.curveAt(slot, setup, false) - 0x17, data = this.slotData(slot);
        for (let i = 0; i < values.length; i++)
            if (values[i] > 200 && values[i] !== data[at + i]) fail("Dyno ayarı 0–200 aralığında olmalı.");
        data.set(values, at);
    }

    exportTuning(slot) {
        if (!this.hasCar(slot) || this.locked(slot)) fail("Ayarları çıkarmak için açık ve dolu bir yuva seç.");
        const unique = range(0, 9).map(i => this.unique(slot, i));
        if (unique.some(value => value > 1)) fail("Bu araçtaki Outrun değerleri ayar dosyasıyla uyumlu değil.");
        const at = this.slotAt(slot) + DYNO_START;
        return { model: this.model(slot), regular: REGULAR_PART_IDS.map(id => this.installed(slot, id)),
            unique, dyno: this.slotData(slot).slice(at, at + DYNO_LENGTH * DYNO_SETUPS.length) };
    }
    importTuning(slot, preset, regular, unique, dyno) {
        if (preset == null || !this.hasCar(slot) || this.locked(slot) || this.model(slot) !== preset.model ||
            preset.regular.length !== 54 || preset.unique.length !== 9 || preset.dyno.length !== 205 ||
            regular && preset.regular.some(value => value > 1) || unique && preset.unique.some(value => value > 1) ||
            dyno && Array.from(preset.dyno).some(value => value > 200))
            fail("Ayar dosyası açık garaj yuvasındaki araçla uyumlu değil.");
        const at = this.slotAt(slot), data = this.slotData(slot);
        if (regular) for (let i = 0; i < REGULAR_PART_IDS.length; i++) data[at + 0x310 + REGULAR_PART_IDS[i]] = preset.regular[i];
        if (unique) for (let i = 0; i < 9; i++) put(data, at + 0x2e8 + i * 4, preset.unique[i]);
        if (dyno) data.set(preset.dyno, at + DYNO_START);
    }

    checksums() {
        const c = this.career;
        return [read(c, 16) === crc(c, HEADER, PAYLOAD), read(c, 20) === crc(c, PAYLOAD, c.length), read(c, 24) === crc(c, 0, 24)];
    }
    finish() {
        const c = this.career;
        put(c, 16, crc(c, HEADER, PAYLOAD));
        put(c, 20, crc(c, PAYLOAD, c.length));
        put(c, 24, crc(c, 0, 24));
        if (this.garage != null) writeFingerprint(this.garage, UndergroundSave.fingerprint(c));
    }

    static garageMatches(career, garage) {
        return UndergroundSave.recognizes(career) && garage != null && garage.length === GARAGE_SIZE && read(garage, 0) === 0x4147324e &&
            read(garage, 4) === 1 && readFingerprint(garage) === UndergroundSave.fingerprint(career);
    }

    // 64-bit FNV-1a over the career payload (BigInt).
    static fingerprint(career) {
        const mask = 0xffffffffffffffffn, prime = 1099511628211n;
        let hash = 14695981039346656037n;
        for (let i = PAYLOAD; i < PAYLOAD + 39230; i++) hash = ((hash ^ BigInt(career[i])) * prime) & mask;
        return hash;
    }
}

function readFingerprint(garage) {
    let value = 0n;
    for (let i = 7; i >= 0; i--) value = (value << 8n) | BigInt(garage[8 + i]);
    return value;
}
function writeFingerprint(garage, value) {
    for (let i = 0; i < 8; i++) { garage[8 + i] = Number(value & 0xffn); value >>= 8n; }
}

// Big-endian CRC-32 (polynomial 0x04C11DB7) seeded with the first four bytes, as the game does.
function crc(bytes, start, end) {
    let register = ~((bytes[start] << 24) | (bytes[start + 1] << 16) | (bytes[start + 2] << 8) | bytes[start + 3]) >>> 0;
    for (let i = start + 4; i < end; i++) {
        let lead = (register & 0xff000000) >>> 0;
        for (let bit = 0; bit < 8; bit++) lead = ((lead << 1) ^ ((lead & 0x80000000) !== 0 ? 0x04c11db7 : 0)) >>> 0;
        register = (((register << 8) | bytes[i]) ^ lead) >>> 0;
    }
    return (~register) >>> 0;
}

// One line of assets/car-library.tsv: name, then three hex blocks.
export class CarTemplate {
    constructor(line) {
        const fields = line.split("\t");
        if (fields.length !== 4) fail("Araç kataloğu kaydı eksik.");
        this.name = fields[0];
        this.blocks = fields.slice(1).map(decodeHex);
        if (this.blocks[0].length < 24 || this.blocks[0].length > 0x120 || this.blocks[1].length !== 64 || this.blocks[2].length !== 16 || this.model === 0)
            fail("Araç kataloğundaki veri doğrulanamadı.");
    }
    get model() { return read(this.blocks[0], 0x14); }
    toString() { return this.name; }
}
const decodeHex = value => Uint8Array.from({ length: value.length >> 1 }, (_, i) => parseInt(value.substr(i * 2, 2), 16));

// assets/performance.tsv: id, name, level, conflicting ids.
export function parsePerformance(text) {
    return text.split(/\r?\n/).filter(line => line.trim()).map(line => {
        const v = line.split("\t");
        return { id: parseInt(v[0], 10), name: v[1], level: parseInt(v[2], 10),
            conflicts: (v[3] || "").split(",").filter(x => x).map(x => parseInt(x, 10)) };
    });
}
