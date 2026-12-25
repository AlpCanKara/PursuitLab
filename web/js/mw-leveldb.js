// Reads Chromium's LevelDB index of the browser's file system (where the browser version of
// Most Wanted keeps its saves) without changing it: port of NfsmwoLevelDb.cs and the index
// part of SaveScan in NfsmwoDesktop.cs. Files come in as a Map of file name -> bytes, so the
// page can hand over a folder the player picked.
import { SaveError } from "./ug2-save.js";

const broken = () => new SaveError("Tarayıcı veritabanı okunamadı.");
const utf8 = new TextDecoder("utf-8");

class Reader {
    constructor(data, at, end) { this.data = data; this.at = at; this.end = end; }
    byte() { if (this.at >= this.end) throw broken(); return this.data[this.at++]; }
    big() {
        let value = 0n;
        for (let shift = 0n; shift < 64n; shift += 7n) {
            const b = this.byte();
            value |= BigInt(b & 127) << shift;
            if ((b & 128) === 0) return value;
        }
        throw broken();
    }
    length() { const v = this.big(); if (v > 0x7fffffffn) throw broken(); return Number(v); }
    take(n) {
        if (n < 0 || n > this.end - this.at) throw broken();
        const out = this.data.slice(this.at, this.at + n);
        this.at += n;
        return out;
    }
    slice() { return this.take(this.length()); }
}

const u16 = (d, at) => d[at] | d[at + 1] << 8;
const u32 = (d, at) => (d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24) >>> 0;
const u64 = (d, at) => BigInt(u32(d, at)) | BigInt(u32(d, at + 4)) << 32n;

function* logRecords(data) {
    const block = 32768;
    let fragments = [];
    for (let at = 0; at + 7 <= data.length;) {
        const left = block - at % block;
        if (left < 7) { at += left; continue; }
        const length = u16(data, at + 4), type = data[at + 6];
        if (type === 0 && length === 0) { at += left; continue; }
        if (length > left - 7 || length > data.length - at - 7) return;
        if (type === 1) yield data.slice(at + 7, at + 7 + length);
        if (type === 2) fragments = [];
        if (type >= 2 && type <= 4) fragments.push(data.subarray(at + 7, at + 7 + length));
        if (type === 4) {
            const total = fragments.reduce((n, f) => n + f.length, 0), out = new Uint8Array(total);
            let o = 0;
            for (const f of fragments) { out.set(f, o); o += f.length; }
            yield out;
            fragments = [];
        }
        at += 7 + length;
    }
}

function readLittle(source, count) {
    let value = 0;
    for (let i = 0; i < count; i++) value += source.byte() * 2 ** (8 * i);
    if (value > 0x7fffffff) throw broken();
    return value;
}

function snappy(source) {
    const length = source.length();
    if (length > 64 * 1024 * 1024) throw broken();
    const output = new Uint8Array(length);
    let at = 0;
    while (source.at < source.end) {
        const tag = source.byte();
        const kind = tag & 3;
        let count = tag >> 2;
        if (kind === 0) {
            if (count >= 60) count = readLittle(source, count - 59);
            count += 1;
            if (count > output.length - at) throw broken();
            output.set(source.take(count), at);
            at += count;
            continue;
        }
        let distance;
        if (kind === 1) { count = 4 + (count & 7); distance = ((tag & 224) << 3) | source.byte(); }
        else { count++; distance = readLittle(source, kind === 2 ? 2 : 4); }
        if (distance <= 0 || distance > at || count > output.length - at) throw broken();
        for (let i = 0; i < count; i++, at++) output[at] = output[at - distance];
    }
    if (at !== output.length) throw broken();
    return output;
}

function readBlock(table, handle) {
    const offset = handle.length(), size = handle.length();
    if (size > table.length - offset - 5) throw broken();
    const reader = new Reader(table, offset, offset + size);
    const compression = table[offset + size];
    if (compression === 0) return reader.take(size);
    if (compression !== 1) throw new SaveError("Tanınmayan tarayıcı sıkıştırması.");
    return snappy(reader);
}

function* entries(block) {
    if (block.length < 4) throw broken();
    const restarts = u32(block, block.length - 4) | 0;
    if (restarts < 0 || restarts > Math.floor((block.length - 4) / 4)) throw broken();
    const reader = new Reader(block, 0, block.length - 4 - 4 * restarts);
    let previous = new Uint8Array(0);
    while (reader.at < reader.end) {
        const shared = reader.length(), suffix = reader.length(), valueLength = reader.length();
        if (shared > previous.length || suffix > reader.end - reader.at) throw broken();
        const key = new Uint8Array(shared + suffix);
        key.set(previous.subarray(0, shared));
        key.set(reader.take(suffix), shared);
        yield [key, reader.take(valueLength)];
        previous = key;
    }
}

function need(files, name) {
    const bytes = files.get(name);
    if (!bytes) throw new SaveError("Tarayıcı veritabanında " + name + " dosyası eksik.");
    return bytes;
}

// files: Map of file name -> Uint8Array for one LevelDB folder. Returns Map key -> value.
export function readLevelDb(files) {
    const records = new Map();
    const put = (key, sequence, value) => {
        const old = records.get(key);
        if (!old || sequence > old.sequence) records.set(key, { sequence, value });
    };
    const manifest = String.fromCharCode(...need(files, "CURRENT")).trim();
    if (!manifest.startsWith("MANIFEST-") || /[\\/:]/.test(manifest)) throw broken();

    const tables = new Set();
    let logNumber = 0n, previousLog = 0n;
    for (const edit of logRecords(need(files, manifest))) {
        const r = new Reader(edit, 0, edit.length);
        while (r.at < r.end) {
            switch (Number(r.big())) {
                case 1: r.slice(); break;
                case 2: logNumber = r.big(); break;
                case 3: case 4: r.big(); break;
                case 5: r.big(); r.slice(); break;
                case 6: r.big(); tables.delete(r.big()); break;
                case 7: r.big(); tables.add(r.big()); r.big(); r.slice(); r.slice(); break;
                case 9: previousLog = r.big(); break;
                default: throw new SaveError("Tanınmayan tarayıcı veritabanı biçimi.");
            }
        }
    }

    for (const table of tables) {
        const base = table.toString().padStart(6, "0");
        const bytes = files.get(base + ".ldb") ?? need(files, base + ".sst");
        if (bytes.length < 48 || u64(bytes, bytes.length - 8) !== 0xdb4775248b80fb57n) throw broken();
        const footer = new Reader(bytes, bytes.length - 48, bytes.length - 8);
        footer.big(); footer.big();
        const index = readBlock(bytes, footer);
        for (const [, pointer] of entries(index)) {
            const block = readBlock(bytes, new Reader(pointer, 0, pointer.length));
            for (const [key, value] of entries(block)) {
                if (key.length < 8) throw broken();
                const size = key.length - 8, tag = u64(key, size);
                put(utf8.decode(key.subarray(0, size)), tag >> 8n, (tag & 255n) === 1n ? value : null);
            }
        }
    }

    for (const [name, data] of files) {
        const m = /^(\d+)\.log$/i.exec(name);
        if (!m) continue;
        const number = BigInt(m[1]);
        if (number < logNumber && number !== previousLog) continue;
        for (const batch of logRecords(data)) {
            if (batch.length < 12) throw broken();
            const sequence = u64(batch, 0), count = u32(batch, 8);
            const r = new Reader(batch, 12, batch.length);
            for (let i = 0; i < count; i++) {
                const type = r.byte();
                if (type > 1) throw broken();
                const key = utf8.decode(r.slice());
                put(key, sequence + BigInt(i), type === 1 ? r.slice() : null);
            }
        }
    }

    const result = new Map();
    for (const [key, item] of records) if (item.value != null) result.set(key, item.value);
    return result;
}

function pickleString(bytes, state) {
    if (state.offset > bytes.length - 4) throw broken();
    const length = u32(bytes, state.offset) | 0;
    state.offset += 4;
    if (length < 0 || length > bytes.length - state.offset) throw broken();
    const text = utf8.decode(bytes.subarray(state.offset, state.offset + length));
    state.offset += (length + 3) & ~3;
    return text;
}

const SAVE_PATH = /^mw\/dosdevices\/c:\/users\/[^/]+\/Documents\/(?:(?:Most Wanted Online\/Saves\/(?<account>[^/]+)\/(?<mode>offline|online)\/)?NFS Most Wanted)\/(?:(?<folder>[^/]+)\/)?(?<name>[^/]+)$/i;
const BACKING = /^[0-9]+[\\/][0-9]+$/;
const hasExtension = name => { const base = name.split(/[\\/]/).pop(); const dot = base.lastIndexOf("."); return dot >= 0 && dot < base.length - 1; };

// The browser's "Paths" index -> the Most Wanted saves it names. Each result's file is the
// backing file's path relative to the folder above Paths (for example "48/00014845").
export function findSaves(index) {
    const items = new Map();
    for (const [key, bytes] of index) {
        if (!/^-?\d+$/.test(key.trim()) || BigInt(key.trim()) === 0n) continue;
        if (bytes.length < 28 || (u32(bytes, 0) | 0) !== bytes.length - 4) throw broken();
        const state = { offset: 12 };
        const parent = u64(bytes, 4);
        const dataPath = pickleString(bytes, state), name = pickleString(bytes, state);
        items.set(BigInt(key.trim()), { parent, dataPath, name });
    }
    const saves = [];
    for (const item of items.values()) {
        if (item.dataPath.length === 0 || !BACKING.test(item.dataPath)) continue;
        if (item.name.startsWith(".") || item.name.toLowerCase().endsWith(".bin")) continue;
        const parts = [item.name];
        let parentId = item.parent;
        while (parentId !== 0n && parts.length <= 24) {
            const parent = items.get(parentId);
            if (!parent || parent.dataPath.length !== 0) break;
            parts.push(parent.name);
            parentId = parent.parent;
        }
        if (parentId !== 0n) continue;
        parts.reverse();
        const path = parts.join("/");
        const match = SAVE_PATH.exec(path);
        if (!match) continue;
        const folder = match.groups.folder ?? "", name = match.groups.name;
        if (folder.length !== 0 && folder.toLowerCase() !== name.toLowerCase()) continue;
        if (folder.length === 0 && hasExtension(name)) continue;
        const mode = (match.groups.mode ?? "").toLowerCase();
        saves.push({ name, account: match.groups.account ?? "", mode: mode === "online" ? "Çevrimiçi" : mode === "offline" ? "Tek oyunculu" : "Yerel",
            file: item.dataPath.replace(/\\/g, "/"), path });
    }
    return saves;
}
