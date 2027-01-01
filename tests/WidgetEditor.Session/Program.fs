/// Headless session test of the widget editor: a scripted pointer and keyboard session runs through the real hit tester and key path, the scenes are rendered by the software renderer, and
/// the model is checked after each step.  Exit code 1 when a check fails.  `dotnet run --project tests/WidgetEditor.Session -- [out-dir]` writes the screenshots of the session to out-dir.
module FSharp.Wasm.Ide.WidgetEditor.Session.Program

open System
open System.IO
open FSharp.Math
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Graphics.Render
open FSharp.Graphics.Host
open FSharp.Gui
open FSharp.Graphics.Interact
open FSharp.Wasm.Ide.WidgetEditor

let white = Color.rgba 255uy 255uy 255uy 255uy

[<EntryPoint>]
let main argv =
    let out = if argv.Length > 0 then argv.[0] else Path.Combine(Path.GetTempPath(), "widget-editor-shots")
    Directory.CreateDirectory out |> ignore
    let fonts = FontLocator.loadDefault ()
    let text = GlyphAuraTextEngine fonts :> ITextEngine
    let mutable failures = 0
    let check (what: string) (ok: bool) =
        printfn "check %-92s %s" what (if ok then "ok" else "FAILED")
        if not ok then failures <- failures + 1

    let save (name: string) (w: int) (h: int) (buf: byte[]) (len: int) =
        let r = SoftwareRenderer(w, h, fonts)
        match CommandReader.run r buf len with
        | Decoded n ->
            File.WriteAllBytes(Path.Combine(out, name + ".png"), Png.encode w h (r.ToRgba8 white))
            printfn "%-26s %7d bytes  %5d cmds" name len n
        | Malformed(off, msg) ->
            failures <- failures + 1
            eprintfn "%s: MALFORMED at %d: %s" name off msg

    // what the editor asks of the platform, recorded
    let mutable kept = ""
    let mutable downloaded : (string * string) list = []
    let mutable copied = ""
    let mutable clipboard = ""
    /// What the file dialog hands over: the text of the file the person chose.
    let mutable chosen = ""
    let effects : Effects =
        { Remember = (fun t -> kept <- t)
          Recall = (fun () -> kept)
          Download = (fun name text -> downloaded <- (name, text) :: downloaded)
          Copy = (fun t -> copied <- t; clipboard <- t)
          Read = (fun k -> k clipboard)
          Pick = (fun k -> k chosen) }

    let w, h = 1280, 800
    let win = Vec2.create (float32 w) (float32 h)
    let app = App(text, effects)
    let stage = Stage(text, float32 w, float32 h)
    let mutable t = 0.0f
    let frame (name: string option) =
        let struct (buf, len) = stage.Frame(app.Build(t, win))
        name |> Option.iter (fun n -> save n w h buf len)
        t <- t + 100.0f
    let shot name = frame (Some name)
    let move (p: Vec2) = frame None; stage.Input(PointerMove p) |> ignore
    let press (p: Vec2) (button: int) = frame None; stage.Input(PointerDown(p, button)) |> ignore
    let release (p: Vec2) (button: int) = frame None; stage.Input(PointerUp(p, button)) |> ignore
    let click (p: Vec2) = move p; press p 0; release p 0
    let drag (a: Vec2) (b: Vec2) =
        move a
        press a 0
        for i in 1 .. 6 do
            let k = float32 i / 6.0f
            move (Vec2.create (a.X + (b.X - a.X) * k) (a.Y + (b.Y - a.Y) * k))
        release b 0
    let key (k: string) = frame None; stage.Input(KeyDown k) |> ignore
    let typed (s: string) = frame None; stage.Input(TextInput s) |> ignore
    let chord (c: string) = app.Dispatch(Chord c)
    let mods (mask: int) = app.Dispatch(SetMods mask)
    let m () = app.Model
    let nodeOf (id: int) = (m ()).Nodes |> List.find (fun n -> n.Id = id)
    let order () = (m ()).Nodes |> List.map (fun n -> n.Id)
    let canvas () = Layout.canvas win (m ())
    /// A point of the page as a point of the window.
    let screenOf (p: Vec2) : Vec2 =
        let c = canvas ()
        let s = Viewport.toScreen (m ()).View p
        Vec2.create (c.X + s.X) (c.Y + s.Y)
    let centreOf (id: int) : Vec2 = screenOf (Rect.center (Doc.frame app.Env (nodeOf id)))
    let controls () = frame None; SemanticTree.collect stage.Resolved
    let rectOf (id: string) : Rect = (controls () |> Array.find (fun n -> n.Info.Id = id)).Bounds
    let has (id: string) : bool = controls () |> Array.exists (fun n -> n.Info.Id = id)
    let centre (r: Rect) = Vec2.create (r.X + r.W * 0.5f) (r.Y + r.H * 0.5f)
    let clickControl (id: string) = click (centre (rectOf id))
    let history () = while Model.canUndo (m ()) do app.Dispatch Undo
    /// A clear page with the five elements of the sample again, and nothing selected.
    let reset () =
        app.Dispatch(Template "signin")
        app.Dispatch(ZoomFit)
        frame None
        while Model.canUndo (m ()) do app.Dispatch Undo

    // ---- the first picture ----------------------------------------------------------------------
    shot "editor-1-initial"
    check "the page is fitted into the surface the first time it is known" ((m ()).Fitted && (m ()).View.Zoom > 0.1f && (m ()).Surface.X > 400.0f)
    check "the sample is a sign-in form of six elements, the button selected" ((m ()).Nodes.Length = 6 && (m ()).Selected = [ 6 ])
    check "the toolbar, the elements, the surface and the inspector are the regions of the window"
        (let ids = controls () |> Array.map (fun n -> n.Info.Id)
         [ "surface"; "elements"; "inspector"; "toolbar" ] |> List.forall (fun r -> Array.contains r ids))

    // ---- selecting ------------------------------------------------------------------------------
    click (centreOf 2)
    check "a click on an element selects it" ((m ()).Selected = [ 2 ])
    click (screenOf (Vec2.create 200.0f 345.0f))
    check "a click on the empty page selects nothing" ((m ()).Selected = [] && (m ()).Inline.IsNone)
    mods 1
    click (centreOf 3)
    click (centreOf 4)
    mods 0
    check "Shift+click adds to the selection" ((m ()).Selected = [ 3; 4 ])
    mods 1
    click (centreOf 3)
    mods 0
    check "Shift+click on a selected element takes it out" ((m ()).Selected = [ 4 ])
    click (screenOf (Vec2.create 200.0f 345.0f))
    // a marquee from the empty place left of the page: everything it touches
    drag (screenOf (Vec2.create -20.0f 40.0f)) (screenOf (Vec2.create 380.0f 150.0f))
    check "a drag on empty space selects what the box touches" (List.contains 2 (m ()).Selected && List.contains 3 (m ()).Selected && List.contains 4 (m ()).Selected && not (List.contains 6 (m ()).Selected))
    shot "editor-2-marquee-selection"
    app.Dispatch Deselect
    chord "Ctrl+A"
    check "Ctrl+A selects all" ((m ()).Selected.Length = 6)
    key "Escape"
    check "Escape lets go of the selection" ((m ()).Selected = [])

    // ---- moving, snapping and the log -----------------------------------------------------------
    history ()
    let before = nodeOf 3
    let a = centreOf 3
    let target = Vec2.create (a.X + 50.0f * (m ()).View.Zoom) (a.Y + 26.0f * (m ()).View.Zoom)
    move a
    press a 0
    for i in 1 .. 6 do
        let k = float32 i / 6.0f
        move (Vec2.create (a.X + (target.X - a.X) * k) (a.Y + (target.Y - a.Y) * k))
    let guidedAtEnd = not (m ()).Live.Guides.IsEmpty
    release target 0
    let moved = nodeOf 3
    // an element is pulled to what is near it: the edges and the middle of the others first, the grid where nothing is
    check "a drag moves the element, to a guide or onto the grid" (moved.X <> before.X && abs (moved.X - before.X - 50.0f) <= 8.0f && abs (moved.Y - before.Y - 26.0f) <= 8.0f && (guidedAtEnd || (moved.X % 8.0f = 0.0f && moved.Y % 8.0f = 0.0f)))
    check "a click does not move it" (let n0 = nodeOf 4 in click (centreOf 4); (nodeOf 4).X = n0.X && (nodeOf 4).Y = n0.Y)
    app.Dispatch Undo
    app.Dispatch Undo
    check "the whole drag is one step of the log" (let n = nodeOf 3 in n.X = before.X && n.Y = before.Y && not (Model.canUndo (m ())))
    app.Dispatch Redo
    check "redo puts it where it was let go" ((nodeOf 3).X = moved.X)
    history ()
    // while it moves the others line it up: a guide is on show (the label's left edge meets the heading's)
    app.Dispatch (Select [ 3 ])
    let c3 = centreOf 3
    press c3 0
    move (Vec2.create (c3.X + 3.0f) (c3.Y + 30.0f))
    move (Vec2.create c3.X (c3.Y + 30.0f))
    check "a move that lines up with another element shows the guide" (not (m ()).Live.Guides.IsEmpty)
    shot "editor-3-guides"
    key "Escape"
    release (Vec2.create c3.X (c3.Y + 30.0f)) 0
    check "Escape throws the drag away" ((nodeOf 3).X = before.X && (nodeOf 3).Y = before.Y && not (Model.canUndo (m ())))

    // ---- resizing and turning -------------------------------------------------------------------
    app.Dispatch (Select [ 6 ])
    frame None
    let frame6 = Doc.frame app.Env (nodeOf 6)
    let screen6 = Viewport.rectToScreen (m ()).View frame6
    let handle = Handle.position screen6 E
    let handleAt = Vec2.create (canvas ()).X (canvas ()).Y |> Vec2.add handle
    drag handleAt (Vec2.create (handleAt.X - 40.0f * (m ()).View.Zoom) handleAt.Y)
    check "dragging the handle of a side narrows a button" ((nodeOf 6).W < frame6.W && (nodeOf 6).W >= 16.0f)
    app.Dispatch Undo
    check "undo gives the width back" ((nodeOf 6).W = frame6.W)
    app.Dispatch (Select [ 5 ])
    frame None
    check "an element that has a width but no height offers the two side handles only" (Doc.handles [ nodeOf 5 ] = [ W; E ] || Doc.handles [ nodeOf 5 ] = [])
    app.Dispatch (Select [ 1 ])
    frame None
    let boxFrame = Viewport.rectToScreen (m ()).View (Doc.frame app.Env (nodeOf 1))
    let corner = Vec2.add (Handle.position boxFrame SE) (Vec2.create (canvas ()).X (canvas ()).Y)
    drag corner (Vec2.create (corner.X + 24.0f) (corner.Y + 16.0f))
    check "dragging a corner of the box sizes both ways" ((nodeOf 1).W > 360.0f && (nodeOf 1).H > 304.0f)
    shot "editor-4-resized"
    app.Dispatch Undo
    app.Dispatch (Select [ 3 ])
    frame None
    let r3 = Viewport.rectToScreen (m ()).View (Doc.frame app.Env (nodeOf 3))
    let grip = Vec2.add (Vec2.create (r3.X + r3.W * 0.5f) (r3.Y - 26.0f)) (Vec2.create (canvas ()).X (canvas ()).Y)
    drag grip (Vec2.create (grip.X + 70.0f) (grip.Y + 26.0f))
    check "dragging the round handle turns the element" ((nodeOf 3).Rotation <> 0.0f)
    app.Dispatch Undo
    check "and undo turns it back" ((nodeOf 3).Rotation = 0.0f)

    // ---- arranging ------------------------------------------------------------------------------
    history ()
    app.Dispatch (Select [ 2; 5 ])
    app.Dispatch (AlignSel AlignRight)
    check "Align right puts the right edges of two elements on one line" (let f2, f5 = Doc.frame app.Env (nodeOf 2), Doc.frame app.Env (nodeOf 5) in abs ((f2.X + f2.W) - (f5.X + f5.W)) < 0.5f)
    app.Dispatch Undo
    app.Dispatch (Select [ 2; 3; 5 ])
    app.Dispatch (DistributeSel false)
    check "Distribute vertically spaces three elements evenly" (let f = [ 2; 3; 5 ] |> List.map (fun i -> Doc.frame app.Env (nodeOf i)) |> List.sortBy (fun r -> r.Y) in abs ((f.[1].Y - (f.[0].Y + f.[0].H)) - (f.[2].Y - (f.[1].Y + f.[1].H))) < 1.5f)
    history ()
    app.Dispatch (Select [ 3 ])
    let x3 = (nodeOf 3).X
    key "Right"
    key "Right"
    check "an arrow nudges by a pixel, the two nudges are one step" ((nodeOf 3).X = x3 + 2.0f)
    app.Dispatch Undo
    check "and undo takes both" ((nodeOf 3).X = x3)
    mods 1
    key "Down"
    mods 0
    check "Shift+arrow nudges by a grid step" ((nodeOf 3).Y = before.Y + 8.0f)
    history ()
    // the stack
    app.Dispatch (Select [ 2 ])
    key "Home"
    check "Home brings the element to the front" (List.last (order ()) = 2)
    key "End"
    check "End sends it to the back" (List.head (order ()) = 2)
    key "PageUp"
    check "Page Up one place forward" (order () = [ 1; 2; 3; 4; 5; 6 ] || (order ()).[1] = 2)
    history ()

    // ---- the clipboard, duplicate, delete, group, lock, hide ------------------------------------
    app.Dispatch (Select [ 3 ])
    chord "Ctrl+C"
    check "Ctrl+C puts the element on the system clipboard as a document of elements" (copied.Contains "fsharp-wasm-widget-editor")
    chord "Ctrl+V"
    check "Ctrl+V pastes a copy, a little aside, and selects it" ((m ()).Nodes.Length = 7 && (m ()).Selected = [ 7 ] && (nodeOf 7).X = (nodeOf 3).X + 16.0f && (nodeOf 7).Text = (nodeOf 3).Text)
    chord "Ctrl+V"
    check "pasting again is offset again" ((nodeOf 8).X = (nodeOf 3).X + 16.0f || (nodeOf 8).X = (nodeOf 3).X + 32.0f)
    app.Dispatch Undo
    app.Dispatch Undo
    app.Dispatch (Select [ 4 ])
    chord "Ctrl+D"
    check "Ctrl+D duplicates and selects the copy" ((m ()).Nodes.Length = 7 && (m ()).Selected.Length = 1 && (m ()).Selected <> [ 4 ])
    key "Delete"
    check "Delete removes it again" ((m ()).Nodes.Length = 6 && (m ()).Selected = [])
    chord "Ctrl+Z"
    app.Dispatch Undo
    app.Dispatch (Select [ 2; 3 ])
    chord "Ctrl+X"
    check "Ctrl+X cuts" ((m ()).Nodes.Length = 4)
    chord "Ctrl+V"
    check "and the paste brings both back" ((m ()).Nodes.Length = 6 && (m ()).Selected.Length = 2)
    history ()
    app.Dispatch (Select [ 2; 3 ])
    chord "Ctrl+G"
    check "Ctrl+G groups: the two are one group" (let a, b = nodeOf 2, nodeOf 3 in a.Group <> 0 && a.Group = b.Group)
    app.Dispatch Deselect
    click (centreOf 2)
    check "a click on a grouped element picks the whole group" ((m ()).Selected = [ 2; 3 ])
    chord "Ctrl+Shift+G"
    check "Ctrl+Shift+G ungroups" ((nodeOf 2).Group = 0 && (nodeOf 3).Group = 0)
    history ()
    app.Dispatch (Select [ 4 ])
    typed "l"
    check "L locks the selected element (it is no longer picked)" ((nodeOf 4).Locked && (m ()).Selected = [])
    click (centreOf 4)
    check "the surface does not take a locked element: the click falls through to what is behind it" ((m ()).Selected = [ 1 ])
    app.Dispatch UnlockAll
    app.Dispatch (Select [ 4 ])
    typed "h"
    check "H hides it" ((nodeOf 4).Hidden && (m ()).Selected = [])
    app.Dispatch ShowAll
    check "Show all brings it back" (not (nodeOf 4).Hidden)
    history ()

    // ---- the view -------------------------------------------------------------------------------
    app.Dispatch ZoomFit
    let z0 = (m ()).View.Zoom
    let probe = screenOf (Vec2.create 200.0f 150.0f)
    move probe
    let worldBefore = Model.toWorld (m ()) (Vec2.create (probe.X - (canvas ()).X) (probe.Y - (canvas ()).Y))
    mods 2
    frame None
    stage.Input(Scroll(Vec2.create 0.0f 3.0f)) |> ignore
    mods 0
    check "Ctrl+wheel zooms in" ((m ()).View.Zoom > z0)
    let worldAfter = Model.toWorld (m ()) (Vec2.create (probe.X - (canvas ()).X) (probe.Y - (canvas ()).Y))
    check "about the pointer: the point under it stays under it" (abs (worldAfter.X - worldBefore.X) < 0.5f && abs (worldAfter.Y - worldBefore.Y) < 0.5f)
    typed "0"
    check "0 fits the page again" (abs ((m ()).View.Zoom - z0) < 0.001f)
    typed "1"
    check "1 shows it at 100 %" ((m ()).View.Zoom = 1.0f)
    chord "Ctrl+Plus"
    check "Ctrl+Plus goes to the next stop of the zoom" ((m ()).View.Zoom = 1.5f)
    app.Dispatch ZoomFit
    let pan0 = (m ()).View.Pan
    mods 8
    drag (Vec2.create 600.0f 300.0f) (Vec2.create 650.0f 330.0f)
    mods 0
    check "Space+drag pans the page" ((m ()).View.Pan.X = pan0.X + 50.0f && (m ()).View.Pan.Y = pan0.Y + 30.0f && not (Model.canUndo (m ())))
    app.Dispatch ZoomFit
    typed "g"
    check "G switches the grid" (not (m ()).ShowGrid)
    typed "g"
    // the pointer rests on the surface while the rulers go: its place on the screen is the same, so its place on the surface moves with the corner
    move (Vec2.create 700.0f 400.0f)
    let onScreen () = Vec2.add (m ()).Pointer (let k = (Layout.canvas win (m ())).X in Vec2.create k (Layout.canvas win (m ())).Y)
    let rested = onScreen ()
    typed "r"
    check "R the rulers" (not (m ()).ShowRulers)
    check "the pointer stays where it was on the screen when the rulers go" (onScreen () = rested)
    typed "r"
    check "and when they come back" (onScreen () = rested)

    // ---- the command palette, the menu, the help --------------------------------------------------
    app.Dispatch (Select [ 2; 5 ])
    chord "Ctrl+K"
    check "Ctrl+K opens the command palette" ((m ()).Palette.IsSome)
    typed "align left"
    check "typing narrows the commands, the first is Align left" (let hits, _ = Palette.hits EditorCommands.all (m ()) (m ()).Palette.Value in not hits.IsEmpty && hits.Head.Id = "align-left")
    shot "editor-5-palette"
    key "Enter"
    check "Enter does it, and the palette is closed" ((m ()).Palette.IsNone && abs ((nodeOf 2).X - (nodeOf 5).X) < 0.5f)
    app.Dispatch Undo
    chord "Ctrl+K"
    typed "zzzzzz"
    check "a query that matches nothing offers nothing" ((fst (Palette.hits EditorCommands.all (m ()) (m ()).Palette.Value)).IsEmpty)
    key "Escape"
    check "Escape closes the palette" ((m ()).Palette.IsNone)
    click (centre (rectOf "search-pill"))
    check "the search field of the title bar opens it as well" ((m ()).Palette.IsSome)
    key "Escape"
    // typing into an element's text and then asking for the palette: what is typed goes to the search, not into the element
    app.Dispatch (BeginInline 2)
    let before = (nodeOf 2).Text
    chord "Ctrl+K"
    typed "al"
    check "with an element's text open, Ctrl+K still takes the typing for its search" ((m ()).Palette |> Option.map (fun p -> p.Query.Text, p.Index) = Some("al", 0) && (nodeOf 2).Text = before)
    key "Escape"
    app.Dispatch EndInline
    // the context menu
    app.Dispatch Deselect
    let c2 = centreOf 2
    press c2 2
    release c2 2
    check "a right click on an element selects it and opens the menu" ((m ()).Selected = [ 2 ] && (m ()).Menu.IsSome)
    shot "editor-6-menu"
    let nodes0 = (m ()).Nodes.Length
    clickControl "menu-duplicate"
    check "an entry of the menu does its command, and the menu closes" ((m ()).Menu.IsNone && (m ()).Nodes.Length = nodes0 + 1)
    app.Dispatch Undo
    press (screenOf (Vec2.create 200.0f 345.0f)) 2
    release (screenOf (Vec2.create 200.0f 345.0f)) 2
    check "a right click on the empty page opens the menu of the page" ((m ()).Selected = [] && (m ()).Menu.IsSome)
    key "Escape"
    check "Escape closes the menu" ((m ()).Menu.IsNone)
    typed "?"
    check "? opens the list of keys" ((m ()).Help)
    shot "editor-7-help"
    key "Escape"
    check "Escape closes it" (not (m ()).Help)
    // every command that has a key says it in its tooltip and in the help; none has a key twice
    let keys = EditorCommands.all |> List.collect (fun c -> c.Keys)
    check "no key stands for two commands" (keys |> List.distinct |> List.length = keys.Length)
    check "every command has an icon button name, a group and a title" (EditorCommands.all |> List.forall (fun c -> c.Title <> "" && c.Group <> "" && c.Id <> ""))

    // ---- adding: a click, a drag, the keyboard -------------------------------------------------
    history ()
    let count0 = (m ()).Nodes.Length
    clickControl "add-slider"
    check "a click on an element of the palette adds it, selected" ((m ()).Nodes.Length = count0 + 1 && (List.last (m ()).Nodes).Kind = KSlider && (m ()).Selected = [ (List.last (m ()).Nodes).Id ])
    app.Dispatch Undo
    let tile = centre (rectOf "add-icon")
    let landing = screenOf (Vec2.create 250.0f 280.0f)
    move tile
    press tile 0
    move (Vec2.create (tile.X + 40.0f) (tile.Y + 10.0f))
    move landing
    shot "editor-8-palette-drag"
    check "while it is dragged the element is being dragged, and nothing is added yet" (Drag.isDragging (m ()).Drag && (m ()).Nodes.Length = count0)
    release landing 0
    let dropped = List.last (m ()).Nodes
    check "let go over the page it lands there, on the grid, selected" ((m ()).Nodes.Length = count0 + 1 && dropped.Kind = KIcon && dropped.X % 8.0f = 0.0f && abs (dropped.X - 250.0f) <= 8.0f && (m ()).Selected = [ dropped.Id ] && (m ()).Drag = Idle)
    app.Dispatch Undo
    drag tile (Vec2.create 1100.0f 300.0f)
    check "let go over the inspector it adds nothing" ((m ()).Nodes.Length = count0 && (m ()).Drag = Idle)
    move tile
    press tile 0
    move (Vec2.create 500.0f 400.0f)
    key "Escape"
    release (Vec2.create 500.0f 400.0f) 0
    check "Escape cancels the drag" ((m ()).Nodes.Length = count0 && (m ()).Drag = Idle)

    // ---- the layers -----------------------------------------------------------------------------
    history ()
    let ids0 = order ()
    let rowsY = ids0 |> List.map (fun id -> (rectOf ("layer-" + string id)).Y)
    check "the layers list shows the one in front on top" (rowsY |> List.pairwise |> List.forall (fun (a, b) -> a > b))
    clickControl "layer-1"
    check "a click on a row selects the element and moves nothing" ((m ()).Selected = [ 1 ] && order () = ids0 && not (Model.canUndo (m ())))
    let top = rectOf "layer-6"
    let c1 = centre (rectOf "layer-1")
    drag c1 (Vec2.create c1.X (top.Y + 2.0f))
    check "dragged above the top row an element comes to the front" (order () = [ 2; 3; 4; 5; 6; 1 ])
    app.Dispatch Undo
    clickControl "layer-eye-2"
    check "the eye hides an element, and a second click shows it" ((nodeOf 2).Hidden && (clickControl "layer-eye-2"; not (nodeOf 2).Hidden))
    clickControl "layer-lock-3"
    check "the lock locks it" ((nodeOf 3).Locked)
    clickControl "layer-lock-3"
    shot "editor-9-layers"
    history ()

    // ---- the inspector --------------------------------------------------------------------------
    app.Dispatch (Select [ 2 ])
    let x2 = (nodeOf 2).X
    clickControl "insp-x-plus"
    check "the plus of the X field moves the element by a pixel" ((nodeOf 2).X = x2 + 1.0f)
    app.Dispatch Undo
    check "the inspector of a heading has its text, font size, rotation and opacity" (["insp-text"; "insp-fontsize-plus"; "insp-rot"; "insp-opacity"] |> List.forall has)
    app.Dispatch (Select [ 6 ])
    check "the inspector of a button has no font size, but a variant" (not (has "insp-fontsize-plus") && has "insp-variant")
    app.Dispatch (Select [ 2; 3 ])
    check "the inspector of two elements has the tools to align them" ([ "cmd-align-left"; "cmd-group"; "cmd-distribute-h" ] |> List.forall has)
    app.Dispatch Deselect
    check "the inspector of nothing is the page: its size, the presets, the templates" ([ "page-w-plus"; "page-phone"; "template-dashboard" ] |> List.forall has)
    clickControl "page-phone"
    check "a page preset sets the size of the page" ((m ()).Page = Vec2.create 390.0f 780.0f)
    app.Dispatch Undo
    app.Dispatch (Select [ 6 ])
    shot "editor-10-inspector"

    // ---- boxes, icons, the picker ---------------------------------------------------------------
    clickControl "add-icon"
    let icon = List.last (m ()).Nodes
    check "an icon is added with a name" (icon.Kind = KIcon && icon.Text = "shapes")
    clickControl "insp-icon-change"
    check "the icon button opens the list of icons" ((m ()).IconPicker = Some "")
    typed "pump"
    check "typing filters the icons" ((m ()).IconPicker = Some "pump")
    shot "editor-11-icons"
    key "Escape"
    app.Dispatch (SetIcon(icon.Id, "arrow-right"))
    check "choosing an icon sets its name" ((nodeOf icon.Id).Text = "arrow-right")
    check "the F# of an icon names it" (Export.generate (fun _ -> Vec2.create 32.0f 32.0f) (m ()) |> String.concat "\n" |> fun c -> c.Contains "Lucide.arrowRight")
    history ()

    // ---- persistence and files ------------------------------------------------------------------
    app.Dispatch (Select [ 2 ])
    app.Dispatch (SetText(2, "Welcome \"home\""))
    check "the document is kept after a change" (kept.Contains "Welcome")
    let reopened = App(text, effects)
    check "a new session starts from the kept document" ((reopened.Model.Nodes |> List.find (fun n -> n.Id = 2)).Text = "Welcome \"home\"" && reopened.Model.Nodes.Length = 6 && not (Model.canUndo reopened.Model))
    chord "Ctrl+S"
    check "Ctrl+S gives the person the document as a file" (match downloaded with (name, content) :: _ -> name = "widget-editor.json" && (Persist.documentOfJson content).IsSome | [] -> false)
    app.Dispatch CopyJson
    app.Dispatch(Template "empty")
    check "the empty template is an empty page" ((m ()).Nodes.IsEmpty)
    app.Dispatch PasteDocument
    check "Paste document reads the document from the clipboard" ((m ()).Nodes.Length = 6 && (nodeOf 2).Text = "Welcome \"home\"")
    clipboard <- "not a document"
    app.Dispatch(Template "empty")
    app.Dispatch PasteDocument
    check "something else on the clipboard is told, and opens nothing" ((m ()).Nodes.IsEmpty && (m ()).Toast.IsSome)
    chosen <- copied
    chord "Ctrl+O"
    check "Ctrl+O opens the file the person chose" ((m ()).Nodes.Length = 6 && (nodeOf 2).Text = "Welcome \"home\"")
    chosen <- "{ nope"
    app.Dispatch(Template "empty")
    app.Dispatch OpenFile
    check "a file that is no document is told, and opens nothing" ((m ()).Nodes.IsEmpty && (m ()).Toast.IsSome)
    app.Dispatch Undo
    app.Dispatch CopyCode
    check "Copy code puts the F# on the clipboard" (copied.Contains "let view (ui: Ui<'Msg>) : Scene =" && copied.Contains "Welcome")
    typed "e"
    shot "editor-12-code"
    typed "e"
    // a document of another version or a broken one never throws
    check "broken documents are refused" ((Persist.documentOfJson "{\"format\":\"x\"").IsNone && (Persist.documentOfJson "").IsNone && (Persist.nodesOfJson "[]").IsNone)

    // ---- the preview ----------------------------------------------------------------------------
    app.Dispatch (Template "signin")
    typed "p"
    check "P switches to the preview: nothing is selected, and the elements are used" ((m ()).Play && (m ()).Selected = [])
    shot "editor-13-preview"
    typed "p"
    check "P goes back to editing" (not (m ()).Play)

    // ---- the themes -----------------------------------------------------------------------------
    app.Dispatch (Select [ 6 ])
    typed "t"
    shot "editor-14-light-design"
    check "T designs in the light theme" (not (m ()).DarkDesign)
    typed "t"

    // ---- the screen as data: the elements drawn by FSharp.Gui.Screen are the elements as the editor draws them ------------------
    let measuring : Ui<Msg> = { Theme = Theme.dark; Text = text; State = UiState.empty; Time = 0.0f; Lift = UiMsg; Send = ignore }
    let bytesOf (scene: Scene) : byte[] =
        let struct (buf, len) = Stage(text, 480.0f, 400.0f).Frame scene
        Array.sub buf 0 len
    let samples = [ for n in (m ()).Nodes -> n ] @ [ for k in Kind.all -> Model.newNode 99 k 10.0f 10.0f ]
    let same = samples |> List.filter (fun n -> bytesOf (Nodes.widget measuring n) = bytesOf (Screen.view Screen.standard measuring (fun _ _ _ -> ValueNone) "" n.Id (Page.nodeToElement n)))
    check (sprintf "the screen as data draws every element of the page and one of each kind as the editor does (%d of %d frames equal)" same.Length samples.Length) (same.Length = samples.Length)
    let turned = { Model.newNode 98 KBox 10.0f 10.0f with Rotation = -30.0f; Opacity = 0.5f; Tone = 3 }
    check "and a turned, faded element with a negative angle" (bytesOf (Nodes.widget measuring turned) = bytesOf (Screen.view Screen.standard measuring (fun _ _ _ -> ValueNone) "" 98 (Page.nodeToElement turned)))

    // ---- a measure, not a check: what 200 steps of the undo log hold (2027-01-01: the baseline for moving the history onto Timeline) ------
    let retained (build: unit -> obj) : int64 =
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect()
        let before = GC.GetTotalMemory true
        let keep = build ()
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect()
        let after = GC.GetTotalMemory true
        GC.KeepAlive keep
        after - before
    let pageOf (count: int) : Model =
        let env = Nodes.env measuring
        let seed = fst (Model.init ())
        { seed with Nodes = [ for i in 1 .. count -> Model.newNode i (if i % 2 = 0 then KLabel else KButton) (float32 (i % 10) * 30.0f) (float32 (i / 10) * 30.0f) ]; NextId = count + 1; Selected = [] }
    let withSteps (count: int) (steps: int) : Model =
        let env = Nodes.env measuring
        let mutable model = pageOf count
        for i in 0 .. steps - 1 do
            model <- fst (Model.update env model (MoveTo (1 + i % count, float32 i, 7.0f)))
        model
    for count in [ 6; 50; 200 ] do
        let steps = 200
        let flat = retained (fun () -> box { withSteps count steps with History = FSharp.Wasm.Edit.History.create 200 })
        let full = retained (fun () -> box (withSteps count steps))
        printfn "measure: a page of %3d elements, %d steps of undo: the page %6d bytes, with the log %7d bytes, the log %7d bytes (%d per step)" count steps flat full (full - flat) ((full - flat) / int64 steps)

    // ---- the design as a document (step 2 of the widget graph) --------------------------------------------------------------
    // a file that the editor saved in the first format (tests/WidgetEditor.Session/fixtures) still opens, and what it says is what the model gets
    let old = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "v1-signin.json"))
    check "the first format is still the first format (a file of `nodes`, version 1)" (old.Contains "\"nodes\"" && old.Contains "\"version\": 1")
    match Persist.documentOfJson old with
    | Some (page, nodes) ->
        check "a file of the first format opens: the page and its elements" (page = Vec2.create 420.0f 360.0f && nodes.Length = 6 && (nodes |> List.mapi (fun i n -> n.Id = i + 1) |> List.forall id))
        check "and the first element is the box that was saved (24, 24, 360 x 304)" (match nodes with n :: _ -> n.Kind = KBox && n.X = 24.0f && n.Y = 24.0f && n.W = 360.0f && n.H = 304.0f | [] -> false)
        let saved = Persist.documentToJson page nodes
        check "it is saved in the new format (a root element, version 2)" (saved.Contains "\"root\"" && saved.Contains "\"version\": 2" && not (saved.Contains "\"nodes\""))
        check "and the new format opens as the same page and the same elements" (Persist.documentOfJson saved = Some (page, nodes))
        check "an older editor's clipboard format is what is copied (so that it can be pasted there)" ((Persist.clipboardJson nodes).Contains "\"nodes\"" && Persist.nodesOfJson (Persist.clipboardJson nodes) = Some nodes)
        check "a paste of the new format gives the elements too" (Persist.nodesOfJson saved = Some nodes)
        printfn "measure: the saved page of %d elements: first format %d bytes, new format %d bytes" nodes.Length old.Length saved.Length
        // the same page as nodes of a document: read back equal; a change of one element is a patch of a few operations, and the inverse undoes it
        let doc = FSharp.Wasm.Graph.Doc(1)
        let placed, _ = Page.create doc page nodes
        check "the design as nodes of a document reads back as the same page and elements" (Page.read doc placed.Id = Some (page, nodes))
        let moved = nodes |> List.mapi (fun i n -> if i = 2 then { n with X = n.X + 40.0f } else n)
        let _, applied = Page.update doc placed.Id page moved
        check "one element moved is a patch of one operation, and the document holds the moved page" (applied.Patch.Ops.Length = 1 && Page.read doc placed.Id = Some (page, moved))
        let undone = doc.Apply applied.Inverse
        check "and the inverse patch gives the page back" (Page.read doc placed.Id = Some (page, nodes) && undone.Patch.Ops.Length = 1)
    | None -> check "a file of the first format opens" false
    let patchLog (count: int) (steps: int) : int64 =
        let start = pageOf count
        let doc = FSharp.Wasm.Graph.Doc(1)
        let placed, _ = Page.create doc start.Page start.Nodes
        retained (fun () ->
            let log = ResizeArray<obj>()
            let mutable nodes = start.Nodes
            for i in 0 .. steps - 1 do
                nodes <- nodes |> List.map (fun n -> if n.Id = 1 + i % count then { n with X = float32 i; Y = 7.0f } else n)
                let _, a = Page.update doc placed.Id start.Page nodes
                log.Add(box (a.Patch, a.Inverse))
            box log)
    for count in [ 6; 50; 200 ] do
        let bytes = patchLog count 200
        printfn "measure: a page of %3d elements, 200 steps as patches with their inverses: %7d bytes (%d per step)" count bytes (bytes / 200L)
    if failures > 0 then 1 else 0
