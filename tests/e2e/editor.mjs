// End-to-end: the widget editor, compiled from F# to WasmGC (dist/WidgetEditor.wasm), runs in a real Chromium.  It draws everything on one
// canvas, so it is driven by pointer and key events at canvas coordinates and judged by what the canvas shows (the logic itself is checked
// by tests/WidgetEditor.Session, under .NET and as WebAssembly: this is the proof that the compiled editor takes events, draws, and keeps its state).
//   bash build/build.sh && node tests/e2e/editor.mjs
import { fileURLToPath } from 'node:url';
import { serve, launch, checker } from '../../lib/runtime/tests/e2e/lib.mjs';

const { server, base } = await serve(fileURLToPath(new URL('../..', import.meta.url)));
const { check, failures } = checker();
const { browser, page, errors } = await launch();
// every frame starts with a clearRect: count them (the host draws a frame only when something changed or an animation runs)
await page.addInitScript(() => {
  window.__frames = 0;
  const clear = CanvasRenderingContext2D.prototype.clearRect;
  CanvasRenderingContext2D.prototype.clearRect = function (...a) { window.__frames++; return clear.apply(this, a); };
});
const drawn = async (ms) => { const before = await page.evaluate(() => window.__frames); await page.waitForTimeout(ms); return (await page.evaluate(() => window.__frames)) - before; };

// Where things are, in canvas pixels at 1280 x 1100 (the canvas is 1200 x 760).
const at = { palette: { button: [47, 144], label: [115, 144], heading: [185, 144] },
             empty: [300, 400],                        // on the surface, beside the page
             button: [574, 490], heading: [447, 299],  // the two elements of the sign-in form that the editor starts with
             help: [1170, 23], code: [1058, 23], play: [1092, 23], undo: [28, 67], redo: [62, 67] };

try {
  await page.setViewportSize({ width: 1280, height: 1100 });
  await page.goto(`${base}/web/`);
  await page.waitForFunction(() => /Loaded|✗|Error/.test(document.getElementById('status')?.textContent ?? ''), null, { timeout: 30000 });
  check('the module loads', /Loaded/.test(await page.textContent('#status')), await page.textContent('#status'));
  await page.waitForTimeout(500);

  const box = await page.locator('#gfx').boundingBox();
  const pos = ([x, y]) => [box.x + x, box.y + y];
  // a sample of the pixels below the bars (their Undo and Redo buttons are enabled by the history, so a state is compared underneath them), and how many colours there are.
  // The entries of the palette keep the keyboard focus ring of the last one that was used, which is no state of the document: that block is left out of the sample.
  const BARS = 100, PALETTE = { w: 232, h: 385 };
  const look = () => page.evaluate(([from, pal]) => {
    const c = document.getElementById('gfx');
    const s = c.width / c.clientWidth, y0 = Math.round(from * s);
    const d = c.getContext('2d').getImageData(0, y0, c.width, c.height - y0).data;
    const px = [], xy = []; const colours = new Set();
    for (let i = 0; i < d.length; i += 4 * 13) {
      const p = i / 4, x = p % c.width, y = y0 + Math.floor(p / c.width);
      if (x < pal.w * s && y < pal.h * s) continue;
      px.push(d[i], d[i + 1], d[i + 2]); xy.push(x / s, y / s); colours.add((d[i] << 16) | (d[i + 1] << 8) | d[i + 2]);
    }
    return { px, xy, colours: colours.size };
  }, [BARS, PALETTE]);
  // Two frames of the same scene are the same picture up to the browser's rasterisation (soft shadows differ by a level or two), so pictures are compared with a tolerance.
  const same = (a, b, tolerance = 3) => a.length === b.length && a.every((v, i) => Math.abs(v - b[i]) <= tolerance);
  // the pointer is parked on the empty surface before a picture is taken, so that a hover does not count as a change
  // (a frame passes first: the pointer is routed with the scene of the last frame, so a move right behind a key meets the layout from before the key)
  const settled = async () => { await page.waitForTimeout(60); await page.mouse.move(...pos(at.empty)); await page.waitForTimeout(280); const { px, xy } = await look(); return Object.assign(px, { xy }); };
  const changed = async (name, act) => { const before = await settled(); await act(); const after = await settled(); check(name, !same(after, before)); return after; };
  // where two pictures differ, for the report of a check that fails: how many samples, and the box they are in (canvas pixels)
  const differing = (a, b) => {
    const at = a.map((v, i) => (Math.abs(v - b[i]) > 3 ? Math.floor(i / 3) : -1)).filter((k, i, all) => k >= 0 && all.indexOf(k) === i);
    const xs = at.map((k) => a.xy[2 * k]), ys = at.map((k) => a.xy[2 * k + 1]);
    return a.length !== b.length ? 'the pictures have another size' : `${at.length} samples differ, in x ${Math.round(Math.min(...xs))}..${Math.round(Math.max(...xs))}, y ${Math.round(Math.min(...ys))}..${Math.round(Math.max(...ys))}`;
  };
  const returns = async (name, act, to) => { await act(); const now = await settled(); check(name, same(now, to), same(now, to) ? '' : differing(now, to)); };
  const click = async (p, opts) => { await page.mouse.click(...pos(p), opts); await page.waitForTimeout(80); };
  const cursor = () => page.locator('#gfx').evaluate((c) => c.style.cursor);
  const cursorAt = async (p) => { await page.mouse.move(...pos(p)); await page.waitForTimeout(120); return cursor(); };

  check('the interface is painted', (await look()).colours > 8);
  const idle = await drawn(700);
  check('a page that nobody touches draws no frames', idle === 0, `${idle} frames in 700 ms`);

  // the cursors: the pointing hand over a button, the open hand over an entry of the palette, the move cross over an element, the default one over the empty surface
  check('the pointing hand over a button', (await cursorAt(at.code)) === 'pointer');
  check('the open hand over an entry of the palette', (await cursorAt(at.palette.label)) === 'grab');
  check('the default cursor over the empty surface', (await cursorAt(at.empty)) === 'default');
  // the editor starts with the sign-in form and its button selected
  const overElement = await cursorAt(at.button);
  check('the move cursor over the selected element', overElement === 'move', overElement);

  // ── no selection: the inspector shows the page ──
  const start = await settled();
  await click(at.empty);
  const page0 = await settled();
  check('a click on the empty surface takes the selection away: the inspector shows the page', !same(page0, start));
  check('the move cursor over an element that is not selected either: a press there picks it and carries it', (await cursorAt(at.heading)) === 'move');

  // ── help, palette ──
  await changed('? opens the keys and gestures', () => page.keyboard.type('?'));
  await returns('Escape closes it', () => page.keyboard.press('Escape'), page0);
  await changed('Ctrl+K opens the command palette', () => page.keyboard.press('Control+k'));
  await changed('typing filters the commands', () => page.keyboard.type('zoom'));
  await returns('Escape closes the palette', () => page.keyboard.press('Escape'), page0);
  await changed('the help button of the bar opens the help', () => click(at.help));
  await returns('a click outside the dialog closes it', () => click([100, 700]), page0);

  // ── adding: click, drag, undo, redo ──
  const added = await changed('a click on an entry of the palette adds the element', () => click(at.palette.label));
  await returns('Ctrl+Z takes it out again, selection and all', () => page.keyboard.press('Control+z'), page0);
  await returns('Ctrl+Y brings it back', () => page.keyboard.press('Control+y'), added);
  await returns('Ctrl+Z again', () => page.keyboard.press('Control+z'), page0);
  await changed('the Redo button of the toolbar does it as well', () => click(at.redo));
  await returns('and the Undo button takes it away', () => click(at.undo), page0);

  // an entry of the palette dragged onto the surface: the frame shows where it lands, the drop adds it, one Ctrl+Z takes it away
  const drag = async (release) => {
    await page.mouse.move(...pos(at.palette.heading)); await page.mouse.down();
    await page.mouse.move(...pos([500, 300]), { steps: 10 });
    const during = (await look()).px;
    await release();
    return during;
  };
  let closed = '';
  const during = await drag(async () => { closed = await cursor(); await page.mouse.up(); });
  check('the closed hand while an entry is dragged', closed === 'grabbing', closed);
  const dropped = await settled();
  check('a dragged entry shows where it would land', !same(during, page0));
  check('dropped on the surface, the element is added', !same(dropped, page0) && !same(dropped, during));
  await returns('Ctrl+Z takes the dropped element away', () => page.keyboard.press('Control+z'), page0);
  await drag(async () => { await page.keyboard.press('Escape'); await page.mouse.up(); });
  check('Escape cancels a drag: nothing is added', same(await settled(), page0));

  // ── selecting ──
  let afterClick = '';
  await changed('a click on an element selects it (handles, the inspector of that element)', async () => { await click(at.button); afterClick = await cursor(); });
  // the pointer has not moved since the click: the cursor is that of the state the click made, not of the scene it met (the default arrow)
  check('the move cursor shows as soon as a click has selected the element, without another move of the pointer', afterClick === 'move', afterClick);
  await changed('Shift+click adds another to the selection', async () => { await page.keyboard.down('Shift'); await click(at.heading); await page.keyboard.up('Shift'); });
  await changed('Ctrl+A selects everything', () => page.keyboard.press('Control+a'));
  await returns('Ctrl+Shift+A selects nothing', () => page.keyboard.press('Control+Shift+a'), page0);
  await changed('a box dragged on the empty surface selects what it touches', async () => {
    await page.mouse.move(...pos([300, 230])); await page.mouse.down(); await page.mouse.move(...pos([800, 610]), { steps: 8 }); await page.mouse.up();
  });
  await click(at.empty);

  // ── moving, deleting, copying ──
  await click(at.button);
  await changed('the selected button is dragged', async () => {
    await page.mouse.move(...pos(at.button)); await page.mouse.down(); await page.mouse.move(...pos([at.button[0] + 60, at.button[1] + 40]), { steps: 8 }); await page.mouse.up();
  });
  await page.keyboard.press('Control+z');
  await changed('an arrow key moves the selection', () => page.keyboard.press('ArrowRight'));
  await page.keyboard.press('Control+z');
  const selectedButton = await settled();
  await changed('Delete removes the selected element', () => page.keyboard.press('Delete'));
  await returns('Ctrl+Z puts it back', () => page.keyboard.press('Control+z'), selectedButton);
  await changed('Ctrl+D duplicates it', () => page.keyboard.press('Control+d'));
  await returns('Ctrl+Z takes the copy away', () => page.keyboard.press('Control+z'), selectedButton);
  await changed('the right button opens the menu of what can be done', () => page.mouse.click(...pos(at.button), { button: 'right' }));
  await returns('Escape closes it', () => page.keyboard.press('Escape'), selectedButton);

  // ── the view ──
  await click(at.empty);
  await changed('Ctrl + wheel zooms at the pointer', async () => { await page.mouse.move(...pos(at.button)); await page.keyboard.down('Control'); await page.mouse.wheel(0, -300); await page.keyboard.up('Control'); });
  await returns('Ctrl+0 fits the page again', () => page.keyboard.press('Control+0'), page0);
  await changed('+ zooms in', () => page.keyboard.press('+'));
  await returns('0 fits the page again', () => page.keyboard.press('0'), page0);
  await changed('G hides the grid', () => page.keyboard.press('g'));
  await returns('G shows it again', () => page.keyboard.press('g'), page0);
  await changed('R hides the rulers', () => page.keyboard.press('r'));
  await returns('R shows them again', () => page.keyboard.press('r'), page0);
  await changed('T designs in the light theme', () => page.keyboard.press('t'));
  await returns('T goes back to the dark one', () => page.keyboard.press('t'), page0);
  await changed('P previews: the editing chrome is gone, the elements work', () => page.keyboard.press('p'));
  await returns('P leaves the preview', () => page.keyboard.press('p'), page0);
  await changed('the Code button of the bar shows the generated F#', () => click(at.code));
  await returns('and hides it', () => click(at.code), page0);

  // ── keeping the document: it is in the browser's storage, and a reload brings it back ──
  await click(at.palette.heading);
  await page.waitForTimeout(300);
  const kept = await settled();
  check('an edit is saved in the browser', await page.evaluate(() => (localStorage.getItem('fsharp-wasm-ide.widget-editor.document') ?? '').includes('Heading')));
  await page.reload();
  await page.waitForFunction(() => /Loaded|✗|Error/.test(document.getElementById('status')?.textContent ?? ''), null, { timeout: 30000 });
  await page.waitForTimeout(500);
  await click(at.empty);
  const afterReload = await settled();
  // what was selected is not kept, so the page is compared with the same state: nothing selected
  await page.keyboard.press('Escape');
  check('after a reload the document is the one that was edited', !same(afterReload, page0));
  await page.evaluate(() => localStorage.clear());

  // ── typing into the inspector (what a browser says for these keys is the character; the toolkit once dropped all but letters, digits and the space) ──
  await page.reload();
  await page.waitForFunction(() => /Loaded|✗|Error/.test(document.getElementById('status')?.textContent ?? ''), null, { timeout: 30000 });
  await page.waitForTimeout(500);
  await click(at.palette.label);                                    // a Label is added and selected: its text field is the first of the inspector
  await page.waitForTimeout(250);
  const field = () => page.evaluate(() => {
    const c = document.getElementById('gfx'), r = c.width / c.clientWidth;
    const d = c.getContext('2d').getImageData(Math.round(935 * r), Math.round(226 * r), Math.round(210 * r), Math.round(38 * r)).data;
    let h = 0; for (let i = 0; i < d.length; i++) h = (h * 31 + d[i]) | 0;
    return h;
  });
  await click([1040, 244]);
  check('the canvas keeps the focus while typing', await page.evaluate(() => document.activeElement?.id === 'gfx'));
  for (let i = 0; i < 40; i++) await page.keyboard.press('Backspace');
  const blinking = await drawn(2100);
  check('a text field that has the focus draws a frame at each step of its caret (twice a second), not every 16 ms', blinking >= 3 && blinking <= 8, `${blinking} frames in 2100 ms`);
  // the focused field has a caret that blinks: the empty field has two looks, and both are collected before anything is typed
  const looks = async () => { const seen = new Set(); for (let i = 0; i < 12; i++) { seen.add(await field()); await page.waitForTimeout(110); } return seen; };
  const emptied = await looks();
  const typedChanges = async (name, act) => {
    await act(); await page.waitForTimeout(120);
    const typed = !emptied.has(await field());
    await page.keyboard.press('Backspace'); await page.waitForTimeout(120);
    const back = emptied.has(await field());
    check(`${name} is typed into the inspector, and Backspace takes it out`, typed && back, `typed=${typed} back=${back}`);
  };
  for (const [name, key] of [['a full stop', '.'], ['a comma', ','], ['an exclamation mark (Shift+1)', '!'], ['an @', '@'], ['a double quote', '"'], ['a question mark (it is not the help in a field)', '?'], ['a capital (Shift+H)', 'Shift+H'], ['a plus (it is not the zoom in a field)', '+'], ['a letter that is a command (g)', 'g']]) {
    await typedChanges(name, () => (key.includes('+') && key.length > 1 ? page.keyboard.press(key) : page.keyboard.type(key)));
  }
  // AltGr (Ctrl+Alt on Windows, with the AltGraph state) and Option (macOS) make characters on a German keyboard: @ { } [ ] \ | ~ and the euro sign
  await typedChanges('AltGr+Q (an @ on a German keyboard)', () => page.locator('#gfx').evaluate((c) => {
    c.dispatchEvent(new KeyboardEvent('keydown', { key: '@', ctrlKey: true, altKey: true, modifierAltGraph: true, bubbles: true, cancelable: true }));
  }));
  await typedChanges('Option+L on a Mac (an @)', () => page.locator('#gfx').evaluate((c) => {
    c.dispatchEvent(new KeyboardEvent('keydown', { key: '@', altKey: true, bubbles: true, cancelable: true }));
  }));
  for (const [name, key] of [['an umlaut (ä) of another layout', 'ä'], ['the euro sign', '€']]) {
    await typedChanges(name, () => page.locator('#gfx').evaluate((c, key) => c.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true })), key));
  }

  check('no page errors', errors.length === 0, JSON.stringify(errors).slice(0, 300));
} catch (e) {
  check('ran to the end', false, String(e.message).split('\n')[0]);
}

await browser.close();
server.close();
const failed = failures();
console.log(failed ? `\n${failed} check(s) failed` : '\nall e2e checks passed');
process.exit(failed ? 1 : 0);
