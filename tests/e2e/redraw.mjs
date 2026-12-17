// End-to-end: a frame that redraws only what changed comes out as a frame drawn whole.  The widget editor runs twice in one page (tests/e2e/redraw-host.html): in `a` the canvas host
// compares each frame with the one before and redraws the region that changed; in `b` the page says `?fullframes` and every frame is drawn whole.  The same pointer and key events go to
// both, one after the other, and after each step the two canvases are compared pixel by pixel.  The Canvas 2D calls of both are counted: what the region saves.
//
// One mouse is in one editor at a time, and an editor whose pointer has left shows no hover and no pointer position (as it should).  So a step's picture is taken in each editor while the pointer
// is still in it (`both` parks the pointer on the surface, acts, waits and snaps), and the two snaps are compared; only what no pointer touches (the first frame, a resize) is compared live.
//   bash build/build.sh && node tests/e2e/redraw.mjs
import { fileURLToPath } from 'node:url';
import { serve, launch, checker } from '../../lib/runtime/tests/e2e/lib.mjs';

const { server, base } = await serve(fileURLToPath(new URL('../..', import.meta.url)));
const { check, failures } = checker();
const { browser, page, errors } = await launch();
const TOLERANCE = 3;        // the soft shadows differ by up to 2 of 255 between frames that have a layer of reduced opacity in them and ones that have not (docs/performance.md of fsharp-wasm-graphics)
// A part of the canvas is drawn under a clip, and Chromium rasterises a curve that crosses the edge of a clip (a rounded corner, an icon) a little differently from one that does not: a few dozen
// antialiased pixels along the edge differ by up to about 40 of 255.  Measured on a blank canvas with a rounded rectangle and a Bezier curve (2026-12-17, Chromium of Playwright 1.59):
// 23 to 74 pixels beyond 3, the largest 38, and the same with every command replayed in the region, so it is not the choice of commands.  A stale or missing shape is far more, and a lot brighter.
const EDGE_PIXELS = 100;    // so a picture drawn in parts may differ from one drawn whole in this many pixels by more than TOLERANCE ...
const EDGE_LARGEST = 64;    // ... and in none by more than this

// Where things are on the canvas of 1200 x 760 (CSS px; the editor starts with the sign-in form and its Button selected): the bars, the palette, the layers, the surface and the inspector.
const AT = {
  save: [980, 22], open: [1014, 22], code: [1058, 22], preview: [1092, 22], theme: [1126, 22],
  undo: [28, 67], redo: [62, 67], cut: [104, 67], alignLeft: [578, 67],
  paletteButton: [46, 143], paletteLabel: [116, 143], paletteToggle: [46, 208],
  layerEye: [25, 546],                      // the eye of the layer "Heading · Sign in"
  signIn: [574, 490], emptySurface: [600, 700], inspectorText: [1040, 244],
};

try {
  await page.setViewportSize({ width: 2640, height: 1150 });
  page.on('filechooser', () => {});                                          // a click on Open must not leave a dialog open in the browser
  await page.addInitScript(() => {
    window.__calls = { a: 0, b: 0 };                                          // every method of the context, per frame (the page that owns the canvas says which)
    const proto = CanvasRenderingContext2D.prototype;
    for (const k of Object.getOwnPropertyNames(proto)) {
      const d = Object.getOwnPropertyDescriptor(proto, k);
      if (typeof d.value !== 'function' || k === 'constructor' || k === 'getImageData') continue;
      const f = d.value;
      proto[k] = function (...args) { const who = this.canvas.ownerDocument.defaultView.location.search ? 'b' : 'a'; (window.top.__calls ??= { a: 0, b: 0 })[who]++; return f.apply(this, args); };
    }
  });
  await page.goto(`${base}/tests/e2e/redraw-host.html`);
  const frameOf = { a: page.frame({ url: /web\/$/ }), b: page.frame({ url: /fullframes/ }) };
  for (const f of Object.values(frameOf)) await f.waitForFunction(() => /Loaded|✗|Error/.test(document.getElementById('status')?.textContent ?? ''), null, { timeout: 30000 });
  await page.waitForTimeout(800);
  const origin = {};
  for (const k of ['a', 'b']) { const c = await frameOf[k].locator('#gfx').boundingBox(); origin[k] = [c.x, c.y]; }
  const settle = () => page.waitForTimeout(350);
  // `exact`: both were drawn whole (the first frame, a resize), so there is no clip edge to blame
  const report = (name, r, exact = false) => check(name, r.sizes && (exact ? r.beyond === 0 : r.beyond <= EDGE_PIXELS && r.largest <= EDGE_LARGEST), r.sizes ? `${r.beyond} pixels differ by more than ${TOLERANCE} (largest ${r.largest}, first at ${JSON.stringify(r.first)})` : 'the canvases are not the same size');
  // the act in each editor in turn, with the pointer where `at` puts it; then, while the pointer is still in it, the picture of that editor is kept
  // (the keyboard goes to the element that has the focus, which is the canvas of the editor that was clicked last: each act starts with the focus on its own, and the pointer parked on the surface)
  const both = async (act, snap = true) => {
    for (const k of ['a', 'b']) {
      const [ox, oy] = origin[k];
      await frameOf[k].locator('#gfx').focus();
      await page.mouse.move(ox + AT.emptySurface[0], oy + AT.emptySurface[1]);
      await act((x, y) => [ox + x, oy + y], k);
      if (snap) { await settle(); await page.evaluate((id) => window.snap(id), k); }
    }
  };
  const compare = async (name) => report(name, await page.evaluate((t) => window.compareSnaps(t), TOLERANCE));
  const compareLive = async (name) => { await settle(); report(name, await page.evaluate((t) => window.compare(t), TOLERANCE), true); };
  const calls = () => page.evaluate(() => ({ ...window.__calls }));
  const fingerprint = () => page.evaluate(() => window.fingerprint('a'));
  // a step that opens or switches something must show: the picture of `a` is not the one of the step before
  let last = null;
  const changed = async (name) => { const f = await fingerprint(); check(`${name} (the picture changed)`, f !== last); last = f; };
  const click = (at, xy) => page.mouse.click(...at(...xy));
  const keys = async (...ks) => { for (const k of ks) { await page.keyboard.press(k); await page.waitForTimeout(40); } };
  // one mouse cannot hold a gesture in two editors at once: the middle of it is a picture taken in each, one after the other, and compared
  const midGesture = async (name, begin, end) => {
    for (const k of ['a', 'b']) {
      const [ox, oy] = origin[k];
      const at = (x, y) => [ox + x, oy + y];
      await begin(at);
      await settle();
      await page.evaluate((id) => window.snap(id), k);
      await end(at);
    }
    report(name, await page.evaluate((t) => window.compareSnaps(t), TOLERANCE));
  };

  await compareLive('both draw the same first frame');
  last = await fingerprint();

  // hover: title-bar buttons, a toolbar button, palette entries, the surface, a toolbar button again (a hover is a few commands)
  const hovers = [AT.preview, AT.code, AT.paletteButton, AT.paletteToggle, [500, 400], AT.cut, AT.preview, AT.emptySurface];
  for (const xy of hovers) {
    await both(async (at) => { await page.mouse.move(...at(...xy)); });
    await compare(`after the pointer moved to ${xy}`);
  }
  // what a hover costs: the same moves in one editor and then in the other (so that the leave of the editor that the pointer came from is not counted), Canvas 2D calls
  const cost = {};
  for (const k of ['a', 'b']) {
    const [ox, oy] = origin[k];
    await page.mouse.move(ox + AT.emptySurface[0], oy + AT.emptySurface[1]);
    await settle();
    const from = await calls();
    for (const xy of hovers) { await page.mouse.move(ox + xy[0], oy + xy[1]); await page.waitForTimeout(150); }
    cost[k] = (await calls())[k] - from[k];
  }
  check('a hover draws a fraction of what a frame drawn whole does (Canvas 2D calls)', cost.a < 0.5 * cost.b, `${cost.a} against ${cost.b}`);

  // click a palette entry (an element is added, selected, the inspector fills), undo, redo
  await both(async (at) => { await click(at, AT.paletteLabel); });
  await compare('after an element was added from the palette');
  await changed('after an element was added from the palette');
  await both(async (at) => { await click(at, AT.undo); });
  await compare('after Undo');
  await both(async (at) => { await click(at, AT.redo); });
  await compare('after Redo');

  // a drag from the palette onto the surface: in the middle of it, further along, and after the drop
  await midGesture('in the middle of a drag from the palette',
    async (at) => { await page.mouse.move(...at(...AT.paletteToggle)); await page.mouse.down(); await page.mouse.move(...at(500, 400), { steps: 8 }); },
    async () => { await page.mouse.up(); });
  await compare('after that drag was dropped');
  await midGesture('further along in a drag',
    async (at) => { await page.mouse.move(...at(...AT.paletteToggle)); await page.mouse.down(); await page.mouse.move(...at(500, 400), { steps: 8 }); await page.mouse.move(...at(300, 300), { steps: 4 }); },
    async () => { await page.keyboard.press('Escape'); await page.mouse.up(); });
  await compare('after a drag was cancelled');

  // an element selected and dragged across the surface
  await both(async (at) => { await click(at, AT.signIn); await page.mouse.move(...at(...AT.signIn)); await page.mouse.down(); await page.mouse.move(...at(640, 440), { steps: 8 }); await page.mouse.up(); });
  await compare('after the selected element was dragged');

  // text in the inspector: the caret blinks (frames at each step), a letter changes the label
  // (the caret of a field that has the focus blinks on the clock of its own page, so the two pictures are compared with the focus away from the field)
  await both(async (at) => { await click(at, AT.inspectorText); for (const ch of 'ok') { await page.keyboard.press(ch); await page.waitForTimeout(40); } await click(at, AT.emptySurface); });
  await compare('after typing into the inspector and leaving the field');

  // preview and the code panel (the whole surface changes: more than half the canvas, a frame drawn whole)
  await both(async (at) => { await click(at, AT.preview); });
  await compare('in preview');
  await both(async (at) => { await click(at, AT.preview); });
  await compare('out of preview');
  await both(async (at) => { await click(at, AT.code); });
  await compare('with the code panel open');
  await changed('with the code panel open');
  await both(async (at) => { await click(at, AT.code); });
  await compare('with the code panel closed');

  // the ways in that the overhaul added: keys, the view toggles, the command palette, the help, the context menu, a selection, the layers
  const surface = async (at) => { await click(at, AT.emptySurface); };
  await both(async (at) => { await surface(at); await keys('r'); });
  await compare('without the rulers (the surface grows by the strip)');
  await changed('without the rulers');
  await both(async () => { await keys('r', 'g'); });
  await compare('with the rulers back and the grid off');
  await both(async () => { await keys('g', '+', '+'); });
  await compare('zoomed in twice');
  await changed('zoomed in twice');
  await both(async () => { await keys('0'); });
  await compare('zoomed to fit again');
  await both(async (at) => { await surface(at); await keys('Control+k', 'z', 'o', 'o'); });
  await compare('with the command palette open and a filter typed');
  await changed('with the command palette open');
  await both(async () => { await keys('Escape'); });
  await compare('with the command palette closed');
  await both(async (at) => { await surface(at); await keys('?'); });
  await compare('with the help open');
  await changed('with the help open');
  await both(async () => { await keys('Escape'); });
  await compare('with the help closed');
  await both(async (at) => { await page.mouse.click(...at(...AT.signIn), { button: 'right' }); });
  await compare('with the context menu open');
  await changed('with the context menu open');
  await both(async () => { await keys('Escape'); });
  await compare('with the context menu closed');
  await both(async (at) => { await surface(at); await keys('Control+a'); await click(at, AT.alignLeft); });
  await compare('everything selected and aligned left');
  await changed('everything selected and aligned left');
  await both(async () => { await keys('Control+z'); });
  await compare('after that was undone');
  await both(async (at) => { await click(at, AT.layerEye); });
  await compare('after a layer was hidden');
  await both(async (at) => { await click(at, AT.layerEye); });
  await compare('after the layer was shown again');

  // a seeded walk: moves, presses and releases over the whole canvas, compared after every ten (the last step of a round is the one that is snapped)
  let seed = 20261122;
  const rnd = () => (seed = (seed * 1664525 + 1013904223) % 4294967296) / 4294967296;
  for (let round = 0; round < 6; round++) {
    for (let i = 0; i < 10; i++) {
      const x = Math.round(20 + rnd() * 1150), y = Math.round(20 + rnd() * 680), kind = rnd();
      await both(async (at) => {
        await page.mouse.move(...at(x, y), { steps: 2 });
        if (kind > 0.8) await page.mouse.click(...at(x, y));
        if (kind > 0.93) await page.keyboard.press('Control+z');
      }, i === 9);
    }
    await compare(`after ten random moves and clicks (round ${round + 1})`);
  }

  // a canvas of another size: the next frame is drawn whole, whatever the frame before was
  await page.mouse.move(2, 2);                                                // the pointer is in neither canvas: neither shows a pointer position
  await page.evaluate(() => { for (const id of ['a', 'b']) document.getElementById(id).style.width = '1100px'; });
  await compareLive('after both canvases were resized');
  check('no page errors', errors.length === 0, JSON.stringify(errors).slice(0, 300));
} catch (e) {
  check('ran to the end', false, String(e.message).split('\n')[0]);
}

await browser.close();
server.close();
const failed = failures();
console.log(failed ? `\n${failed} check(s) failed` : '\nall e2e checks passed');
process.exit(failed ? 1 : 0);
