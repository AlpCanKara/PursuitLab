// Browser-side storage for Pursuit Lab: the player's game files (kept so they are picked
// once) and backups of every save before it is overwritten. Everything stays in this
// browser (IndexedDB); nothing is uploaded anywhere.
const DB = "pursuit-lab", VERSION = 1;
let opening = null;

function open() {
    if (opening) return opening;
    // Some browsers (private windows, locked profiles) never answer: give up after 4 s so the
    // page still works, just without remembered files and backups.
    opening = new Promise((resolve, reject) => {
        setTimeout(() => reject(new Error("Tarayıcı deposu açılamadı.")), 4000);
        const request = indexedDB.open(DB, VERSION);
        request.onupgradeneeded = () => {
            const db = request.result;
            if (!db.objectStoreNames.contains("files")) db.createObjectStore("files");
            if (!db.objectStoreNames.contains("backups")) db.createObjectStore("backups", { keyPath: "id", autoIncrement: true });
            if (!db.objectStoreNames.contains("settings")) db.createObjectStore("settings");
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
    return opening;
}
async function run(store, mode, work) {
    const db = await open();
    return new Promise((resolve, reject) => {
        const tx = db.transaction(store, mode);
        const request = work(tx.objectStore(store));
        tx.oncomplete = () => resolve(request ? request.result : undefined);
        tx.onerror = () => reject(tx.error);
        tx.onabort = () => reject(tx.error);
    });
}

export const files = {
    get: name => run("files", "readonly", s => s.get(name)).catch(() => undefined),
    put: (name, value) => run("files", "readwrite", s => s.put(value, name)),
    remove: name => run("files", "readwrite", s => s.delete(name))
};
export const settings = {
    get: name => run("settings", "readonly", s => s.get(name)).catch(() => undefined),
    put: (name, value) => run("settings", "readwrite", s => s.put(value, name)).catch(() => {})
};
export const backups = {
    add: async entry => {
        const id = await run("backups", "readwrite", s => s.add(Object.assign({ date: Date.now() }, entry)));
        let keep = 50; try { keep = Math.max(1, Math.min(500, Number(JSON.parse(localStorage.getItem("pursuit-lab-preferences") || "{}").backupKeep) || 50)); } catch {}
        const list = (await backups.list()).filter(b => b.game === entry.game && b.name === entry.name);
        for (const old of list.slice(keep)) await backups.remove(old.id);
        return id;
    },
    list: async game => ((await run("backups", "readonly", s => s.getAll()).catch(() => [])) ?? []).filter(b => !game || b.game === game).sort((a, b) => b.date - a.date),
    remove: id => run("backups", "readwrite", s => s.delete(id))
};
