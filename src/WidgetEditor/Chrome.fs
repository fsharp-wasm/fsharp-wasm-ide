namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Icons
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Graphics.SceneDsl
open FSharp.Graphics.Icons
open FSharp.Graphics.Widgets
open FSharp.Graphics.Interact

/// The editor's own controls: the buttons of the bars, the tooltips, the context menu, the command palette, the list of shortcuts and the toast.  Every one of them is drawn from the
/// commands (`Commands.all`), so that a command looks and is named the same wherever it is offered.
module Chrome =

    let icon (size: float32) (color: Color) (ic: Icon) : Scene = IconScene.view size color ic

    /// The command that a control of an id belongs to ("cmd-undo" belongs to "undo").
    let commandOf (controlId: string) : EditorCommand option =
        if controlId.StartsWith "cmd-" then Commands.find (controlId.Substring 4) else None

    /// A button with an icon for a command, `side` pixels square: it says what it does when the pointer rests on it (`tooltipFor`), it is dimmed when it cannot be done now, and lit when
    /// it is a switch that is on.
    let iconButtonOf (side: float32) (glyph: float32) (ui: Ui<Msg>) (m: Model) (c: EditorCommand) : Scene =
        let th = ui.Theme
        let id = "cmd-" + c.Id
        let enabled = c.Enabled m
        let hover, pressed = Ui.isHover ui id, Ui.isPressed ui id
        let active = c.Active m
        let bg =
            if not enabled then Color.Transparent
            elif pressed then th.Border
            elif active then Color.withAlpha 0.28f th.Accent
            elif hover then th.SurfaceRaised
            else Color.Transparent
        let ink = if active then th.Focus elif enabled then th.Text else th.TextMuted
        let body =
            Group [ rectangle { bounds 0.0f 0.0f side side; radius 7.0f; fill bg }
                    shift ((side - glyph) * 0.5f) ((side - glyph) * 0.5f) (icon glyph ink c.Icon)
                    (if enabled then Ui.focusRing ui id side side 7.0f else Empty) ]
        let act (a: SemanticAction) = match a with SemanticAction.Activate -> ui.Send(c.Run m) | _ -> ()
        let name = if c.Keys.IsEmpty then c.Title else c.Title + " (" + Commands.shortcut c + ")"
        let described = Ui.semantic ui id Role.Button name (fun s -> { s with Disabled = not enabled; Selected = active }) act
        if enabled then described (Ui.interactive ui id (fun () -> ui.Send(c.Run m)) body)
        else described (Cursor(CursorKind.NotAllowed, Opacity(0.4f, body)))

    let iconButton (ui: Ui<Msg>) (m: Model) (c: EditorCommand) : Scene = iconButtonOf 32.0f 18.0f ui m c
    let miniButton (ui: Ui<Msg>) (m: Model) (c: EditorCommand) : Scene = iconButtonOf 22.0f 14.0f ui m c

    /// The text of a tooltip: the command's name, and below it the key that does it.
    let tooltip (ui: Ui<Msg>) (c: EditorCommand) : Scene =
        let th = ui.Theme
        let key = Commands.shortcut c
        let w = max (Ui.textWidth ui 12.0f c.Title) (if key = "" then 0.0f else Ui.textWidth ui 11.0f key) + 20.0f
        let h = if key = "" then 28.0f else 46.0f
        Group [ rectangle { bounds 0.0f 0.0f w h; radius 6.0f; fill (rgba 6 10 22 245); stroke th.Border 1.0f; shadow 0 4 14 (rgba 0 0 0 130) }
                shift 10.0f 7.0f (Text(c.Title, Ui.textStyle ui 12.0f Color.White))
                (if key = "" then Empty else shift 10.0f 26.0f (Text(key, Ui.textStyle ui 11.0f th.TextMuted))) ]

    /// The tooltip of whatever command button the pointer is on, over `anchor` (the button's place in the window).
    let tooltipFor (ui: Ui<Msg>) (win: Vec2) (placed: (string * Rect) list) : Scene =
        match ui.State.Hover |> Option.bind commandOf with
        | Some c ->
            (match placed |> List.tryFind (fun (id, _) -> id = "cmd-" + c.Id) with
             | Some (_, r) ->
                let tip = tooltip ui c
                let b = Ui.measure ui tip
                // below the button, or above it when there is no room (the buttons of the status bar)
                let y = if r.Y + r.H + 6.0f + b.H > win.Y then r.Y - b.H - 6.0f else r.Y + r.H + 6.0f
                shift (max 6.0f (min (win.X - b.W - 6.0f) (r.X + r.W * 0.5f - b.W * 0.5f))) y (Scene.inert tip)
             | None -> Empty)
        | None -> Empty

    /// A thin vertical rule between groups of buttons.
    let separator (ui: Ui<Msg>) : Scene = rectangle { bounds 0.0f 6.0f 1.0f 20.0f; fill ui.Theme.Border }

    /// A row of buttons of `side` pixels from the left at `x`, `y`: the scenes, where each command button is (for the tooltips), and where the row ends.  An entry `None` is a separator.
    let rowOf (side: float32) (button: Ui<Msg> -> Model -> EditorCommand -> Scene) (ui: Ui<Msg>) (m: Model) (x0: float32) (y: float32) (items: EditorCommand option list) : Scene list * (string * Rect) list * float32 =
        let step (x: float32, scenes: Scene list, placed: (string * Rect) list) (item: EditorCommand option) =
            match item with
            | Some c -> x + side + 2.0f, shift x y (button ui m c) :: scenes, ("cmd-" + c.Id, Rect.create x y side side) :: placed
            | None -> x + 10.0f, shift (x + 4.0f) (y + (side - 20.0f) * 0.5f - 6.0f) (separator ui) :: scenes, placed
        let x, scenes, placed = items |> List.fold step (x0, [], [])
        List.rev scenes, List.rev placed, x

    let row (ui: Ui<Msg>) (m: Model) (x0: float32) (y: float32) (items: EditorCommand option list) = rowOf 32.0f iconButton ui m x0 y items
    let miniRow (ui: Ui<Msg>) (m: Model) (x0: float32) (y: float32) (items: EditorCommand option list) = rowOf 22.0f miniButton ui m x0 y items

    /// The buttons of a list of command ids, with `""` for a separator.
    let commands (ids: string list) : EditorCommand option list =
        ids |> List.map (fun id -> if id = "" then None else Commands.find id)

    // ---- text that has to fit ---------------------------------------------------------------------

    /// `text` cut to `maxW` pixels with an ellipsis: the name of a layer or a command that is longer than its row.  A binary search, so a frame with many rows stays cheap.
    let fit (ui: Ui<Msg>) (size: float32) (maxW: float32) (text: string) : string =
        if Ui.textWidth ui size text <= maxW || text.Length < 2 then text
        else
            let rec longest lo hi =
                if lo >= hi then lo
                else
                    let mid = (lo + hi + 1) / 2
                    if Ui.textWidth ui size (text.Substring(0, mid) + "…") <= maxW then longest mid hi else longest lo (mid - 1)
            text.Substring(0, longest 0 (text.Length - 1)).TrimEnd() + "…"

    /// `text` broken into lines of at most `maxW` pixels, at the spaces.  A word longer than a line stands alone on one.
    let wrap (ui: Ui<Msg>) (size: float32) (maxW: float32) (text: string) : string list =
        text.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries)
        |> Array.fold (fun (lines: string list) word ->
            match lines with
            | last :: rest when Ui.textWidth ui size (last + " " + word) <= maxW -> (last + " " + word) :: rest
            | _ -> word :: lines) []
        |> List.rev

    /// A paragraph of the width `maxW`: the lines of `wrap`, one below the other.
    let paragraph (ui: Ui<Msg>) (size: float32) (color: Color) (maxW: float32) (text: string) : Scene =
        Scene.vstack 3.0f (wrap ui size maxW text |> List.map (fun line -> Text(line, Ui.textStyle ui size color)))

    // ---- the context menu -------------------------------------------------------------------------

    let private menuRowH = 28.0f

    /// The menu of commands at a point of the window: a row for each (icon, name, key), a rule for each `"-"`.  What cannot be done now is dimmed and does nothing.  A click anywhere else closes it.
    let contextMenu (ui: Ui<Msg>) (m: Model) (win: Vec2) (at: Vec2) (entries: string list) : Scene =
        let th = ui.Theme
        let items = entries |> List.map (fun e -> if e = "-" then None else Commands.find e)
        let labelW (c: EditorCommand) = Ui.textWidth ui 13.0f c.Title + (if c.Keys.IsEmpty then 0.0f else Ui.textWidth ui 11.0f (Commands.shortcut c) + 24.0f)
        let w = (items |> List.choose id |> List.map labelW |> List.fold max 120.0f) + 56.0f
        let heights = items |> List.map (fun i -> match i with Some _ -> menuRowH | None -> 9.0f)
        let h = List.sum heights + 12.0f
        let x = max 6.0f (min (win.X - w - 6.0f) at.X)
        let y = max 6.0f (min (win.Y - h - 6.0f) at.Y)
        let rows =
            items
            |> List.fold (fun (yy: float32, acc: Scene list) item ->
                match item with
                | None -> yy + 9.0f, shift 10.0f (yy + 4.0f) (rectangle { bounds 0.0f 0.0f (w - 20.0f) 1.0f; fill th.Border }) :: acc
                | Some c ->
                    let id = "menu-" + c.Id
                    let enabled = c.Enabled m
                    let hover = Ui.isHover ui id
                    let ink = if enabled then th.Text else th.TextMuted
                    let body =
                        Group [ rectangle { bounds 0.0f 0.0f (w - 12.0f) menuRowH; radius 5.0f; fill (if hover && enabled then th.Accent else Color.Transparent) }
                                shift 8.0f 5.0f (icon 17.0f (if hover && enabled then th.OnAccent else ink) c.Icon)
                                shift 34.0f 6.0f (Text(c.Title, Ui.textStyle ui 13.0f (if hover && enabled then th.OnAccent else ink)))
                                (if c.Keys.IsEmpty then Empty
                                 else
                                    let k = Commands.shortcut c
                                    shift (w - 12.0f - Ui.textWidth ui 11.0f k - 10.0f) 8.0f (Text(k, Ui.textStyle ui 11.0f (if hover && enabled then th.OnAccent else th.TextMuted)))) ]
                    let act () = ui.Send(CloseMenu); ui.Send(c.Run m)
                    let described = Ui.semantic ui id Role.Button c.Title (fun s -> { s with Disabled = not enabled }) (fun a -> match a with SemanticAction.Activate -> act () | _ -> ())
                    yy + menuRowH, shift 6.0f yy (if enabled then described (Ui.interactive ui id act body) else described body) :: acc) (6.0f, [])
            |> snd
            |> List.rev
        Group [ // a click anywhere else (also on the surface) closes it
                Reactive((fun e -> match e with PointerDown _ -> ui.Send CloseMenu; true | _ -> false), rectangle { bounds 0.0f 0.0f win.X win.Y; fill Color.Transparent })
                shift x y (Group [ rectangle { bounds 0.0f 0.0f w h; radius 8.0f; fill th.Surface; stroke th.Border 1.0f; shadow 0 8 24 (rgba 0 0 0 150) }
                                   Group rows ]) ]

    // ---- the command palette ----------------------------------------------------------------------

    let paletteRows = 9

    /// The commands the palette lists for its query, and which one is lit (its index is kept inside the list).
    let paletteHits (m: Model) : EditorCommand list * int =
        match m.Palette with
        | Some p ->
            let hits = Commands.search m p.Query
            hits, max 0 (min (hits.Length - 1) p.Index)
        | None -> [], 0

    /// Ctrl+K: a search over every command, with its key.  Type to narrow, Up and Down to move, Enter to do it, Escape to leave.
    let commandPalette (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene =
        match m.Palette with
        | None -> Empty
        | Some p ->
            let th = ui.Theme
            let hits, lit = paletteHits m
            let w = 580.0f
            let rowH = 34.0f
            let first = max 0 (min (hits.Length - paletteRows) (lit - paletteRows + 1))
            let visible = hits |> List.skip (max 0 first) |> List.truncate paletteRows
            let h = 58.0f + float32 (max 1 visible.Length) * rowH + 40.0f
            let x, y = (win.X - w) * 0.5f, max 24.0f (win.Y * 0.14f)
            let row (i: int) (c: EditorCommand) : Scene =
                let index = first + i
                let id = "palette-" + c.Id
                let on = index = lit
                let enabled = c.Enabled m
                let ink = if on then th.OnAccent elif enabled then th.Text else th.TextMuted
                let keys = Commands.shortcut c
                let body =
                    Group [ rectangle { bounds 0.0f 0.0f (w - 16.0f) rowH; radius 6.0f; fill (if on then th.Accent elif Ui.isHover ui id then th.SurfaceRaised else Color.Transparent) }
                            shift 10.0f 8.0f (icon 18.0f ink c.Icon)
                            shift 38.0f 9.0f (Text(c.Title, Ui.textStyle ui 13.0f ink))
                            shift (w - 16.0f - Ui.textWidth ui 11.0f c.Group - 14.0f - (if keys = "" then 0.0f else Ui.textWidth ui 11.0f keys + 18.0f)) 11.0f
                                  (Text(c.Group, Ui.textStyle ui 11.0f (if on then th.OnAccent else th.TextMuted)))
                            (if keys = "" then Empty
                             else shift (w - 16.0f - Ui.textWidth ui 11.0f keys - 12.0f) 11.0f (Text(keys, Ui.textStyle ui 11.0f (if on then th.OnAccent else th.Focus)))) ]
                let act () = ui.Send ClosePalette; (if enabled then ui.Send(c.Run m))
                shift 8.0f (58.0f + float32 i * rowH) (Ui.interactive ui id act body)
            let query = if p.Query = "" then Text("Type a command: align, zoom, add button, template …", Ui.textStyle ui 15.0f th.TextMuted) else Text(p.Query + "▏", Ui.textStyle ui 15.0f th.Text)
            Group [ Reactive((fun e -> match e with PointerDown _ -> ui.Send ClosePalette; true | _ -> false), rectangle { bounds 0.0f 0.0f win.X win.Y; fill (rgba 0 0 0 130) })
                    shift x y
                        (Group [ rectangle { bounds 0.0f 0.0f w h; radius 12.0f; fill th.Surface; stroke th.Border 1.0f; shadow 0 14 40 (rgba 0 0 0 190) }
                                 shift 18.0f 17.0f (icon 20.0f th.TextMuted Lucide.search)
                                 shift 50.0f 17.0f query
                                 rectangle { bounds 0.0f 52.0f w 1.0f; fill th.Border }
                                 Group (visible |> List.mapi row)
                                 (if hits.IsEmpty then shift 20.0f 70.0f (Text("No command matches. Try “zoom”, “align” or “add”.", Ui.textStyle ui 13.0f th.TextMuted)) else Empty)
                                 shift 18.0f (h - 26.0f) (Text(sprintf "%d of %d   ·   ↑ ↓ move   Enter do it   Esc close" (if hits.IsEmpty then 0 else lit + 1) hits.Length, Ui.textStyle ui 11.0f th.TextMuted)) ]) ]

    // ---- the list of shortcuts --------------------------------------------------------------------

    let private mouse : (string * string) list =
        [ "Click, Shift+click", "Select, add to or take out of the selection"
          "Drag on empty space", "Select everything the box touches"
          "Drag an element", "Move it (Shift: one axis, Ctrl: no snapping)"
          "Drag a handle", "Resize (Shift keeps the shape, Alt works from the middle)"
          "Drag the round handle", "Turn (Shift: steps of 15°)"
          "Click the selected element", "Type into its text"
          "Right click", "The menu of what can be done"
          "Wheel", "Scroll the page (Shift: sideways)"
          "Ctrl + wheel", "Zoom at the pointer"
          "Space + drag, middle button", "Pan the page" ]

    /// A block of the help: its title, how high it is, and how it is drawn in a column of the width given.
    type private Block = { Title: string; Height: float32; Draw: float32 -> Scene }

    /// What the editor can do, and how: the keys of every command in two columns, by group, and the gestures of the mouse in a third.  The keys are read from the commands, so a new command is listed at once.
    let help (ui: Ui<Msg>) (win: Vec2) : Scene =
        let th = ui.Theme
        let w = min (win.X - 40.0f) 920.0f
        let gap = 28.0f
        let colW = (w - 48.0f - 2.0f * gap) / 3.0f
        let rowH = 19.0f
        let titleH = 28.0f
        let keyBlock (group: string, cmds: EditorCommand list) : Block =
            { Title = group
              Height = titleH + float32 cmds.Length * rowH + 14.0f
              Draw = fun cw ->
                Group (cmds |> List.mapi (fun i c ->
                    let key = Commands.shortcut c
                    let kw = Ui.textWidth ui 12.0f key
                    let yy = titleH + float32 i * rowH
                    Group [ shift 0.0f yy (Text(fit ui 12.0f (cw - kw - 14.0f) c.Title, Ui.textStyle ui 12.0f th.Text))
                            shift (cw - kw) yy (Text(key, Ui.textStyle ui 12.0f th.Focus)) ])) }
        let mouseBlock : Block =
            let entryH (what: string) = 18.0f + float32 (wrap ui 11.0f colW what).Length * 14.0f + 8.0f
            { Title = "Mouse"
              Height = titleH + (mouse |> List.sumBy (snd >> entryH))
              Draw = fun cw ->
                mouse
                |> List.fold (fun (yy: float32, acc: Scene list) (gesture, what) ->
                    yy + entryH what, shift 0.0f yy (Group [ Text(fit ui 12.0f cw gesture, Ui.textStyle ui 12.0f th.Focus); shift 0.0f 17.0f (paragraph ui 11.0f th.TextMuted cw what) ]) :: acc) (titleH, [])
                |> snd |> List.rev |> Group }
        // the keys flow into two columns, the mouse has the third
        let blocks = Commands.help |> List.map keyBlock
        let total = blocks |> List.sumBy (fun b -> b.Height)
        let columns =
            blocks
            |> List.fold (fun (cols: (float32 * Block list) list) b ->
                match cols with
                | (used, bs) :: rest when used = 0.0f || used + b.Height * 0.5f <= total * 0.5f -> (used + b.Height, bs @ [ b ]) :: rest
                | _ -> (b.Height, [ b ]) :: cols) [ (0.0f, []) ]
            |> List.rev |> List.map snd
            |> fun cols -> cols @ [ [ mouseBlock ] ]
        let tallest = columns |> List.map (List.sumBy (fun b -> b.Height)) |> List.max
        let h = min (win.Y - 40.0f) (tallest + 84.0f)
        let x, y = (win.X - w) * 0.5f, (win.Y - h) * 0.5f
        let column (blocks: Block list) : Scene =
            blocks
            |> List.fold (fun (yy: float32, acc: Scene list) b ->
                yy + b.Height, shift 0.0f yy (Group [ Text(b.Title, Ui.textStyle ui 13.0f th.TextMuted); b.Draw colW ]) :: acc) (0.0f, [])
            |> snd |> List.rev |> Group
        Group [ Reactive((fun e -> match e with PointerDown _ -> ui.Send CloseHelp; true | _ -> false), rectangle { bounds 0.0f 0.0f win.X win.Y; fill (rgba 0 0 0 150) })
                shift x y
                    (Group [ rectangle { bounds 0.0f 0.0f w h; radius 12.0f; fill th.Surface; stroke th.Border 1.0f; shadow 0 14 40 (rgba 0 0 0 190) }
                             shift 24.0f 18.0f (Text("Keyboard and mouse", Ui.textStyle ui 18.0f th.Text))
                             shift (w - 24.0f - Ui.textWidth ui 11.0f "Esc or click to close") 24.0f (Text("Esc or click to close", Ui.textStyle ui 11.0f th.TextMuted))
                             Clip(Rect.create 0.0f 56.0f w (h - 64.0f),
                                  Group (columns |> List.mapi (fun i c -> shift (24.0f + float32 i * (colW + gap)) 62.0f (column c)))) ]) ]

    // ---- the toast --------------------------------------------------------------------------------

    /// A short message at the foot of the surface.
    let toast (ui: Ui<Msg>) (win: Vec2) (text: string) : Scene =
        let w = Ui.textWidth ui 13.0f text + 36.0f
        shift ((win.X - w) * 0.5f) (win.Y - Layout.statusH - 64.0f)
            (Scene.inert (Group [ rectangle { bounds 0.0f 0.0f w 36.0f; radius 18.0f; fill (rgba 6 10 22 240); stroke ui.Theme.Border 1.0f; shadow 0 6 18 (rgba 0 0 0 150) }
                                  shift 18.0f 10.0f (Text(text, Ui.textStyle ui 13.0f Color.White)) ]))
