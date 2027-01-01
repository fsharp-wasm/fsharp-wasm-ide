# Changelog

All notable changes to this repository are documented here (newest first).

## [Unreleased]

### Changed
- 2027-01-01: **the undo log is a `Graph.Timeline`** (step 3 of the widget graph, core docs/histories.md): the design is a document (`Page.historyRoot`: the elements with their ids, the next id and the selection) and every change of the elements is a step of the timeline of `App` (limit 200; the moves of one drag, the keystrokes of one text and the nudges of one element are one step, as before). The model no longer holds a log (`History` is gone from `Model`; it has `CanUndo` and `CanRedo`), so `Model.update` is a value again; undo and redo are the host's (`Restored`). The 105 checks of the session test are unchanged and pass. 200 steps hold 603 / 708 / 1054 bytes a step for pages of 6 / 50 / 200 elements (the snapshot log held 568 / 1972 / 6760).

### Added
- 2027-01-01: **the design as a document** (step 2 of the widget graph, gui docs/widget-graph.md): `Page` turns a design into an `Info.Element` (`ui.page` with the elements under it) and back, and into nodes of a `Graph.Doc` (`Page.create`, `read`, `update`: the first use of the graph half of `Info`; one element moved is a patch of one operation). `Persist` saves **version 2** (a root element) and still opens version 1 (a test opens a file saved by the old editor); what is copied to the clipboard stays version 1, so that an older editor can paste it. The session test prints what 200 steps hold: the snapshot log 568, 1972 and 6760 bytes a step for pages of 6, 50 and 200 elements, as patches with their inverses 391, 483 and 801; a saved page is 2325 bytes in version 1 and 3020 in version 2.
- 2027-01-01: `Nodes.toElement`: an element of the design as an `Info.Element` of the kinds of `FSharp.Gui.Screen`; the session test checks that the screen as data draws 18 frames (the page and one of each kind) and a turned, faded element **byte for byte** as `Nodes.widget` does (step 1 of the widget graph, gui docs/widget-graph.md). The editor still draws with its own code until it has moved.
- **The editor as a design tool** (2026-12-07). Every action can be reached more than one way, and every way says about the others: the toolbar, the right-button menu, the command palette (Ctrl+K, type what you want to do), the keys
  (`?` lists them all, grouped), the inspector, the status bar. One list of 46 commands (`Commands.fs`: Edit 16, Arrange 12, View 10, File 6, Help 2) drives all of them, so a command added there is in every place at once, with its
  key shown, disabled when it does not apply, and checked when it is a switch.
  - **Selecting**: click, Shift+click, a box dragged on the empty surface, Ctrl+A, Ctrl+Shift+A, Escape; a group is picked whole.
  - **Moving and shaping**: drag, the arrow keys (Shift: one grid step), eight resize handles and a rotation handle on the frame, a readout of the size; moves and sizes are pulled to the other elements' edges and centres
    with the guide drawn (`Interact.Design`), and to the 8 px grid; the inspector has numeric fields with steppers for the exact value.
  - **Arranging**: align (six ways), distribute (two), group and ungroup, order (front, back, forward, backward), lock, hide.
  - **The view**: zoom at the pointer (Ctrl + wheel), `+` and `-`, `0` to fit the page, `1` for 100 %, `2` to the selection, pan (Space + drag, the middle button), rulers with a mark at the pointer, grid, snapping, the light or dark design
    theme, and *Preview* (P) in which the elements work.
  - **Clipboard and files**: copy, cut, paste and duplicate (the system clipboard carries a document of elements, so it works between tabs), open and save a document as JSON, the generated F# on screen and on the clipboard;
    the document is kept in the browser's storage and is there after a reload.
  - **Layers and inspector**: the layer list with visibility and lock per row; the inspector shows the page when nothing is selected, and the properties of the selection otherwise.
  - Checks, measured 2026-12-07: the session test has 102 (through the real hit tester and key path, under .NET and as WebAssembly), the Chromium test 73 (pixels, cursors, keys, the wheel, the clipboard keys, a reload, typing
    every kind of character into the inspector). The module is 620 202 bytes (not stripped).

### Fixed
- **The cursor follows the state, not the pointer's previous event** (fsharp-wasm-graphics 16031f0): the canvas host read the cursor from the scene that the last event met, so the move cross over an element showed only
  after the next movement. `Hit.Dispatcher.CursorIn` answers for the scene of the moment and the host asks it after a frame that an event made necessary. Found by the Chromium test.
- **The pointer stays where it is on the screen when the rulers go or the preview begins** (they move the corner the surface's coordinates start at by 20 px): the mark in the ruler and the readout in the status bar were 20 px
  off until the next movement. A check in the session test that fails without it.

- **Typing into the text of an element on the surface**: a second click on the selected element (or F2) puts a caret after its text and what is typed goes into it, with Backspace taking a character and not the
  element; Enter and Escape end it, and so does selecting another element. The typing is one step of the undo log. 11 more checks in the session test.
- **Layers**: the elements in the order they are stacked, the one in front first, as a list under the palette. A click on a row selects the element; dragged, it goes elsewhere in the stack (a mark between two rows
  says where, the same `Interact` drop as the palette's), and the keyboard does the same: Page Up and Page Down move the selected element one place (`Keyboard.step` of the same library), as do the Forward and Backward buttons
  of the inspector. Escape throws a drag away; a move is one step of the undo log. Every row is a control for assistive technology ("Layer 2 of 5: CheckBox · Remember me"). 14 checks in the session test, through the real
  hit tester and key path.
- **Undo and redo** (`Edit.History`): every change of the elements is one `Replace` of the whole set in the log of FSharp.Wasm.Edit, and the log
  keeps the selection too, so undoing an addition or a deletion puts it back where it was. The moves of one drag, the width of one drag, the
  keystrokes into one text and the nudges of one element are one step each. Buttons in the bar (disabled while there is nothing to undo or redo),
  and Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z) on the canvas.
- **Drag and drop from the palette** (`FSharp.Graphics.Interact`): an entry is dragged onto the surface, where a frame at the size the element will
  have shows where it lands; it lands where it is let go, on the 8 px grid, and is selected. A click on an entry still adds it (cascaded), Escape
  cancels a drag. The palette shows an icon per kind and the drag has a name tag at the pointer.
- **Keyboard and screen reader order**: the regions of the editor (toolbar, elements, surface, inspector) are semantic regions in that order, every
  element on the surface is one control with its name, and the designed pictures are hidden from the tab order (they are what is being designed).
- Checks, measured 2026-11-22: the session test has 24 checks (undo and redo, selection restore, the drag and drop paths, Escape, a click), the
  Chromium test 16 (undo and redo compared pixel for pixel below the bar, a palette drag, Ctrl+Z, Escape). The module is 245 369 bytes.

### Changed
- The libraries move to fsharp-wasm-graphics 4299f36 (a key before the first pointer movement is no longer dropped, a widget in a `ScrollView` can be reached, two keys within one frame each meet the state the one before made) and fsharp-wasm-runtime dc56bd7; the compiler to e820a4e. Unchanged by it, measured 2026-11-22: the Chromium test (16 checks) and the session test (24).
- The libraries are pinned at the revisions that have the keyboard and pointer routing the editor now relies on (fsharp-wasm-graphics 8f09eff:
  keys and the wheel go to the handlers of the current frame, `Role.None` hides a subtree; fsharp-wasm-runtime 5b1fd6a: Undo / Redo shortcuts;
  fsharp-wasm-core 529ec49: `Ops.insertAt`) and the compiler at 65d6d2e (a string as `seq<char>`, equality of `bool[]` and `byte[]`).
- **A first visual pass on the editor** (`src/WidgetEditor/View.fs`, the layout and every hit area are unchanged): the mark and the name
  "Widget Editor" instead of "GUI Builder — demo", a top bar with a gradient and a shadow, shadows of the side panels onto the surface,
  a palette that shows what each element looks like (a small icon per kind), value chips in the inspector and the kind of the selected
  element, handles on all four corners of the selection and a readout of its size, drawn above every element (a neighbour no longer
  covers them), a quieter grid with a stronger line every fourth cell, a hint on an empty surface, and no "Loaded." banner on the
  development page once the module runs. What the issue "Widget editor: make it look polished" still lists is open: numeric entry in
  the inspector, rulers, a layers list, undo/redo buttons, theme-level changes (those belong to fsharp-wasm-graphics). The module is now
  169 KB. The compiler pin moves to the revision that builds it (a generic union declared in the program was a type mismatch in the
  revision before).

### Added
- **Widget editor** (`src/WidgetEditor`): a visual editor for `FSharp.Graphics.Widgets` layouts — a palette, a design surface, an
  inspector, a preview mode and an export to F# — moved here from the GUI builder demo of fsharp-wasm-graphics. As a library it takes a
  time and a size and gives a `Scene` (`App.Build`), so any host can draw it.
- **Browser module** (`src/WidgetEditor.Browser`): `WidgetEditor.wasm`, 153 KB, built with `bash build/build.sh`; it draws through
  `FSharp.Graphics.Canvas` and `runtime/gfx.js`. Runs on the pages of fsharp-wasm-runtime.
- **Session test** (`tests/WidgetEditor.Session`): the scripted pointer and keyboard session (drag, palette click, key editing, Shift,
  Tab focus, arrow keys on a slider, slider click) through the real hit tester, seven checks, five screenshots.
- **Chromium test** (`tests/e2e/editor.mjs`) and a development page (`web/index.html`, `bash build/serve.sh`).
- CI: the .NET build and the session test on every push; the module compiled by the compiler (checked out at a fixed revision, its
  patched F# compiler cached) and driven in Chromium.
- Apache License 2.0 (`LICENSE`, `NOTICE`).

### Fixed
- The frame that marks the selected element took the pointer from it: a hit on a shape counts whatever its fill, and the frame was a rectangle with a stroke, so its inside was hit and a second press on a selected element never
  reached it. The frame is four thin edges now.
- 2026-12-24: the editor stands on `FSharp.Gui` (`lib/gui`) and no longer on `FSharp.Graphics.Widgets` of an older graphics; its pins (graphics, core, runtime) are the main commits of 2026-12-23. The list of commands is `Command` of the gui (`EditorCommands.all`, with `Commands.resolve`, `search`, `help` of the gui), the command palette is `Palette` of the gui with the editor's look (icon of the search, its words): `EditorCommand`'s own copies of the search, the keys and the palette are gone. A frame-for-frame comparison of nine states (start, palette empty, with a query, with a light moved, with no match, with an element selected and a query, the help, the context menu, a selection) against the build before: eight are the same pixel for pixel, the palette's query differs only in its caret (a drawn bar of the glyph's size instead of the glyph ▏: 19 to 55 pixels of at most 8 levels in 3 of the states, 25 in one).
