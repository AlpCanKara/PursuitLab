// Underground 2 career catalogue (from the player's own GLOBAL\GLOBALB.BUN), career access
// reports, SMS inbox and the game's language table. Line-for-line port of CareerCatalog.cs,
// CareerAccess.cs, StockDyno.FindCarTable, SmsInbox.cs and SmsLanguage.cs.
import { UndergroundSave, SaveError } from "./ug2-save.js";

const COUNT_AT = 0xa179, EVENTS_AT = 0xa17d, CAPACITY = 384, STAGE_AT = 0x9962, STAGE_STRIDE = 0x101;

const fail = message => { throw new SaveError(message); };
const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;
const u16 = (d, at) => d[at] | d[at + 1] << 8;
const i32 = (d, at) => u32(d, at) | 0;
const put = (d, at, v) => { v >>>= 0; d[at] = v & 255; d[at + 1] = v >>> 8 & 255; d[at + 2] = v >>> 16 & 255; d[at + 3] = v >>> 24 & 255; };
const cp1252 = new TextDecoder("windows-1252");
const decode = (d, start, end) => cp1252.decode(d.subarray(start, end));
const indexOfZero = (d, start, count) => { for (let i = start; i < start + count; i++) if (d[i] === 0) return i; return -1; };

// The game's string hash: upper case, then h = h*33 + c from 0xFFFFFFFF.
export function gameHash(text) {
    let hash = 0xffffffff;
    for (const c of text.toUpperCase()) hash = (Math.imul(hash, 33) + c.charCodeAt(0)) >>> 0;
    return hash;
}

// A chunk is { offset, count } into the catalogue bytes.
function chunkEnd(bytes, at, end) {
    if (end - at < 8 || u32(bytes, at + 4) > end - at - 8) fail("Oyun kataloğu eksik.");
    return at + 8 + u32(bytes, at + 4);
}
function findChunk(bytes, start, end, depth, target) {
    if (depth > 24) fail("Oyun kataloğu katman sınırını aşıyor.");
    for (let at = start; at < end;) {
        const next = chunkEnd(bytes, at, end);
        const id = u32(bytes, at);
        if (id === target) return { offset: at + 8, count: next - at - 8 };
        if ((id & 0x80000000) !== 0) {
            const nested = findChunk(bytes, at + 8, next, depth + 1, target);
            if (nested.count > 0) return nested;
        }
        at = next;
    }
    return { offset: 0, count: 0 };
}
export const findCarTable = data => findChunk(data, 0, data.length, 0, 0x34600);

function table(chunks, id, stride) {
    const t = chunks.get(id);
    if (!t || t.count === 0 || t.count % stride !== 0) fail("Kariyer tablosu eksik.");
    return t;
}
function stringAt(bytes, strings, position) {
    if (position < 0 || position >= strings.count) fail("Katalog adı bulunamadı.");
    const start = strings.offset + position;
    const end = indexOfZero(bytes, start, strings.count - position);
    if (end <= start) fail("Katalog adı eksik.");
    return decode(bytes, start, end);
}
function readFixedName(data, start, length) {
    const stop = indexOfZero(data, start, length);
    const name = decode(data, start, stop < 0 ? start + length : stop);
    return name.toUpperCase().endsWith(".BIN") ? name.substring(0, name.length - 4) : name;
}

export class CareerCatalog {
    constructor(bytes) {
        this.finals = new Array(6).fill(0);
        this.goals = [];
        this.shops = [];
        this.smsNames = new Map();
        this.partGates = [];
        this.dealerGates = new Map();
        this.dealerModels = [];
        const top = findChunk(bytes, 0, bytes.length, 0, 0x80034a10);
        if (top.count === 0) fail("Ana kariyer verisi bulunamadı.");
        const chunks = new Map();
        for (let at = top.offset; at < top.offset + top.count;) {
            const next = chunkEnd(bytes, at, top.offset + top.count);
            const id = u32(bytes, at);
            if (chunks.has(id)) fail("Kariyer tablosu yineleniyor.");
            chunks.set(id, { offset: at + 8, count: next - at - 8 });
            at = next;
        }
        const strings = table(chunks, 0x34a1d, 1);
        const hashes = new Set();
        const sms = table(chunks, 0x34a17, 20);
        for (let at = sms.offset; at < sms.offset + sms.count; at += 20) {
            const name = stringAt(bytes, strings, u16(bytes, at));
            const hash = gameHash(name);
            if (hash === 0 || this.smsNames.has(hash)) fail("SMS tanımı doğrulanamadı.");
            this.smsNames.set(hash, name);
        }
        const events = table(chunks, 0x34a11, 0x88);
        for (let at = events.offset; at < events.offset + events.count; at += 0x88) {
            const hash = u32(bytes, at + 8), stage = bytes[at + 0x37], kind = bytes[at + 0x34];
            if (hash === 0 || hashes.has(hash) || stage > 5 || kind > 3) fail("Kariyer etkinliği doğrulanamadı.");
            hashes.add(hash);
            this.goals.push({ hash, stage, kind, special: bytes[at + 0x0d] === 1, name: stringAt(bytes, strings, u16(bytes, at)) });
        }
        const stages = table(chunks, 0x34a18, 0x50);
        if (stages.count !== 6 * 0x50) fail("Altı aşamalı kariyer kataloğu gerekli.");
        for (let i = 0; i < 6; i++) {
            const at = stages.offset + i * 0x50, final = u32(bytes, at + 0x28);
            if (bytes[at] !== i || final !== 0 && !hashes.has(final)) fail("Aşama finali doğrulanamadı.");
            this.finals[i] = final;
        }
        const photos = table(chunks, 0x34a16, 0x40);
        for (let at = photos.offset; at < photos.offset + photos.count; at += 0x40) {
            const hash = u32(bytes, at + 0x20), stage = bytes[at + 0x25];
            if (hash === 0 || hashes.has(hash) || stage > 5) fail("Fotoğraf hedefi doğrulanamadı.");
            hashes.add(hash);
            this.goals.push({ hash, name: "Fotoğraf " + (this.goals.filter(g => g.kind === 4).length + 1), kind: 4, stage, special: false });
        }
        const shopData = table(chunks, 0x34a12, 0xa0);
        const types = ["", "Performans", "Gövde", "Boya", "Bayii", "Özel donanım"];
        for (let at = shopData.offset; at < shopData.offset + shopData.count; at += 0xa0) {
            const type = bytes[at + 0x50], gate = bytes[at + 0x9c], stage = bytes[at + 0x9d];
            if (type < 1 || type > 5) continue;
            const hash = u32(bytes, at + 0x38);
            if (hash === 0 || hashes.has(hash) || stage > 5 || gate > 4) fail("Dükkân koşulları doğrulanamadı.");
            hashes.add(hash);
            this.shops.push({ hash, stage, gate, requirement: u32(bytes, at + 0x74),
                name: types[type] + " · " + readFixedName(bytes, at + 0x40, 16), needsDiscovery: bytes[at + 0x51] !== 0 });
        }
        this.readAccessTables(bytes, chunks);
    }

    readAccessTables(data, chunks) {
        const cars = findCarTable(data);
        if (cars.count < 0x890) fail("Oyun dosyasındaki araç listesi eksik.");
        let car = cars.offset;
        while (car < cars.offset + 16 && data[car] === 0x11) car++;
        for (; car <= cars.offset + cars.count - 0x890; car += 0x890) this.dealerModels.push(u32(data, car + 0xd0));
        const dealers = table(chunks, 0x34a1f, 12);
        for (let at = dealers.offset; at < dealers.offset + dealers.count; at += 12)
            this.dealerGates.set(u32(data, at), [u32(data, at + 4), u32(data, at + 8)]);
        const parts = table(chunks, 0x34a1c, 0x28);
        for (let i = 0; i < parts.count / 0x28; i++) {
            const at = parts.offset + i * 0x28;
            if (u32(data, at) !== i + 1) fail("Kariyer parça sırası doğrulanamadı.");
            for (let level = 1; level <= 3; level++) {
                const offset = at + 4 + (level - 1) * 12, type = data[offset + 4];
                if (type > 6) fail("Kariyer parça koşulu doğrulanamadı.");
                this.partGates.push({ item: i + 1, level, type, requirement: u32(data, offset + 8) });
            }
        }
    }

    // --- Save side --------------------------------------------------------------------
    static saved(save) {
        if (!UndergroundSave.recognizes(save) || u32(save, 0xa175) > 6 || u32(save, COUNT_AT) > CAPACITY)
            fail("Kayıttaki kariyer etkinlikleri doğrulanamadı.");
        const events = new Map();
        for (let i = 0; i < u32(save, COUNT_AT); i++) {
            const at = EVENTS_AT + i * 8, hash = u32(save, at);
            if (hash === 0 || events.has(hash)) fail("Kayıtta eksik veya yinelenen etkinlik var.");
            events.set(hash, at);
        }
        return events;
    }
    static isComplete(save, events, hash) { const at = events.get(hash); return at !== undefined && save[at + 6] === 1; }
    static ensure(save, events, hash) {
        if (events.has(hash)) return events.get(hash);
        if (events.size >= CAPACITY) fail("Kayıtta yeni etkinlik için boş yer yok.");
        const at = EVENTS_AT + events.size * 8;
        save.fill(0, at, at + 8);
        put(save, at, hash);
        events.set(hash, at);
        put(save, COUNT_AT, events.size);
        return at;
    }
    static resultSlots(stage, kind) {
        const rel = kind === 1 ? 0x8c : kind === 2 ? 0x9c : 0, count = kind === 1 ? 4 : kind === 2 ? 10 : 35;
        const start = STAGE_AT + stage * STAGE_STRIDE + rel;
        return Array.from({ length: count }, (_, i) => start + i * 4);
    }
    static completeGoal(save, events, goal) {
        const at = CareerCatalog.ensure(save, events, goal.hash);
        save[at + 4] = goal.kind === 4 ? 2 : 1;
        save[at + 6] = 1;
        if (goal.kind === 4 || goal.kind === 0 || goal.kind === 3 && goal.special) return;
        const slots = CareerCatalog.resultSlots(goal.stage, goal.kind);
        if (slots.some(index => u32(save, index) === goal.hash)) return;
        const empty = slots.find(index => u32(save, index) === 0);
        if (empty !== undefined && empty !== 0) put(save, empty, goal.hash);
    }

    newlyDiscovered(before, after) {
        const old = CareerCatalog.saved(before), next = CareerCatalog.saved(after);
        return this.shops.filter(shop => {
            const a = old.get(shop.hash), b = next.get(shop.hash);
            return (a === undefined || before[a + 4] !== 1) && b !== undefined && after[b + 4] === 1;
        }).length;
    }
    eligibleShops(save) { return this.discoverable(save, CareerCatalog.saved(save)).length; }
    discoverable(save, events) {
        return this.shops.filter(shop => {
            const at = events.get(shop.hash);
            if (!shop.needsDiscovery || at !== undefined && save[at + 4] === 1) return false;
            return this.shopGate(save, events, shop, false) == null;
        });
    }
    discover(original, all = false) {
        const save = original.slice();
        const events = CareerCatalog.saved(save);
        const selected = all ? this.shops.filter(shop => shop.needsDiscovery) : this.discoverable(save, events);
        for (const shop of selected) save[CareerCatalog.ensure(save, events, shop.hash) + 4] = 1;
        return save;
    }
    complete(original, hash = null) {
        const save = original.slice();
        const events = CareerCatalog.saved(save);
        if (hash != null) {
            const matches = this.goals.filter(item => item.hash === hash);
            if (matches.length > 1) throw new Error("Sequence contains more than one matching element");
            const goal = matches[0];
            if (goal == null || goal.stage > u32(save, 0xa175)) fail("Bu etkinlik etkin kariyer aşamasına henüz ulaşmadı.");
            CareerCatalog.completeGoal(save, events, goal);
            return save;
        }
        for (const goal of this.goals) CareerCatalog.completeGoal(save, events, goal);
        for (let stage = 0; stage < 6; stage++) {
            if (this.finals[stage] !== 0 && !CareerCatalog.isComplete(save, events, this.finals[stage])) fail("Bir aşama finali doğrulanamadı.");
            const at = STAGE_AT + stage * STAGE_STRIDE + 0xfc;
            save[at] = 1;
            put(save, at + 1, stage);
        }
        put(save, 0xa175, 6);
        return this.discover(save);
    }

    // --- Access reports (CareerAccess.cs) ---------------------------------------------
    raceGate(save, stage, required, kind) {
        if (stage < 0 || stage >= 6) return "Bilinmeyen aşama koşulu";
        const actual = CareerCatalog.resultSlots(stage, kind).filter(at => u32(save, at) !== 0).length;
        const type = kind === 1 ? "URL" : kind === 2 ? "sponsor" : "yarış";
        return actual >= required ? null : "Aşama " + stage + " · " + actual + " / " + required + " " + type + " sonucu";
    }
    goalGate(save, events, hash) {
        if (hash === 0 || CareerCatalog.isComplete(save, events, hash)) return null;
        const goal = this.goals.find(item => item.hash === hash);
        return goal == null ? "Etkinlik " + hex8(hash) + " gerekli" : goal.name.replace(/_/g, " ") + " tamamlanmalı";
    }
    shopGate(save, events, shop, discovery) {
        if (u32(save, 0xa175) < shop.stage) return "Aşama " + shop.stage + " gerekli";
        if (shop.gate === 1) { const goal = this.goalGate(save, events, shop.requirement); if (goal != null) return goal; }
        if (shop.gate >= 2) {
            const results = this.raceGate(save, shop.stage, shop.requirement, shop.gate === 2 ? 2 : shop.gate === 3 ? 3 : 1);
            if (results != null) return results;
        }
        const record = events.get(shop.hash);
        return discovery && shop.needsDiscovery && (record === undefined || save[record + 4] !== 1) ? "Haritada keşfedilmeyi bekliyor" : null;
    }
    shopAccess(save) {
        const events = CareerCatalog.saved(save);
        return this.shops.map(shop => row(shop.name, this.shopGate(save, events, shop, true)));
    }
    enableDealerCatalogue(save) {
        const count = CareerCatalog.dealerCount(save);
        const offsets = [], models = new Set();
        for (let i = 0; i < count; i++) {
            const at = 0x24 + i * 0x18, index = u32(save, at + 0x14);
            if (index >= this.dealerModels.length || models.has(index) || u32(save, at + 4) === 0 || u32(save, at + 0x10) !== 1)
                fail("Bayi stok kaydı doğrulanamadı.");
            models.add(index);
            if (u32(save, at + 0x0c) === 0) offsets.push(at + 0x0c);
        }
        for (const offset of offsets) put(save, offset, 1);
        return offsets.length;
    }
    static dealerCount(save) {
        if (!UndergroundSave.recognizes(save) || u32(save, 0x4a4) > 48) fail("Bayi araç listesi doğrulanamadı.");
        return u32(save, 0x4a4);
    }
    dealerAccess(save, modelName) {
        const events = CareerCatalog.saved(save);
        const count = CareerCatalog.dealerCount(save);
        const rows = [];
        for (let i = 0; i < count; i++) {
            const index = u32(save, 0x24 + i * 0x18 + 0x14);
            if (index >= this.dealerModels.length) fail("Bayii aracı oyun kataloğunda bulunamadı.");
            const model = this.dealerModels[index];
            let reason = null;
            const gates = this.dealerGates.get(model);
            if (gates) {
                const first = this.goalGate(save, events, gates[0]), second = this.goalGate(save, events, gates[1]);
                reason = first === second ? first : "Bölgeye göre · " + (first ?? "Koşul tamam") + " / " + (second ?? "Koşul tamam");
            }
            if (u32(save, 0x24 + i * 0x18 + 0x0c) === 0) reason = "Stok listesinde devre dışı" + (reason == null ? "" : " · " + reason);
            rows.push(row(modelName(model), reason));
        }
        return rows;
    }
    partAccess(save) {
        const events = CareerCatalog.saved(save);
        return this.partGates.map(part => {
            let reason = null;
            if (part.type === 1) {
                const shop = this.shops.find(item => item.hash === part.requirement);
                reason = shop == null ? "Özel dükkân koşulu" : this.shopGate(save, events, shop, true);
            } else if (part.type >= 2 && part.type <= 4)
                reason = this.raceGate(save, part.requirement >>> 16, part.requirement & 0xffff, part.type === 2 ? 3 : part.type === 3 ? 2 : 1);
            return row("Parça grubu " + part.item + " · Seviye " + part.level, reason);
        });
    }
    static stageResults(save) {
        return Array.from({ length: 6 }, (_, stage) => {
            const count = kind => CareerCatalog.resultSlots(stage, kind).filter(at => u32(save, at) !== 0).length;
            return { name: stage === 0 ? "Giriş" : "Aşama " + stage,
                detail: count(3) + " yarış  ·  " + count(1) + " URL  ·  " + count(2) + " sponsor",
                available: save[STAGE_AT + stage * STAGE_STRIDE + 0xfc] !== 0 };
        });
    }
}

const row = (name, reason) => ({ name, detail: reason ?? "Koşullar karşılandı", available: reason == null });
const hex8 = value => value.toString(16).toUpperCase().padStart(8, "0");

// --- SMS inbox (SmsInbox.cs) --------------------------------------------------------
const SMS_START = 0xae9a, SMS_STRIDE = 20, SMS_CAPACITY = 256, SMS_COUNT_AT = 0xc29a, SMS_UNREAD_AT = 0xc29e;
const smsInvalid = () => new SaveError("SMS kayıtları ve sayaçları doğrulanamadı.");

// .NET TextInfo.ToTitleCase after lower-casing: the first letter of every word goes up.
function titleCase(text) {
    let out = "", start = true;
    for (const c of text) {
        const letter = /\p{L}/u.test(c);
        out += letter && start ? c.toUpperCase() : c;
        start = !(letter || /\p{N}/u.test(c) || c === "'");
    }
    return out;
}
const friendly = value => titleCase((value.toUpperCase().startsWith("SMS_") ? value.substring(4) : value).toLowerCase().replace(/_/g, " "));

export const SmsInbox = {
    read(data, names) {
        if (!UndergroundSave.recognizes(data)) throw smsInvalid();
        const count = u32(data, SMS_COUNT_AT);
        if (count > SMS_CAPACITY) throw smsInvalid();
        const messages = [];
        for (let i = 0; i < count; i++) {
            const at = SMS_START + i * SMS_STRIDE, hash = u32(data, at);
            if (hash === 0 || data[at + 4] > 1) throw smsInvalid();
            const name = names ? names.get(hash) : undefined, known = name !== undefined;
            const actioned = data[at + 6] === 1, read = data[at + 4] === 1;
            messages.push({ index: i, hash, key: known ? name : null, title: known ? friendly(name) : "Mesaj " + hex8(hash),
                read, actioned, editable: known && !actioned, unread: !read && !actioned });
        }
        return messages;
    },
    setRead(data, names, index, read) {
        const messages = SmsInbox.read(data, names);
        if (u32(data, SMS_UNREAD_AT) !== messages.filter(item => item.unread).length) throw smsInvalid();
        if (index != null && (index < 0 || index >= messages.length || !messages[index].editable))
            fail("Bu mesajın okundu durumu düzenlenemiyor.");
        const updated = data.slice();
        let unread = 0;
        for (const message of messages) {
            const change = message.editable && (index == null || message.index === index);
            const marked = change ? read : message.read;
            if (change) updated[SMS_START + message.index * SMS_STRIDE + 4] = marked ? 1 : 0;
            if (!marked && !message.actioned) unread++;
        }
        put(updated, SMS_UNREAD_AT, unread);
        return updated;
    }
};

// --- Language table (SmsLanguage.cs), from LANGUAGES\English.bin --------------------
export class SmsLanguage {
    constructor(data) {
        const invalid = () => new SaveError("Underground 2 dil tablosu okunamadı.");
        if (data.length < 28 || data.length > 4 * 1024 * 1024) throw invalid();
        if (u32(data, 0) !== 0x39000 || u32(data, 4) > data.length - 8) throw invalid();
        const end = 8 + i32(data, 4), count = i32(data, 12), index = i32(data, 16), text = i32(data, 20);
        if (count < 1 || index < 16 || text < index || text > end - 8 || count > Math.floor((text - index) / 8)) throw invalid();
        this.strings = new Map();
        for (let i = 0; i < count; i++) {
            const at = 8 + index + i * 8, hash = u32(data, at), offset = u32(data, at + 4);
            if (offset >= end - 8 - text) throw invalid();
            const start = 8 + text + offset;
            const stop = indexOfZero(data, start, end - start);
            if (stop < 0) throw invalid();
            this.strings.set(hash, decode(data, start, stop));
        }
    }
    lookup(key, suffix) {
        if (!key) return null;
        let value = this.strings.get(gameHash(key + suffix));
        if (value !== undefined) return value;
        value = this.strings.get(gameHash("SMS_" + key + suffix));
        return value !== undefined ? value : null;
    }
}
