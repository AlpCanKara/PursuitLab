// English unless the player picked another language (the first visit asks).
let language = 'en';
try { const p = JSON.parse(localStorage.getItem('pursuit-lab-preferences') || '{}'); if (['tr', 'en', 'es'].includes(p.language)) language = p.language; } catch {}
export const currentLanguage = () => language;
const catalog = new Map(), patterns = [];
export const locale = () => language === 'en' ? 'en-US' : language === 'es' ? 'es-ES' : 'tr-TR';
function loadCatalog(text) {
    for (const line of text.replace(/^\uFEFF/, '').split(/\r?\n/)) {
        const fields = line.split('|'); if (fields.length !== 3) continue;
        const [source, en, es] = fields.map(s => s.replace(/\\r/g, '\r').replace(/\\n/g, '\n').replace(/\\"/g, '"'));
        const translated = language === 'en' ? en : es;
        catalog.set(source, translated);
        if (/\{\d+\}/.test(source)) {
            const ids = [], regex = source.split(/(\{\d+\})/).map(part => {
                if (/^\{\d+\}$/.test(part)) { ids.push(Number(part.slice(1, -1))); return '([\\s\\S]+?)'; }
                return part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&').replace(/\s+/g, '\\s+');
            }).join('');
            patterns.push([new RegExp('^' + regex + '$'), ids, translated, source.replace(/\{\d+\}|\s+/g, '').length]);
        }
    }
}
export function t(text) {
    if (language === 'tr' || typeof text !== 'string') return text;
    const outer = /^(\s*)([\s\S]*?)(\s*)$/.exec(text);
    if (!outer || !outer[2]) return text;
    const body = outer[2];
    const translate = value => {
        if (catalog.has(value)) return catalog.get(value);
        for (const [regex, ids, translated] of patterns) {
            const match = regex.exec(value);
            if (match) return translated.replace(/\{(\d+)\}/g, (all, id) => {
                const i = ids.indexOf(Number(id));
                return i < 0 ? all : t(match[i + 1]);
            });
        }
        return null;
    };
    let result = translate(body);
    if (result === null) {
        const suffix = /( ▾|…)$/.exec(body);
        if (suffix) { const base = translate(body.slice(0, -suffix[0].length)); if (base !== null) result = base + suffix[0]; }
    }
    // "Nissan 240SX · Tur yarışı": names joined with a dot; translate the parts that are known.
    if (result === null && /\s·\s/.test(body)) {
        const parts = body.split(/(\s+·\s+)/);
        const done = parts.map((part, i) => i % 2 ? part : t(part));
        if (done.some((part, i) => part !== parts[i])) result = done.join("");
    }
    return result === null ? text : outer[1] + result + outer[3];
}
function translateNode(node) {
    if (node.nodeType === Node.TEXT_NODE) {
        if (!node.parentElement || node.parentElement.closest('script,style,input,textarea,[contenteditable],[translate="no"]')) return;
        const match = /^(\s*)([\s\S]*?)(\s*)$/.exec(node.nodeValue);
        if (match && match[2]) { const value = match[1] + t(match[2]) + match[3]; if (value !== node.nodeValue) node.nodeValue = value; }
    } else if (node.nodeType === Node.ELEMENT_NODE && !node.closest('script,style,[contenteditable],[translate="no"]')) {
        for (const name of ['placeholder', 'aria-label', 'title']) if (node.hasAttribute(name)) { const value = node.getAttribute(name), translated = t(value); if (value !== translated) node.setAttribute(name, translated); }
        if (node.matches('input[type=button],input[type=submit],input[type=reset]') && node.hasAttribute('value')) { const value = node.getAttribute('value'), translated = t(value); if (value !== translated) node.setAttribute('value', translated); }
    }
}
export function translateTree(root) {
    if (language === 'tr' || !root) return;
    translateNode(root);
    if (root.nodeType !== Node.ELEMENT_NODE && root.nodeType !== Node.DOCUMENT_FRAGMENT_NODE) return;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT);
    while (walker.nextNode()) translateNode(walker.currentNode);
}
export async function initI18n() {
    document.documentElement.lang = language;
    if (language === 'tr') return;
    try {
        const responses = await Promise.all(['pursuit-languages.txt', 'web-languages.txt', 'ug2-languages.txt', 'error-languages.txt',
            ...(/\/carbon\.html$/.test(location.pathname) ? ['carbon-languages.txt'] : [])].map(name => fetch(new URL('../data/' + name, import.meta.url))));
        for (const response of responses) if (response.ok) loadCatalog(await response.text());
    } catch {}
    patterns.sort((a, b) => b[3] - a[3]);
    translateTree(document.body);
    const pending = new Set(); let frame = 0;
    const options = { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['placeholder', 'aria-label', 'title', 'value'] };
    const observer = new MutationObserver(records => {
        for (const record of records) { if (record.type === 'childList') record.addedNodes.forEach(node => pending.add(node)); else pending.add(record.target); }
        if (!frame) { frame = 1; queueMicrotask(() => { frame = 0; observer.disconnect(); for (const node of pending) if (node.isConnected) translateTree(node); pending.clear(); observer.observe(document.body, options); }); }
    });
    observer.observe(document.body, options);
}
