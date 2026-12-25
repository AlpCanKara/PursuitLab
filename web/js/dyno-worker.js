// Runs the Dyno engine (assets/dyno-engine.js, Christopher Hack, MIT) off the page's thread,
// so an optimisation run does not freeze the page.
let runDyno = null;
self.onmessage = async event => {
    const { id, engineUrl, input } = event.data;
    try {
        if (!runDyno) {
            const text = await (await fetch(engineUrl)).text();
            runDyno = new Function(text + "\n;return runDyno;")();
        }
        self.postMessage({ id, result: JSON.parse(JSON.stringify(runDyno(input))) });
    } catch (error) {
        self.postMessage({ id, error: error && error.message ? error.message : String(error) });
    }
};
