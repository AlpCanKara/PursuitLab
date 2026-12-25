import { locale, currentLanguage } from "./i18n.js";
// Small DOM helpers shared by the Pursuit Lab pages: elements, icons, fields, dialogs.
export const tr = new Intl.NumberFormat(locale());
export const formatNumber = value => tr.format(value);

export function h(tag, attrs = {}, ...children) {
    const node = document.createElement(tag);
    for (const [key, value] of Object.entries(attrs ?? {})) {
        if (value == null || value === false) continue;
        if (key === "class") node.className = value;
        else if (key === "style" && typeof value === "object") Object.assign(node.style, value);
        else if (key.startsWith("on") && typeof value === "function") node.addEventListener(key.slice(2), value);
        else if (key === "html") node.innerHTML = value;
        else if (value === true) node.setAttribute(key, "");
        else node.setAttribute(key, value);
    }
    append(node, children);
    return node;
}
function append(node, children) {
    for (const child of children.flat(Infinity)) {
        if (child == null || child === false) continue;
        node.append(child instanceof Node ? child : document.createTextNode(String(child)));
    }
}
// Preserve the user's place through the editors' normal DOM rebuilds.
export function clear(node, ...children) {
    const connected = node.isConnected;
    const focus = connected && node.contains(document.activeElement) ? document.activeElement : null;
    const path = [];
    if (focus) for (let current = focus; current && current !== node; current = current.parentElement)
        path.unshift(Array.prototype.indexOf.call(current.parentElement.children, current));
    let selection = null;
    if (focus && typeof focus.selectionStart === "number") selection = [focus.selectionStart, focus.selectionEnd, focus.selectionDirection];
    const scrolls = connected ? Array.from(node.querySelectorAll(".list, .mw-timeline")).map(n => [n.scrollTop, n.scrollLeft]) : [];
    const typing = focus && focus.matches('input[type="text"], textarea, [contenteditable="true"]');
    const before = connected && !typing && !pageChanging && motionEnabled() ? captureMotion(node) : null;
    node.replaceChildren(); append(node, children);
    if (connected) {
        Array.from(node.querySelectorAll(".list, .mw-timeline")).forEach((n, i) => { if (scrolls[i]) { n.scrollTop = scrolls[i][0]; n.scrollLeft = scrolls[i][1]; } });
        if (focus && path.length && !pageChanging) {
            const next = path.reduce((parent, index) => parent && parent.children[index], node);
            if (next && next.tagName === focus.tagName && next.getAttribute("aria-label") === focus.getAttribute("aria-label")) {
                next.focus({ preventScroll: true });
                if (selection && next.setSelectionRange) try { next.setSelectionRange(...selection); } catch {}
            }
        }
    }
    if (before) playMotion(node, before);
    return node;
}
let pageChanging = false;

// The desktop app's own game icons (assets/ug2-icons, shared/most-wanted/*-art). Each page
// registers the folders it uses; icon(name) is an <img> of that art, or nothing when the
// name has no picture (the desktop app shows such buttons with text only).
const ART = new Map();
export function registerArt(folder, names) { for (const name of names) if (!ART.has(name)) ART.set(name, new URL(name + ".png", folder).href); }
// The games' pictures are not in the public source. Where one cannot be loaded, buttons show
// their text alone, icons elsewhere become Pursuit Lab's two slanted bars, and portraits go.
const MARK = "data:image/svg+xml," + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" fill="#98a1b3"><path d="M40 20h20L38 80H18z"/><path d="M68 20h14L60 80H46z" opacity=".45"/></svg>');
document.addEventListener("error", event => {
    const image = event.target;
    if (!(image instanceof HTMLImageElement)) return;
    if (image.classList.contains("art") && !image.closest(".btn, .tab") && image.src !== MARK) image.src = MARK; else image.remove();
}, true);
export const artUrl = name => ART.get(name) ?? null;
// Lets a page call a picture by the role it plays ("save", "export") as the desktop app does.
export function aliasArt(map) { for (const [alias, name] of Object.entries(map)) if (ART.has(name)) ART.set(alias, ART.get(name)); }
// The gear on the Ayarlar button (the desktop app draws a gear glyph there).
// An even eight-tooth gear with a round hole, built from geometry so every tooth is identical
// and the glyph sits exactly in the middle of its box.
function gearPath() {
    const c = 12, outer = 10.6, root = 8.1, teeth = 8, hole = 3.4, step = 2 * Math.PI / teeth;
    const at = (r, a) => (c + r * Math.cos(a)).toFixed(2) + " " + (c + r * Math.sin(a)).toFixed(2);
    const points = [];
    for (let i = 0; i < teeth; i++) {
        const a = i * step - Math.PI / 2;
        points.push(at(root, a - step * 0.30), at(outer, a - step * 0.17), at(outer, a + step * 0.17), at(root, a + step * 0.30));
    }
    return "M" + points.join(" L") + " Z M" + (c + hole) + " " + c + " a" + hole + " " + hole + " 0 1 0 " + (-2 * hole) + " 0 a" + hole + " " + hole + " 0 1 0 " + (2 * hole) + " 0 Z";
}
export function gear() {
    return h("span", { class: "gear", "aria-hidden": "true", html: `<svg viewBox="0 0 24 24" width="18" height="18"><path fill="currentColor" fill-rule="evenodd" d="${gearPath()}"/></svg>` });
}
export function icon(name, size = 20) {
    const url = ART.get(name);
    if (!url) return null;
    const img = h("img", { class: "art", alt: "", width: size, height: size, draggable: "false", style: { width: size + "px", height: size + "px" } });
    nativeIcon(url, size).then(src => { img.src = src; }, () => { img.src = url; });
    return img;
}
// PursuitUi.CreateNativeIcon in the browser: crop to the drawn part, fit it into a square
// with a 1 px margin, and turn it into the light grey the desktop app uses on its asphalt.
const iconCache = new Map();
function nativeIcon(url, size) {
    const scale = Math.max(1, Math.round(window.devicePixelRatio || 1));
    const key = url + ":" + size + ":" + scale;
    if (!iconCache.has(key)) iconCache.set(key, new Promise((resolve, reject) => {
        const source = new Image();
        source.onload = () => {
            const read = document.createElement("canvas");
            read.width = source.naturalWidth; read.height = source.naturalHeight;
            const rc = read.getContext("2d", { willReadFrequently: true });
            rc.drawImage(source, 0, 0);
            const data = rc.getImageData(0, 0, read.width, read.height).data;
            let left = read.width, top = read.height, right = 0, bottom = 0;
            for (let y = 0; y < read.height; y++) for (let x = 0; x < read.width; x++)
                if (data[(y * read.width + x) * 4 + 3] >= 32) { left = Math.min(left, x); top = Math.min(top, y); right = Math.max(right, x + 1); bottom = Math.max(bottom, y + 1); }
            if (right <= left || bottom <= top) return reject(new Error("empty icon"));
            const px = size * scale, cw = right - left, ch = bottom - top, f = (px - 2 * scale) / Math.max(cw, ch);
            const w = Math.max(1, Math.round(cw * f)), hgt = Math.max(1, Math.round(ch * f));
            const out = document.createElement("canvas");
            out.width = out.height = px;
            const oc = out.getContext("2d", { willReadFrequently: true });
            oc.imageSmoothingQuality = "high";
            oc.drawImage(source, left, top, cw, ch, Math.floor((px - w) / 2), Math.floor((px - hgt) / 2), w, hgt);
            const image = oc.getImageData(0, 0, px, px), p = image.data;
            for (let i = 0; i < p.length; i += 4) {
                if (p[i + 3] === 0) continue;
                const tone = 188 + Math.floor(((77 * p[i] + 150 * p[i + 1] + 29 * p[i + 2] + 128) >> 8) * 67 / 255);
                p[i] = p[i + 1] = p[i + 2] = tone;
                p[i + 3] = Math.min(255, Math.floor(p[i + 3] * 6 / 5));
            }
            oc.putImageData(image, 0, 0);
            resolve(out.toDataURL());
        };
        source.onerror = reject;
        source.src = url;
    }));
    return iconCache.get(key);
}
// The header wordmark, drawn exactly as HeaderWordmark (PursuitHeader.cs) does: the "PL"
// letters, the police-blue stripe through them, then PURSUIT LAB in the display face.
export function wordmark() {
    return h("span", { class: "wordmark", "aria-label": "Pursuit Lab", html:
        `<svg viewBox="0 0 64 48" width="64" height="48" aria-hidden="true">` +
        `<polygon fill="var(--text)" points="15,12 42,12 32,28 21,28 16,36 6,36 17,20 28,20 30,17 12,17"/>` +
        `<polygon fill="var(--text)" points="45,12 55,12 43,31 61,31 57,36 30,36"/>` +
        `<polygon fill="var(--police-blue)" points="6,26 52,22 49,26 3,30"/></svg><b>PURSUIT LAB</b>` });
}

export function button(text, onClick, { primary = false, icon: name = null, small = false, title = null, ghost = false } = {}) {
    return h("button", { type: "button", class: "btn" + (primary ? " primary" : "") + (small ? " small" : "") + (ghost ? " ghost" : ""),
        title: title ?? text, "aria-label": text, onclick: onClick }, name ? icon(name, small ? 18 : 20) : null, h("span", {}, text));
}

// Ayarlar: accent colour (the desktop app's five), kept in this browser.
export const ACCENTS = [
    { name: "Polis mavisi", fill: "#2a68ff", lit: "#6092ff", dim: "#182858" },
    { name: "Siren kırmızısı", fill: "#de3840", lit: "#ff7074", dim: "#4e181e" },
    { name: "Most Wanted turuncusu", fill: "#e87418", lit: "#ff9e4e", dim: "#522a0e" },
    { name: "Nitro yeşili", fill: "#1ca068", lit: "#4ed296", dim: "#0e3a28" },
    { name: "Neon mor", fill: "#7c50f6", lit: "#a686ff", dim: "#2e1e5e" }];
export function applyAccent(index) {
    const a = ACCENTS[index] ?? ACCENTS[0], root = document.documentElement.style;
    root.setProperty("--accent", a.fill); root.setProperty("--accent-lit", a.lit); root.setProperty("--accent-dim", a.dim);
    try { localStorage.setItem("pursuit-lab-accent", String(ACCENTS.indexOf(a))); } catch { /* private window */ }
}
export function restoreAccent() { let i = 0; try { i = Number(localStorage.getItem("pursuit-lab-accent") ?? 0); } catch { /* none */ } applyAccent(i); }
export function preferences() {
    try { return Object.assign({ motion: true, confirmSave: false, intro: true, backupKeep: 50, health: true, garageDiagnostics: true, autoRefresh: true, language: "en" }, JSON.parse(localStorage.getItem("pursuit-lab-preferences") || "{}")); }
    catch { return { motion: true, confirmSave: false, intro: true, backupKeep: 50, health: true, garageDiagnostics: true, autoRefresh: true, language: "en" }; }
}
function setPreference(key, value) {
    const p = preferences(); p[key] = value;
    if (key !== "language") {
        try { if (!("language" in JSON.parse(localStorage.getItem("pursuit-lab-preferences") || "{}"))) delete p.language; } catch {}
    }
    try { localStorage.setItem("pursuit-lab-preferences", JSON.stringify(p)); } catch {}
    document.documentElement.classList.toggle("motion-off", !p.motion);
    if (key === "motion" && !value) document.getAnimations().forEach(a => a.cancel());
    document.documentElement.classList.toggle("health-off", !p.health);
    document.documentElement.classList.toggle("diagnostics-off", !p.garageDiagnostics);
}
export function showIntro() {
    const p = preferences(); document.documentElement.classList.toggle("motion-off", !p.motion); document.documentElement.classList.toggle("health-off", !p.health); document.documentElement.classList.toggle("diagnostics-off", !p.garageDiagnostics);
    if (motionEnabled()) {
        let introDelay = 0;
        try { if (p.intro && !sessionStorage.getItem('pursuit-intro')) introDelay = 650; } catch {}
        try { if (sessionStorage.getItem('pursuit-fade-in')) { sessionStorage.removeItem('pursuit-fade-in'); animateMotion(document.body, [{opacity:0},{opacity:1}], {duration:280,easing:motionEase}); } } catch {}
        document.querySelectorAll('.library .banner, .library .gamecard').forEach((node, i) => {
            animateMotion(node, [{opacity:0,transform:'translateY(10px)'},{opacity:1,transform:'none'}], {duration:320,delay:introDelay+i*45,easing:motionEase,fill:'backwards'});
        });
    }
    if (!p.intro || !p.motion || matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    try { if (sessionStorage.getItem("pursuit-intro")) return; sessionStorage.setItem("pursuit-intro", "1"); } catch { return; }
    const cover = h("div", { class: "intro-cover", "aria-hidden": "true" }, h("div", { class: "intro-art" }, h("img", { src: "../shared/most-wanted/brand-art/pursuit-lab-intro.png", alt: "" })), h("div", { class: "intro-line" }), h("div", { class: "intro-tagline" }, "KARİYERİN. KONTROL SENDE."));
    document.body.append(cover); setTimeout(() => cover.remove(), 1000);
}
export function motionEnabled() {
    return preferences().motion && !document.hidden && !matchMedia("(prefers-reduced-motion: reduce)").matches;
}
const motionEase = "cubic-bezier(.2,.7,.2,1)";
matchMedia("(prefers-reduced-motion: reduce)").addEventListener("change", e => { if (e.matches) document.getAnimations().forEach(a => a.cancel()); });
function animateMotion(node, frames, options) {
    node.style.willChange = "transform, opacity";
    const animation = node.animate(frames, options);
    animation.finished.then(() => { node.style.willChange = ""; }, () => { node.style.willChange = ""; });
    return animation;
}
// Snapshot only visible rows; capped work keeps long lists responsive.
function motionLists(root) {
    return (root.matches(".list") ? [root] : []).concat(Array.from(root.querySelectorAll(".list"))).slice(0, 4);
}
function rowKey(row) { return (row.getAttribute("data-motion-key") || row.getAttribute("aria-label") || row.textContent.trim()).slice(0, 160); }
function visibleRect(node) {
    const r = node.getBoundingClientRect();
    return r.width && r.height && r.bottom > 0 && r.top < innerHeight ? r : null;
}
function captureMotion(root) {
    const lists = motionLists(root).map(list => {
        const seen = new Map();
        const bounds = list.getBoundingClientRect();
        return Array.from(list.children).slice(0, 40).map(row => {
            const key = rowKey(row), count = seen.get(key) || 0; seen.set(key, count + 1);
            const rect = visibleRect(row);
            return rect && rect.bottom > bounds.top && rect.top < bounds.bottom ? { key: key + "\u0000" + count, rect, copy: row.cloneNode(true) } : null;
        }).filter(Boolean);
    });
    const choices = Array.from(root.querySelectorAll('.list [aria-selected="true"], .mw-heat .on, .mw-timeline .selected i')).map(visibleRect).filter(Boolean);
    const meters = Array.from(root.querySelectorAll('.mw-meter')).map(m => Array.from(m.children, n => n.classList.contains('on')));
    const rival = root.querySelector('.mw-rival-name');
    return { lists, choices, meters, rival: rival && rival.textContent };
}
function floatingCopy(copy, rect) {
    Object.assign(copy.style, {position:"fixed",left:rect.left+"px",top:rect.top+"px",width:rect.width+"px",height:rect.height+"px",margin:"0",zIndex:"40",pointerEvents:"none",overflow:"hidden"});
    copy.setAttribute("aria-hidden", "true"); document.body.append(copy);
    return copy;
}
function playMotion(root, before) {
    motionLists(root).forEach((list, listIndex) => {
        const old = before.lists[listIndex]; if (!old) return;
        const byKey = new Map(old.map(item => [item.key, item]));
        const seen = new Map();
        Array.from(list.children).slice(0, 40).forEach(row => {
            const key = rowKey(row), count = seen.get(key) || 0; seen.set(key, count + 1);
            const id = key + "\u0000" + count, previous = byKey.get(id), rect = visibleRect(row);
            if (!rect) return;
            if (previous) {
                byKey.delete(id);
                const dx = previous.rect.left - rect.left, dy = previous.rect.top - rect.top;
                if (Math.abs(dx) > 1 || Math.abs(dy) > 1) animateMotion(row, [{transform:`translate(${dx}px,${dy}px)`},{transform:"none"}], {duration:280,easing:motionEase});
            } else animateMotion(row, [{opacity:0,transform:"scaleY(.85)"},{opacity:1,transform:"none"}], {duration:220,easing:motionEase});
        });
        byKey.forEach(item => {
            const ghost = floatingCopy(h("div", {class:"list motion-row-ghost"}, item.copy), item.rect);
            animateMotion(ghost, [{opacity:1,transform:"scaleY(1)"},{opacity:0,transform:"scaleY(.8)"}], {duration:200,easing:motionEase}).finished.then(() => ghost.remove(), () => ghost.remove());
        });
    });
    const choices = Array.from(root.querySelectorAll('.list [aria-selected="true"], .mw-heat .on, .mw-timeline .selected i')).map(visibleRect).filter(Boolean);
    choices.forEach((rect, i) => {
        const old = before.choices[i]; if (!old || Math.abs(old.left-rect.left)+Math.abs(old.top-rect.top) < 2) return;
        const marker = floatingCopy(h('div', {class:'motion-selection'}), rect);
        animateMotion(marker, [{opacity:.7,transform:`translate(${old.left-rect.left}px,${old.top-rect.top}px) scale(${old.width/rect.width},${old.height/rect.height})`},
        {opacity:0,transform:'none'}], {duration:320,easing:'cubic-bezier(.22,1.15,.36,1)'}).finished.then(() => marker.remove(), () => marker.remove());
    });
    Array.from(root.querySelectorAll('.mw-meter')).forEach((meter, i) => {
        const previous = before.meters[i]; if (!previous) return;
        Array.from(meter.children).forEach((part, n) => {
            if (part.classList.contains('on') && !previous[n]) animateMotion(part, [{opacity:0,transform:'scaleX(0)'},{opacity:1,transform:'scaleX(1)'}], {duration:240,delay:Math.min(n*15,120),easing:motionEase,fill:'backwards'});
        });
    });
    const rival = root.querySelector('.mw-rival-name');
    if (rival && rival.textContent !== before.rival) animateHero(root);
}
function animateHero(root) {
    const elements = root.querySelectorAll('.mw-hero-portrait, .mw-rival-portrait, .mw-rank, .mw-rival-name, .mw-defeated');
    elements.forEach(el => {
        const stamp = el.classList.contains('mw-defeated'), opacity = getComputedStyle(el).opacity;
        animateMotion(el, stamp ? [{opacity:0,transform:'scale(1.18)'},{opacity,transform:'scale(.98)',offset:.75},{opacity,transform:'none'}] : [{opacity:0,transform:'translateX(12px)'},{opacity,transform:'none'}], {duration:stamp?360:300,easing:motionEase});
    });
}
export function moveUnderline(line, button) {
    if (!button) { line.style.width = "0"; return; }
    const old = line.getBoundingClientRect();
    line.getAnimations().forEach(a => a.cancel());
    Object.assign(line.style, { left: button.offsetLeft + "px", top: (button.offsetTop + button.offsetHeight) + "px", width: button.offsetWidth + "px" });
    const next = line.getBoundingClientRect();
    if (motionEnabled() && old.width && next.width && (old.left !== next.left || old.width !== next.width))
        animateMotion(line, [{ transformOrigin:"left center", transform:`translateX(${old.left-next.left}px) scaleX(${old.width/next.width})` }, { transformOrigin:"left center", transform:"none" }], { duration:360, easing:"cubic-bezier(.22,1.35,.36,1)" });
}
let pageSnapshot = null;
export function transitionPage(page, change, direction = 1) {
    if (!motionEnabled()) { change(); return; }
    if (pageSnapshot) { pageSnapshot.getAnimations().forEach(a => a.cancel()); pageSnapshot.remove(); pageSnapshot = null; }
    page.getAnimations().forEach(a => a.cancel());
    const old = page.cloneNode(true), r = page.getBoundingClientRect();
    Object.assign(old.style, {position:"fixed",left:r.left+"px",top:r.top+"px",width:r.width+"px",height:r.height+"px",margin:"0",zIndex:"20",pointerEvents:"none",overflow:"hidden"});
    old.setAttribute("aria-hidden", "true");
    document.body.append(old); pageSnapshot = old; old.scrollTop = page.scrollTop;
    pageChanging = true; try { change(); } finally { pageChanging = false; }
    animateMotion(page, [{opacity:0,transform:`translateX(${direction*12}px)`},{opacity:1,transform:"none"}], {duration:300,easing:motionEase});
    animateMotion(old, [{opacity:1},{opacity:0}], {duration:240,easing:motionEase}).finished.then(() => { old.remove(); if (pageSnapshot === old) pageSnapshot = null; }, () => { old.remove(); if (pageSnapshot === old) pageSnapshot = null; });
    animateHero(page);
    Array.from(page.querySelectorAll(".card")).slice(0, 6).forEach((card, i) => {
        animateMotion(card, [{opacity:0,transform:"translateY(6px)"},{opacity:1,transform:"none"}], {duration:200,delay:120+i*18,easing:motionEase,fill:"backwards"});
    });
}
export function countNumbers(before, page) {
    if (pageChanging || !motionEnabled() || (document.activeElement && document.activeElement.matches('input[type="text"], textarea, [contenteditable="true"]'))) return;
    const nodes = page.querySelectorAll(".mw-stat strong, .profile-strip strong, .mw-metric strong");
    nodes.forEach((node, i) => {
        const run = (node._countRun || 0) + 1; node._countRun = run;
        const target = node.firstChild && node.firstChild.nodeType === Node.TEXT_NODE ? node.firstChild : null;
        if (!target) return;
        const text = target.nodeValue, match = text.match(/^([\d.]+)(\s*(?:\$|\/\s*[\d.]+)?)$/), start = before[i];
        if (!match || start == null) return;
        const end = Number(match[1].replaceAll(".", "")); if (!Number.isFinite(start) || start === end) return;
        animateMotion(node, [{opacity:.6,transform:"translateY(4px)"},{opacity:1,transform:"none"}], {duration:350,easing:motionEase});
        const begin = performance.now();
        function frame(now) {
            if (!node.isConnected || node._countRun !== run || !motionEnabled()) { if (node.isConnected) target.nodeValue = text; return; }
            const t = Math.min(1, (now - begin) / 350), value = Math.round(start + (end - start) * (1 - Math.pow(1 - t, 3)));
            target.nodeValue = formatNumber(value) + match[2]; if (t < 1) requestAnimationFrame(frame);
        }
        requestAnimationFrame(frame);
    });
}
export function captureNumbers(page) {
    return Array.from(page.querySelectorAll(".mw-stat strong, .profile-strip strong, .mw-metric strong"), n => {
        const value = n.firstChild && n.firstChild.nodeType === Node.TEXT_NODE ? n.firstChild.nodeValue : "";
        const m = value.match(/^([\d.]+)(?:\s*(?:\$|\/\s*[\d.]+)?)$/); return m ? Number(m[1].replaceAll(".", "")) : null;
    });
}
document.addEventListener("click", e => {
    const link = e.target.closest("a[href]");
    if (!link || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey || link.target || !preferences().motion || matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    const dest = new URL(link.href, location.href);
    if (dest.origin !== location.origin || !/\/(?:index|mw|ug2)\.html$/.test(dest.pathname) || dest.pathname === location.pathname) return;
    const game = /\/(mw|ug2)\.html$/.exec(dest.pathname) || /\/(mw|ug2)\.html$/.exec(location.pathname);
    if (game) {
        try { sessionStorage.setItem('pursuit-transition-game', game[1]); } catch {}
        document.querySelectorAll('.gamecard h2').forEach(n => n.style.viewTransitionName = 'none');
        const title = link.closest('.gamecard')?.querySelector('h2');
        if (title) title.style.viewTransitionName = 'game-title';
    }
    // Same-origin cross-document View Transitions navigate normally; older browsers fade.
    if ('onpageswap' in window && CSS.supports('view-transition-name', 'game-title')) return;
    try { sessionStorage.setItem("pursuit-fade-in", "1"); } catch {}
    e.preventDefault(); document.body.classList.add("dissolve-out"); setTimeout(() => { location.href = dest.href; }, 280);
});
// Language picker for the Most Wanted page (the desktop offers it only there).
const LANGUAGES = ["tr", "en", "es"], LANGUAGE_NAMES = ["Türkçe", "English", "Español"];
// The page is translated in place, so a new language needs a reload. The open save comes back
// through the session (session.js), so unsaved changes survive it.
function useLanguage(code) {
    setPreference("language", code);
    if (code === currentLanguage()) return;
    window.pursuitLab?.allowReload?.();
    location.reload();
}
function languageSection() {
    const selected = choice(LANGUAGE_NAMES, { label: "Dil", onChange: () => { apply.disabled = LANGUAGES[Number(selected.value)] === currentLanguage(); } });
    selected.setAttribute("translate", "no");
    selected.value = String(Math.max(0, LANGUAGES.indexOf(currentLanguage())));
    const apply = button("Dili uygula", () => useLanguage(LANGUAGES[Number(selected.value)]));
    apply.disabled = true;
    return [h("div", { class: "label" }, "Dil"), h("div", { class: "row" }, selected, apply), h("div", { class: "divider" })];
}
// First visit to any page: pick the language once (English is preselected).
export function askLanguageOnce() {
    let chosen = false;
    try { chosen = "language" in JSON.parse(localStorage.getItem("pursuit-lab-preferences") || "{}"); } catch { chosen = true; }
    if (chosen) return;
    const selector = choice(LANGUAGE_NAMES, { label: "Dil / Language / Idioma" });
    selector.setAttribute("translate", "no");
    selector.value = "1";
    panel({ title: "Language / Dil / Idioma", content: [selector], actions: [
        { text: "OK", primary: true, onClick: () => useLanguage(LANGUAGES[Number(selector.value)]) }] })
        .done.then(() => { try { if (!("language" in JSON.parse(localStorage.getItem("pursuit-lab-preferences") || "{}"))) setPreference("language", currentLanguage()); } catch {} });
}
export function openSettings() {
    const languageControls = languageSection();
    let current = 0; try { current = Number(localStorage.getItem("pursuit-lab-accent") ?? 0); } catch { /* none */ }
    const swatches = h("div", { class: "row" }, ACCENTS.map((a, i) => h("button", { type: "button", class: "swatch" + (i === current ? " on" : ""), title: a.name, "aria-label": a.name,
        style: { background: a.fill }, onclick: e => { applyAccent(i); swatches.querySelectorAll(".swatch").forEach(s => s.classList.remove("on")); e.currentTarget.classList.add("on"); label.textContent = a.name; } })));
    const label = h("div", { class: "help", style: { marginTop: "8px" } }, ACCENTS[current]?.name ?? ACCENTS[0].name);
    panel({ title: "Ayarlar", small: true, content: [...languageControls, h("div", { class: "label" }, "Vurgu rengi"), swatches,
        label, h("div", { class: "divider" }), h("div", {class:"settings-checks"}, checkBox("Animasyonlar", { checked: preferences().motion,
            onChange: v => setPreference("motion", v) }), checkBox("Kaydetmeden önce onay sor", { checked: preferences().confirmSave,
            onChange: v => setPreference("confirmSave", v) }), checkBox("Açılış ekranını göster", { checked: preferences().intro,
            onChange: v => setPreference("intro", v) }), checkBox("Kayıt sağlığını göster", { checked: preferences().health,
            onChange: v => setPreference("health", v) }), checkBox("Garajda teşhis göster", { checked: preferences().garageDiagnostics,
            onChange: v => setPreference("garageDiagnostics", v) }), checkBox("Değişen kaydı otomatik yenile", { checked: preferences().autoRefresh,
            onChange: v => setPreference("autoRefresh", v) })), h("div", { class: "label", style: { marginTop: "14px" } },
        "Tutulacak yedek sayısı"), numberField({ value: preferences().backupKeep, min: 1, max: 500, label: "Tutulacak yedek sayısı",
            onChange: v => setPreference("backupKeep", v) })],
        actions: [{ text: "Kapat", primary: true }] });
}
export function setButtonText(btn, text) {
    btn.querySelector("span").textContent = text;
    btn.setAttribute("aria-label", text);
    btn.title = text;
}

// Number box with its own -/+ (FieldFrame). onChange gets a clamped integer, or with decimals > 0
// a value rounded to that many digits (no grouping; "," and "." both read as the decimal point).
export function numberField({ value = 0, min = 0, max = 2147483647, step = 1, label = "", onChange = () => {}, compact = false, group = true, decimals = 0 } = {}) {
    const input = h("input", { type: "text", inputmode: decimals ? "decimal" : "numeric", "aria-label": label, autocomplete: "off" });
    const wrap = h("div", { class: "field number" + (compact ? " compact" : "") });
    const scale = 10 ** decimals;
    const show = v => { input.value = decimals ? v.toLocaleString(locale(), { minimumFractionDigits: decimals, maximumFractionDigits: decimals, useGrouping: false })
        : group ? formatNumber(v) : String(v); };
    let current = value;
    const commit = v => {
        const next = Math.max(min, Math.min(max, Math.round(v * scale) / scale));
        const changed = next !== current;
        current = next; show(next); wrap.classList.remove("invalid");
        if (changed) onChange(next);
    };
    const parse = () => {
        if (decimals) {
            const text = input.value.replace(/[\s\u00a0\u202f]/g, "").replace(",", ".");
            if (!/^-?\d+(\.\d*)?$/.test(text)) { wrap.classList.add("invalid"); return null; }
            return Number(text);
        }
        const text = input.value.replace(/[.,\s\u00a0\u202f]/g, "");
        if (!/^-?\d+$/.test(text)) { wrap.classList.add("invalid"); return null; }
        return Number(text);
    };
    input.addEventListener("change", () => { const v = parse(); if (v != null) commit(v); else show(current); });
    input.addEventListener("keydown", e => {
        if (e.key === "ArrowUp" || e.key === "ArrowDown") { e.preventDefault(); commit(current + (e.key === "ArrowUp" ? step : -step)); }
        if (e.key === "Enter") input.blur();
    });
    const minus = h("button", { type: "button", class: "step", "aria-label": label + " azalt", tabindex: "-1", onclick: () => commit(current - step) }, "−");
    const plus = h("button", { type: "button", class: "step", "aria-label": label + " artır", tabindex: "-1", onclick: () => commit(current + step) }, "+");
    if (compact) wrap.append(input); else wrap.append(input, minus, plus);
    show(value);
    wrap.input = input;
    wrap.set = v => { current = v; show(v); wrap.classList.remove("invalid"); };
    wrap.get = () => current;
    wrap.enable = on => { input.disabled = !on; minus.disabled = plus.disabled = !on; wrap.style.opacity = on ? "" : ".5"; };
    return wrap;
}

export function textField({ value = "", label = "", placeholder = "", maxLength = null, onInput = () => {} } = {}) {
    const input = h("input", { type: "text", "aria-label": label, placeholder, maxlength: maxLength, autocomplete: "off", spellcheck: "false" });
    input.value = value;
    input.addEventListener("input", () => onInput(input.value));
    const wrap = h("div", { class: "field" }, input);
    wrap.input = input;
    return wrap;
}

export function choice(items, { label = "", onChange = () => {} } = {}) {
    const select = h("select", { class: "choice", "aria-label": label });
    select.addEventListener("change", () => onChange(Number(select.value)));
    select.fill = (list, selected) => {
        const labels = list.map(String);
        const same = select.options.length === labels.length && labels.every((t, i) => select.options[i].textContent === t);
        if (!same) clear(select, labels.map((t, i) => h("option", { value: i }, t)));
        if (selected != null && selected >= 0 && selected < labels.length) select.value = String(selected);
    };
    select.fill(items, 0);
    return select;
}

export function checkBox(text, { checked = false, onChange = () => {} } = {}) {
    const input = h("input", { type: "checkbox" });
    input.checked = checked;
    input.addEventListener("change", () => onChange(input.checked));
    const label = h("label", { class: "check" }, input, h("span", {}, text));
    label.input = input;
    return label;
}

// Modal panel. content: nodes; actions: [{ text, primary, value, icon, close=true, onClick }].
export function panel({ title, text = null, content = [], actions = [{ text: "Kapat", value: null }], small = false, onClose = null }) {
    const dialog = h("dialog", { class: "panel" + (small ? " small" : ""), "aria-labelledby": "panel-title-" + (++panelSequence) });
    const head = h("div", { class: "head" }, h("h2", { id: dialog.getAttribute("aria-labelledby") }, title),
        button("×", () => dialog.close(), { small: true, title: "Pencereyi kapat" }), text ? h("p", {}, text) : null);
    const body = h("div", { class: "body" }, content);
    const row = h("div", { class: "actions" });
    let result = null;
    for (const action of actions) {
        const btn = button(action.text, async () => {
            if (action.onClick) { const keep = await action.onClick(); if (keep === false) return; }
            if (action.close !== false) { result = action.value; dialog.close(); }
        }, { primary: action.primary, icon: action.icon });
        if (action.disabled) btn.disabled = true;
        action.button = btn;
        row.append(btn);
    }
    dialog.append(head, body);
    if (actions.length) dialog.append(row);
    document.body.append(dialog);
    const done = new Promise(resolve => dialog.addEventListener("close", () => { dialog.remove(); if (onClose) onClose(); resolve(result); }));
    const previousFocus = document.activeElement;
    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    dialog.addEventListener("close", () => {
        document.body.style.overflow = previousOverflow;
        if (previousFocus && previousFocus.isConnected) previousFocus.focus();
    });
    dialog.addEventListener("keydown", e => {
        if (e.key !== "Tab") return;
        const focusable = Array.from(dialog.querySelectorAll('button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), a[href], [tabindex]:not([tabindex="-1"])')).filter(el => el.getClientRects().length);
        if (!focusable.length) { e.preventDefault(); return; }
        const first = focusable[0], last = focusable[focusable.length - 1];
        if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
        else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
    });
    dialog.showModal();
    const nativeClose = dialog.close.bind(dialog);
    let closing = false;
    dialog.close = value => {
        if (closing) return;
        if (!motionEnabled()) { nativeClose(value); return; }
        closing = true;
        animateMotion(dialog, [{opacity:1,transform:"none"},{opacity:0,transform:"translateY(6px) scale(.97)"}], {duration:180,easing:motionEase}).finished.then(() => nativeClose(value), () => nativeClose(value));
    };
    dialog.addEventListener("cancel", e => { e.preventDefault(); dialog.close(); });
    dialog.body = body;
    dialog.done = done;
    return dialog;
}
let panelSequence = 0;
export const message = (text, title = "Pursuit Lab") => panel({ title, text, small: true, actions: [{ text: "Tamam", primary: true }] }).done;
export const ask = async (text, title = "Pursuit Lab", yes = "Evet", no = "Hayır") =>
    (await panel({ title, text, small: true, actions: [{ text: no, value: false }, { text: yes, primary: true, value: true }] }).done) === true;

let toastTimer = null;
export function toast(text, undoAction = null) {
    document.querySelectorAll(".toast").forEach(t => t.remove());
    const node = h("div", { class: "toast", role: "status" }, text);
    if (undoAction) node.append(button("Geri al", () => { undoAction(); node.remove(); }, { small: true }));
    document.body.append(node);
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => {
        if (!motionEnabled()) { node.remove(); return; }
        animateMotion(node, [{opacity:1,transform:"translateX(-50%)"},{opacity:0,transform:"translate(-50%, 8px)"}], {duration:180,easing:motionEase}).finished.then(() => node.remove(), () => node.remove());
    }, 3200);
}

export function download(bytes, name, type = "application/octet-stream") {
    const url = URL.createObjectURL(new Blob([bytes], { type }));
    const a = h("a", { href: url, download: name });
    document.body.append(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 4000);
}

export function pickFiles({ accept = "", multiple = false } = {}) {
    return new Promise(resolve => {
        const input = h("input", { type: "file", accept, multiple, style: { display: "none" } });
        input.addEventListener("change", () => { resolve(Array.from(input.files)); input.remove(); });
        input.addEventListener("cancel", () => { resolve([]); input.remove(); });
        document.body.append(input);
        input.click();
    });
}
export const readFile = async file => new Uint8Array(await file.arrayBuffer());

export async function permitted(handle, request = false, mode = "read") {
    const options = { mode };
    return await handle.queryPermission(options) === "granted" ||
        (request && await handle.requestPermission(options) === "granted");
}
export async function rememberRecent(game, handles) {
    if (!handles.length || handles.some(h => !h)) return;
    const { files } = await import("./store.js");
    const old = await files.get("recent") || [], kept = [];
    for (const item of old) {
        try { if (item.game === game && await handles[0].isSameEntry(item.handles[0])) continue; } catch {}
        kept.push(item);
    }
    kept.unshift({ game, name: handles.map(h => h.name).join(" + "), handles });
    await files.put("recent", kept.slice(0, 12));
}
export function recentButton(open, game = null) {
    if (!window.showOpenFilePicker) return null;
    return button("Son açılanlar ▾", async () => {
        const { files } = await import("./store.js");
        const list = (await files.get("recent") || []).filter(x => !game || x.game === game);
        const dialog = panel({ title: "Son açılanlar", content: list.length ? list.map(item =>
            button(item.name + (game ? "" : item.game === "mw" ? " · Most Wanted" : " · Underground 2"), async () => {
                try {
                    for (const handle of item.handles) if (!await permitted(handle, true)) return;
                    dialog.close(); await open(item);
                } catch (e) { message(friendlyError(e)); }
            })) : h("p", { class: "help" }, "Henüz açılmış kayıt yok.") });
    });
}

// The library passes selected files through the existing browser store, once only.
export async function takeLibraryFiles() {
    const query = new URLSearchParams(location.search), key = query.get("open");
    if (!key || !/^library-[a-f0-9-]+$/.test(key)) return [];
    const { files } = await import("./store.js");
    const selected = await files.get(key);
    await files.remove(key);
    query.delete("open");
    history.replaceState(null, "", location.pathname + (query.size ? "?" + query : ""));
    return Promise.all((selected || []).map(async item => item.kind === "file" && item.getFile ? { file: await item.getFile(), handle: item } : { file: item, handle: null }));
}

export function friendlyError(error) {
    if (error && error.name === "SaveError") return error.message;
    console.error(error);
    return "Beklenmeyen bir hata oluştu: " + (error && error.message ? error.message : error);
}

document.addEventListener("keydown", e => {
    if (e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
    const item = e.target.closest(".list .item");
    if (!item || /^(INPUT|SELECT|TEXTAREA)$/.test(e.target.tagName)) return;
    const items = Array.from(item.parentElement.querySelectorAll(":scope > .item:not(:disabled)"));
    const next = items[items.indexOf(item) + (e.key === "ArrowDown" ? 1 : -1)];
    if (next) { e.preventDefault(); next.focus(); }
});

// Ayarlar ve pencere kısayolları için ek davranışlar.
const originalPreferences = preferences;
preferences = function () {
    return Object.assign({ partDiagnostics: true }, originalPreferences());
};

openSettings = function () {
    let current = 0;
    try { current = Number(localStorage.getItem("pursuit-lab-accent") ?? 0); } catch {}
    const label = h("div", { class: "help", style: { marginTop: "8px" } }, ACCENTS[current]?.name ?? ACCENTS[0].name);
    const swatches = h("div", { class: "row" }, ACCENTS.map((a, i) => h("button", {
        type: "button", class: "swatch" + (i === current ? " on" : ""), title: a.name, "aria-label": a.name,
        style: { background: a.fill }, onclick: e => {
            applyAccent(i); swatches.querySelectorAll(".swatch").forEach(s => s.classList.remove("on"));
            e.currentTarget.classList.add("on"); label.textContent = a.name;
        }
    })));
    const checks = [
        ["Animasyonlar", "motion"], ["Kaydetmeden önce onay sor", "confirmSave"],
        ["Açılış ekranını göster", "intro"], ["Kayıt sağlığını göster", "health"],
        ["Garajda teşhis göster", "garageDiagnostics"], ["Atölyede parça bloğu teşhisini göster", "partDiagnostics"],
        ["Değişen kaydı otomatik yenile", "autoRefresh"]
    ];
    const settings = panel({ title: "Ayarlar", small: true, content: [
        ...languageSection(),
        h("div", { class: "label" }, "Vurgu rengi"), swatches, label, h("div", { class: "divider" }),
        h("div", { class: "settings-checks" }, checks.map(([text, key]) => checkBox(text, {
            checked: preferences()[key], onChange: value => setPreference(key, value)
        }))),
        h("div", { class: "label", style: { marginTop: "14px" } }, "Saklanacak yedek sayısı"),
        numberField({ value: Math.max(5, preferences().backupKeep), min: 5, max: 500, label: "Saklanacak yedek sayısı", onChange: value => setPreference("backupKeep", value) }),
        h("div", { class: "divider" }),
        h("section", { class: "settings-about" }, h("div", { class: "label" }, "Hakkında"),
            h("p", {}, "Pursuit Lab web sürümü 1.0.0 · GPL-3.0"),
            h("p", {}, "Kayıt kodları masaüstü sürümüyle aynı sonuçları verecek şekilde hazırlanmıştır."),
            h("div", { class: "row", style: { marginTop: "12px" } }, button("Kaynaklar", openCredits)))
    ], actions: [
        { text: "Varsayılanlara dön", close: false, onClick: async () => {
            if (!await ask("Tüm ayarlar ve vurgu rengi varsayılanlara dönsün mü?", "Varsayılanlara dön")) return false;
            try { localStorage.removeItem("pursuit-lab-preferences"); localStorage.removeItem("pursuit-lab-accent"); } catch {}
            applyAccent(0);
            try { localStorage.removeItem("pursuit-lab-accent"); } catch {}
            document.documentElement.classList.remove("motion-off", "health-off", "diagnostics-off");
            settings.close(); await settings.done;
            openSettings(); toast("Ayarlar varsayılanlara döndürüldü.");
            return false;
        } },
        { text: "Kapat", primary: true }
    ] });
};

document.addEventListener("keydown", e => {
    if (e.key !== "Enter" || e.isComposing || e.defaultPrevented || e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
    const dialog = e.target instanceof Element ? e.target.closest("dialog.panel[open]") : null;
    if (!dialog || e.target.closest("textarea")) return;
    const primary = dialog.querySelector(".actions .btn.primary");
    if (!primary) return;
    e.preventDefault();
    if (!primary.disabled) primary.click();
});

// Name, author and licence, GitHub repository, what it was used for. The desktop app has the
// same list in MostWantedWorkspace.cs.
const CREDITS = [
    ["NFSU2 Savegame Editor", "Christopher Hack · MIT", "hackch/NFSU2-Savegame-Editor", "Underground 2 kayıt biçimi, performans kataloğu, araç adları ve Dyno motoru."],
    ["nfsu2profilemaster", "GabriLex · MIT", "GabriLex/nfsu2profilemaster", "Underground 2 araç kataloğunun kaynak verileri."],
    ["nfsu2-web", "th0mk · MIT", "th0mk/nfsu2-web", "GARAGE.DAT ve profil ZIP biçimi."],
    ["nfs-mw-save-editor", "sprintstate · GPL-3.0", "sprintstate/nfs-mw-save-editor", "Most Wanted kayıt düzeni, Blacklist tabloları, kariyer aşaması ve araç şablonları."],
    ["NFSU2 Save Editor", "Starladdey · MIT", "Starladdey/nfsu2-save-editor", "Geliştirme sırasında kullanılan test kayıtları."],
    ["NFSU2SaveEditorV2", "matheusdmm", "matheusdmm/NFSU2SaveEditorV2", "Checksum onarımını denemek için kullanılan test kaydı."]
];
export function openCredits() {
    return panel({ title: "Kaynaklar", small: true, content: [
        h("p", { class: "help" }, "Pursuit Lab bu açık projelerden yararlandı. Hazırlayanlara teşekkürler."),
        h("ul", { class: "credits" }, CREDITS.map(([name, by, repository, use]) => h("li", {},
            h("a", { href: "https://github.com/" + repository, target: "_blank", rel: "noopener noreferrer" }, name),
            h("span", { class: "by" }, by), h("div", {}, use)))),
        h("p", { class: "help" }, "Need for Speed, Electronic Arts Inc.'in ticari markasıdır. Pursuit Lab, Electronic Arts ile bağlantılı değildir.")
    ], actions: [{ text: "Kapat", primary: true }] });
}
