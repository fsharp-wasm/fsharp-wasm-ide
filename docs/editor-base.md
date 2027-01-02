# One editor base (characterisation, 2027-01-02)

Issue: fsharp-wasm-ide#14 (*the SCADA designer and the newsletter editor on the widget editor*).  Steps 1 and 2 of `fsharp-wasm-core/docs/consolidation.md`.  Nothing is changed by this page.  Read from the `develop` checkouts of 2027-01-02; the suites named were run against the local feed of that day.

## 1. What exists

| | widget editor (`fsharp-wasm-ide`) | newsletter designer (`fsharp-wasm-newsletter`) | "SCADA designer" (`fsharp-wasm-scada`) |
|---|---|---|---|
| **exists?** | yes: 2485 lines in 11 files | yes: `Newsletter.Core` 1 533 lines (`Studio.fs` 537, `Render.fs` 235, `Model.fs` 205, `Projects.fs` 126, `Profile.fs` 123 ...) and `Newsletter.Designer` 680 (`View.fs` 603) | **no**.  `Mimic` (400 lines) draws equipment (motor, pump, conveyor, crusher) **in code**; `Hmi` (318) and `ControlRoom` (458) are pages made by code; nothing edits a screen, nothing is saved, nothing is undone.  `fsharp-wasm-scada/AGENTS.md` names no designer |
| what is edited | a page of elements placed at `X, Y, W, H` (12 kinds) | a list of blocks in an email (9 kinds), a profile (brand, colours) | (nothing) |
| the item | `Node`: 16 fields, flat | `Block`: 13 fields (`Text`, `Text2`, `Url`, `Alt`, `Link`, `Align`, `Level`, `Size`, `Variant`), **flat list, no children**; `Document { Blocks; NextId ... }` | |
| ids | `Node.Id: int` (renumbered 1..n on open) | `Block.Id: int`, `Document.NextId` | |
| the kinds, as a table | partly: `Kind.hasText`, `hasWidth`... (cases on the kind, in `Model.fs`) | **yes**: `kinds` (name, key, label), `fieldsOf kind : FieldSpec list` (`Field`, `Label`, `Input` = `Line` / `Area` / `Choice` / `Range`, `Help`): *the codec, the inspector and the renderers all read these* | |
| the inspector | hand-made per kind in `Panels.fs` | generated from `fieldsOf` | |
| history | a `Graph.Timeline` over the design as a document (ide bec876c), limit 200, tape 400 | `Edit.History<Snapshot>` of `{ Doc; Profile }`, **one `Replace [0]` of the whole project per step**, folded by key, limit 100: the snapshot log that the widget editor had until 2027-01-01 (568 / 1972 / 6760 bytes a step by page size) | |
| drag and drop | `Interact` (graphics): pointer gestures on the scene | `Dnd.fs` (29 lines) over `Edit.Ops.drop`/`insertAt` and `Interact.Session` | |
| file | JSON version 2 (an `Info.Element`), version 1 readable | JSON of its own (`Codec.fs`, 68 lines), a **library** of projects in local storage (`Projects.fs`: index + a key per project), legacy single-project key | |
| renderer | `FSharp.Gui.Screen` on the scene graph: a canvas | **HTML for email and web** (`Render.fs`, the `Ui` library of core) shown in a **sandboxed iframe**; the designer itself is DOM (`View.fs`, `Browser.Html`) | |
| the loop | `App` (a class that holds the model, the `Timeline` and the effects), `Model.update` pure | `Studio.update : Msg -> Model -> Model * Effect list`, **pure, effects as a union `Effect`** (`Save`, `Load`, `Clipboard`, `SaveFile`, `ToPreview`, `ScrollBy`, `NextFrame` ...); the page (`NewsletterDesigner.fs`) turns each into a command of **`Browser.Elmish.Core`** | |
| tests | session test (headless, pointer and keys through the real hit tester: 105 checks; plus e2e) | `Tests.fs`: 87 (Studio, Codec, Lint, Render ...), .NET 87/87 on 2027-01-02 | SCADA suite 145/145 (none about editing) |
| checkouts build on ide | — | **no**: no reference to `fsharp-wasm-ide` in any project, script or workflow | **no** |

So **ide#14 is half about something that does not exist**: there is no SCADA designer to move.  What SCADA has is a symbol library drawn in code.  And the newsletter designer is not a copy of the widget editor that can be moved onto its code: it is a **DOM** editor of a **different document** (an email) whose output is HTML.

## 2. What is the same (the union), and what exists twice

The same, in both editors (a list that fits one base):

1. **A document of items with ids and a kind**: blocks / nodes, a `NextId`, selection of one or several by id.
2. **A table of kinds with a schema of fields** (the newsletter has it as data, the widget editor as cases): kind → fields → input (line, text area, choice, range).  One table would give the inspector, the codec and the defaults.
3. **Structural edits as operations**: insert from a palette, move by drop, delete, duplicate, with the off-by-one of a move solved once (`Edit.Ops.drop`, `insertAt`).
4. **A history** that folds the keystrokes of one field into one step.
5. **JSON in, JSON out**, with a format marker and a version, older files still opening.
6. **Effects as data** (newsletter `Effect`; widget editor `Effects` record of functions): save, clipboard, file, measure.

What exists **twice** (measured or read):

| | copy A | copy B | state |
|---|---|---|---|
| the history | widget editor: `Graph.Timeline` (done) | newsletter: `Edit.History` of whole-project snapshots | the newsletter one is the log that cost 47 to 109 times the page; same remedy |
| the kind table with a field schema | newsletter `kinds` + `fieldsOf` | widget editor `Kind.has*` + `Panels.fs` | two ways; the newsletter's is the better model |
| the file | widget editor: an `Info.Element` | newsletter: a record codec | two ways |
| the loop | widget editor: `App` + pure `Model.update` on `FSharp.Gui.Host` | newsletter: `Studio.update` with `Effect` data on `Browser.Elmish.Core` | core#32 (`FSharp.Wasm.Elmish`) covers both |
| the renderer | scene graph (canvas) | HTML (email, web, a sandbox) | **different on purpose**: an email is HTML |

**A correction of a line of mine** (core `docs/elmish.md`, 2027-01-01, from the checkouts then beside me): `Browser.Elmish` has **one** application, this newsletter designer (`NewsletterDesigner.fs` opens `Browser.Elmish.Core`), besides the eight demos of the runtime, not none.  Its `Studio.update` already returns its effects as a union, which is the design of `FSharp.Wasm.Elmish.Cmd` (data that a host performs): moving it is translating `Effect` into `Cmd.Call`/`Run` and swapping the argument order of `update`.

## 3. Proposal (to be agreed before code)

**One base is not one editor.**  What can be shared is below the renderer, and it is smaller than "move the newsletter onto the widget editor":

1. **A kind table with a field schema** in the lowest layer both can reach (`FSharp.Wasm.Info`, next to `Element`: kind → `FieldSpec list` → default element → an inspector description as data).  The newsletter's `fieldsOf` is the model; the widget editor's cases move into it.  Consumers: the newsletter's inspector, the widget editor's inspector (`Panels.fs`), the codecs.
2. **The newsletter's history onto `Timeline`** over its document as an `Info.Element` (`Page`-like `Issue` in the newsletter repository), exactly as the widget editor's (ide bec876c).  The measure to print first: bytes of 100 steps, before and after, on a sample issue (the newsletter's own `Sample.issue`).
3. **The newsletter's loop onto `FSharp.Wasm.Elmish`** (its `Effect` is already the `Cmd`): a commit of its own, `Browser.Elmish.Loop`, its 87 tests and the page as the proof.  This retires the last application of `Browser.Elmish.Core` (the maintainer's go for deleting the package is then asked).
4. **The newsletter's file as a document** (`Info.Element` + `Doc`) **last**, with the old JSON readable (a test opens a file saved by the old codec), and the library of projects on `Persist`/`Store` (not started).
5. **The SCADA designer is a new project, not a move**: when it is wanted, it is an editor of `Mimic` symbols on the kind table of 1 and the renderer of `FSharp.Gui.Screen` (symbols as kinds `ui.motor`, `ui.pump`...).  It does not exist and is **not** part of this issue's work: the issue should say so; the SCADA owner (the coordinator) decides whether to open it.

What is **not** shared, on purpose: the renderer.  The widget editor draws a scene on a canvas; the newsletter draws HTML for email clients and shows it in a sandbox.  A common base that hid that would be a common base that could not serve either.

## 4. Order, with first consumers and the check of each step

| # | step | first consumer | check |
|---|---|---|---|
| 1 | the kind table with a field schema in `Info` | the newsletter inspector (generated from it: the same output as `fieldsOf` today), then the widget editor's | newsletter 87 tests; the widget editor's session test; the inspector of each before and after |
| 2 | newsletter history on `Timeline` | newsletter | its Studio tests (53) unchanged; bytes of 100 steps printed before and after |
| 3 | newsletter loop on `FSharp.Wasm.Elmish` | newsletter | 87 tests; the page in Chromium as for the runtime demos |
| 4 | newsletter file as a document | newsletter | a file of the old codec opens; project library unchanged |
| 5 | SCADA designer | — | only when asked |

Steps 2 to 4 are in the newsletter repository: **its session owns it** (the coordinator knows whether there is one); I ask before I touch it.  Step 1 is core and ide, free.

## 5. Not measured

The bytes of the newsletter's snapshot log (step 2 prints them first); that the widget editor's inspector can be generated from a schema without a change of the screen (step 1 checks it by screenshot, as AGENTS.md 13 asks); whether other applications hold an editing model of their own (`teach`, `logistic` and the workflow editor were not read for this page).

## 6. Step 4 characterised: the newsletter's file and its library (2027-01-02)

**The file** (`Codec.fs`, 68 lines): `{ "format": "fsharp-wasm-newsletter/1", "document": { name, subject, preheader, lang, blocks: [ { type, <the fields that the kind uses> } ] }, "profile": ... }`.  Blocks carry **no id** (renumbered 1..n on load: `NextId = blocks.Length + 1`), the fields written are those of the kind's schema (the codec reads `fieldsOf`: since step 1 this is the schema's keys), numbers are clamped on load, a block of an unknown type is skipped and the rest kept, a file without `profile` gets the default.  The format says its kind and a "1" in one string; there is **no envelope and no version field**.

**The library** (`Projects.fs`, 126 lines, pure): an **index** (`Meta`: id, name, subject, block count, created, modified; ids `p1`, `p2` ..., the next one above the largest in use) under the key `fsharp-wasm-newsletter/projects`, each project under `fsharp-wasm-newsletter/project/<id>`, and the **single project of older versions** under `fsharp-wasm-newsletter/project` (`legacyKey`, migrated on `Boot`).  The host (`NewsletterDesigner.fs`) carries out `Save`, `SaveIndex`, `Load` and `Erase` on `Browser.Storage.Local` **directly**; the time comes from the host (`Saved(id, now)`).

**What exists twice with the core** (`FSharp.Wasm.Store`, 662 lines, core docs/store.md, used by the accounting page and the SaaS demo):

| the newsletter | `FSharp.Wasm.Store` |
|---|---|
| keys under `fsharp-wasm-newsletter/...` in `localStorage` only | `Store.prefixed "fsharp-wasm-newsletter/" inner` over **memory, localStorage, IndexedDB, files, SurrealDB**, chosen by the page's address (`Browser.Stores.ofLocation`) |
| `"format": "fsharp-wasm-newsletter/1"`, no version | `Envelope.wrap kind version` / `unwrap`: a text of another kind or a newer version is refused with a reason, not guessed at |
| saves on each commit of the model (the host answers `Save`) | `Autosaver` (a quiet moment, never longer than a maximum wait), `Document` (nothing is saved before the load has answered; a refused text is kept as `<key>.refused`) |
| errors of `localStorage` (full, private window) not handled: the host would throw | every operation answers `Result`; `Store.unavailable reason` |
| the library is an index plus a key per project | the same shape (a document per key); the index is the newsletter's own |

**Proposal for step 4** (two commits, each with the proofs named):

1. **The file as an envelope and an `Info` document**: `Envelope.wrap "fsharp-wasm-newsletter" 2 <the document as an element tree>`, with **version 1 readable** (a test opens a file saved by the old codec, including the fixtures of `Tests.fs` and a file without `profile`); the project is an `Info.Element` (`issue` over `block` elements over the schema's keys, and the profile).  Proof: the suite, the goldens of the email and the web page (same bytes), an old-file fixture.
2. **The library on `Store`** (`Store.prefixed`, `Browser.Stores.ofLocation`): `Save`/`Load`/`Erase` become store operations; the index stays the newsletter's.  Proof: the page test (`tests/e2e/designer.mjs`, 119 checks, identical), a project saved by the **old** build opens in the new one (a localStorage fixture in the e2e), the legacy key still migrates.  First gain for a person: `?store=indexeddb` works (documents of many megabytes), and a full `localStorage` no longer stops the designer.

**Not decided here**: whether the history moves with the file (step 2 is closed: it stays `Edit.History` while the model is a value), and whether the library's index should be a document of the store (a list of names) rather than the newsletter's `Meta` list: it is small and its own, and stays.

## 7. Status, 2027-01-02

| step | state | where |
|---|---|---|
| 1 kind table with a field schema in `Info` | **done**: `Info.Schema` (core e201b91); the newsletter's inspector reads it (goldens: the same bytes) | newsletter 4e85f2c to 51a6b1b |
| 2 the newsletter's history on `Timeline` | **not done, on purpose**: a pure model of values with a log bounded at 100 steps (872 bytes a step on a 10-block issue) stays on `Edit.History` (core `histories.md` sec. 9 and 11); it moves when its model is a `Doc` | core 926cc1c |
| 3 the newsletter's loop on `FSharp.Wasm.Elmish` | **done**: page test 119 checks identical; the last application of `Browser.Elmish.Core` | newsletter bfad24a |
| 4a the file as an envelope of an element tree | **done**: `Envelope` version 2 over `Info.ElementJson` (core 0bf32d0); the first format still opens (two files written by the old codec as literals); a newer version or another kind is refused with the reason | newsletter 207b312 |
| 4b the library on `Store` | **done**: the host uses `Browser.Stores.ofLocation ""` (the old keys are the keys); a store that fails is told to the person; `?store=indexeddb` works (page test: survives a reload, nothing in localStorage) | newsletter 48c36a0 |
| 5 the SCADA designer | **does not exist**; a new project if asked | — |

Measured with the page test (Chromium, compiler 0.2.10, local feed): 119 checks before and after steps 1 to 3 (identical output), 123 after 4b (119 identical, 4 new).  The module of the designer: 626 815 bytes before step 3, 629 991 after it, 711 712 after 4a and 748 413 after 4b (Info, Graph, Store and the IndexedDB store come in).
**Compressed** (Node `zlib`, 2027-01-02; the module as a server sends it): before steps 4a and 4b 629 991 bytes raw, 192 465 gzip (level 9), 148 357 brotli; after them 748 413 raw, 216 034 gzip, 165 601 brotli: **+19 % raw, +12.2 % gzip, +11.6 % brotli**.  The added code compresses better than the old (Info, Graph and Store are code of a kind the module already had), so what a person downloads grows by about 24 KB gzipped.
**Left for after the platform round:** the widget editor takes `Info.ElementJson` for its file (it keeps a private copy until the packages carry it), and the pinned legs of the newsletter turn green with the round's `FwVersion`.
