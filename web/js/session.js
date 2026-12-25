// Open editor sessions, so the library can show "Kayıt açık" / "Değişiklikler bekliyor" and
// "Oturuma dön" like the desktop launcher (WorkspaceShell.RefreshLibraryCards).
// A session lives as long as the browser tab: the summary is kept in sessionStorage, the save
// itself (with the prepared, unsaved changes) in this browser's IndexedDB.
import { settings } from "./store.js";

const key = game => "pursuit-lab-session-" + game;
const timers = new Map();
let latest = new Map();

export function summary(game) {
    try { return JSON.parse(sessionStorage.getItem(key(game)) || "null"); } catch { return null; }
}

// info: { profile, pending }; data: whatever the editor needs to rebuild the session.
export function remember(game, info, data) {
    try { sessionStorage.setItem(key(game), JSON.stringify(info)); } catch { /* private window */ }
    latest.set(game, data);
    clearTimeout(timers.get(game));
    timers.set(game, setTimeout(() => flush(game), 400));
}

export function flush(game) {
    clearTimeout(timers.get(game)); timers.delete(game);
    if (!latest.has(game)) return;
    const data = latest.get(game); latest.delete(game);
    settings.put(key(game), data);
}

export function forget(game) {
    try { sessionStorage.removeItem(key(game)); } catch { /* none */ }
    latest.delete(game); clearTimeout(timers.get(game));
    settings.put(key(game), null);
}

// The saved session, only while this tab's session is still open.
export async function restore(game) {
    if (!summary(game)) return null;
    return (await settings.get(key(game))) ?? null;
}

// Going back to the library keeps the session, so the editor need not warn about leaving.
export function watchLibraryLinks(game, onLeave) {
    let leaving = false;
    document.addEventListener("click", e => {
        const link = e.target.closest && e.target.closest("a[href]");
        if (link && /(^|\/)index\.html$/.test(new URL(link.href, location.href).pathname)) { leaving = true; flush(game); onLeave?.(); }
    }, true);
    addEventListener("pagehide", () => flush(game));
    return () => leaving;
}
