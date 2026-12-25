// Underground 2 Dyno for the browser: the 23 advanced settings, the stock engine curve from
// the player's GLOBALB.BUN (port of StockDyno.cs) and the simulation, which is
// assets/dyno-engine.js (Christopher Hack, MIT) run as it is — the desktop app runs the same
// file in Windows' Chakra engine.
import { SaveError } from "./ug2-save.js";
import { findCarTable } from "./ug2-career.js";

export const DYNO_FIELDS = [
    "Ön yaylar", "Ön amortisörler", "Ön denge çubuğu", "Ön yükseklik",
    "Arka yaylar", "Arka amortisörler", "Arka denge çubuğu", "Arka yükseklik", "Direksiyon oranı",
    "Son dişli", "1. vites", "2. vites", "3. vites", "4. vites", "5. vites", "6. vites",
    "NOS süresi", "NOS akışı", "Fren dengesi", "Ön lastik tutuşu", "Arka lastik tutuşu",
    "Ön yere basma", "Arka yere basma"
];
export const DYNO_GROUPS = [
    { name: "Süspansiyon ve direksiyon", start: 0, end: 9 },
    { name: "Şanzıman", start: 9, end: 16 },
    { name: "NOS, fren ve yol tutuşu", start: 16, end: 23 }
];

// The 41 values of one race setup: 23 settings, then 9 ECU and 9 turbo points.
export function dynoValues(save, slot, setup) {
    return Array.from(save.readDynoParameters(slot, setup)).concat(save.readCurve(slot, setup, false), save.readCurve(slot, setup, true));
}

const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;

export class StockDyno {
    constructor(data, physics) {
        const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
        const read = at => {
            const value = view.getFloat32(at, true);
            if (!Number.isFinite(value)) throw new SaveError("Stok Dyno tablosunda geçersiz değer var.");
            return value;
        };
        const idle = read(physics + 0x1f0), red = read(physics + 0x1f8);
        this.shiftRpm = read(physics + 0x1f4);
        const front = read(physics + 0x50), rear = read(physics + 0x80);
        const bias = read(physics + 0x1c0), final = read(physics + 0x1b8);
        if (idle <= 0 || red <= idle || red > 25000 || this.shiftRpm < idle || this.shiftRpm > red * 1.2 ||
            front <= 0 || rear <= 0 || final <= 0 || bias < 0 || bias > 1)
            throw new SaveError("Bu modelin stok motor verileri doğrulanamadı.");
        const knots = Array.from({ length: 9 }, (_, i) => 1000 * read(physics + 0x200 + 4 * i));
        if (knots.every(t => t <= 0) || knots.some(t => t < 0 || t > 5000))
            throw new SaveError("Bu modelin stok tork eğrisi doğrulanamadı.");
        this.rpm = Array.from({ length: 81 }, (_, i) => idle + (red - idle) * i / 80);
        this.torque = Array.from({ length: 81 }, (_, i) => i === 80 ? knots[8] :
            knots[Math.floor(i / 10)] + (knots[Math.floor(i / 10) + 1] - knots[Math.floor(i / 10)]) * (i % 10) / 10);
        this.power = this.torque.map((t, i) => t * this.rpm[i] * 0.00010471204);
        const radius = bias < 0.2 ? front : bias > 0.8 ? rear : (1 - bias) * front + bias * rear;
        const ratios = [];
        for (let i = 0; i < 6; i++) { const ratio = read(physics + 0x1d8 + i * 4); if (!(ratio > 0)) break; ratios.push(ratio); }
        this.gearSpeeds = ratios.map(ratio => 3.6 * radius * this.shiftRpm * 0.1047196686 / (final * ratio));
    }

    static open(bytes, model) {
        const table = findCarTable(bytes);
        if (table.count < 0x890) throw new SaveError("Oyun kataloğunda Dyno araç tablosu bulunamadı.");
        let start = table.offset;
        while (start < table.offset + 16 && bytes[start] === 0x11) start++;
        for (let at = start; at <= table.offset + table.count - 0x890; at += 0x890)
            if (u32(bytes, at + 0xd0) === model) return new StockDyno(bytes, at + 0x110);
        throw new SaveError("Bu aracın stok Dyno verisi oyun kataloğunda bulunamadı.");
    }
}

// Base64 of the catalogue, as the engine expects it (the desktop app passes the same).
export function toBase64(bytes) {
    let text = "";
    for (let i = 0; i < bytes.length; i += 0x8000) text += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
    return btoa(text);
}

// engineText: the text of assets/dyno-engine.js. Returns runDyno(input) as plain data.
export function loadDynoEngine(engineText) {
    const runDyno = new Function(engineText + "\n;return runDyno;")();
    return input => JSON.parse(JSON.stringify(runDyno(input)));
}

// The same input object the desktop app builds in DynoSimulation.cs.
export function dynoInput(catalogBase64, save, slot, setup, optimize, gearing) {
    return { catalog: catalogBase64, model: save.model(slot), installed: save.dynoInstalled(slot),
        uniques: Array.from({ length: 9 }, (_, i) => save.unique(slot, i)), setup: dynoValues(save, slot, setup),
        event: setup, optimize, gearing };
}
