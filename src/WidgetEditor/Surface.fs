namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Graphics.SceneDsl
open FSharp.Graphics.Widgets
open FSharp.Graphics.Interact

/// Where things are in the window.  The host's layout (what size the surface has) and the view's drawing read the same numbers.
module Layout =
    let titleH = 46.0f
    let toolbarH = 42.0f
    let topH = titleH + toolbarH
    let paletteW = 232.0f
    let inspectorW = 292.0f
    let statusH = 26.0f
    let rulerW = Model.rulerStrip
    let codeH = 230.0f

    /// The middle of the window: below the bars, between the panels, above the status bar and the code panel.
    let region (win: Vec2) (m: Model) : Rect =
        Rect.create paletteW topH (win.X - paletteW - inspectorW) (win.Y - topH - statusH - (if m.ShowCode then codeH else 0.0f))

    /// The canvas inside it, without the strips of the rulers: what the surface's pointer coordinates are relative to.
    let canvas (win: Vec2) (m: Model) : Rect =
        let r = region win m
        let k = if m.ShowRulers && not m.Play then rulerW else 0.0f
        Rect.create (r.X + k) (r.Y + k) (max 0.0f (r.W - k)) (max 0.0f (r.H - k))

/// The design surface: the page with its elements, drawn under the view (pan and zoom), and over it what is not part of the design: the frame of the selection, its handles, the guides
/// a move is pulled to, the marquee.  The pointer on it is one handler for all of that: what a press means is the model's (`Model.probe`), so that the cursor, the hover and the gesture agree.
module Surface =

    let private guideColor = rgba 255 60 140 255

    /// The theme of the design: the editor's chrome is dark, the design may be either.
    let designTheme (m: Model) : Theme = if m.DarkDesign then Theme.dark else Theme.light

    let private outline (r: Rect) (color: Color) (width: float32) : Scene = rectangle { bounds r; stroke color width }
    let private line (x: float32) (y: float32) (w: float32) (h: float32) (color: Color) : Scene = rectangle { bounds x y w h; fill color }

    /// The cursor for what the pointer is over, or doing.
    let cursor (env: Env) (m: Model) : CursorKind =
        let ofHandle (h: Handle) =
            match Handle.axis h with
            | 0 -> CursorKind.ResizeEW
            | 1 -> CursorKind.ResizeNS
            | 2 -> CursorKind.ResizeNWSE
            | _ -> CursorKind.ResizeNESW
        if m.Play then CursorKind.Default
        elif m.Pan.IsSome then CursorKind.Grabbing
        elif m.Space then CursorKind.Grab
        else
            match m.Gesture with
            | Resize (h, _, _, _) -> ofHandle h
            | Move _ -> CursorKind.Move
            | Rotate _ | Marquee _ -> CursorKind.Crosshair
            | NoGesture ->
                match Model.probe env m m.Pointer with
                | OnHandle h -> ofHandle h
                | OnRotate -> CursorKind.Crosshair
                | OnNode _ -> CursorKind.Move
                | OnNothing -> CursorKind.Default

    // ---- the page --------------------------------------------------------------------------------

    /// The grid under the elements, in the space of the page: only what can be seen, and as fine as the zoom lets it be read.
    let private grid (th: Theme) (m: Model) : Scene =
        let z = m.View.Zoom
        let step = if z >= 2.0f then Model.grid elif z >= 0.5f then Model.grid * 4.0f else Model.grid * 16.0f
        let page = Model.pageRect m
        let seen = Viewport.visible m.Surface m.View
        let x0, x1 = max page.X seen.X, min (page.X + page.W) (seen.X + seen.W)
        let y0, y1 = max page.Y seen.Y, min (page.Y + page.H) (seen.Y + seen.H)
        if x1 <= x0 || y1 <= y0 then Empty
        else
            let minor = Color.withAlpha 0.08f th.TextMuted
            let major = Color.withAlpha 0.18f th.TextMuted
            let w = 1.0f / z
            let colour (i: int) = if i % 4 = 0 then major else minor
            let first (lo: float32) = int (Scalar.floor (lo / step))
            let last (hi: float32) = int (Scalar.floor (hi / step))
            Group [ for i in first x0 .. last x1 -> line (float32 i * step) y0 w (y1 - y0) (colour i)
                    for j in first y0 .. last y1 -> line x0 (float32 j * step) (x1 - x0) w (colour j) ]

    /// The page and its elements in the space of the page.  An element being typed into has a caret after its text.
    let private world (dui: Ui<Msg>) (m: Model) : Scene =
        let th = dui.Theme
        let page = Model.pageRect m
        let picture (n: Node) : Scene =
            let shown = if m.Inline = Some n.Id then { n with Text = n.Text + "▏" } else n
            let widget = Nodes.widget dui shown
            shift n.X n.Y (if m.Play then widget else Scene.inert widget)
        Group [ rectangle { bounds page; fill th.Background; shadow 0 6 28 (rgba 0 0 0 120) }
                (if m.ShowGrid && not m.Play then grid th m else Empty)
                Group (Model.shown m |> List.filter (fun n -> not n.Hidden) |> List.map picture) ]

    // ---- over the page ---------------------------------------------------------------------------

    let private handleSquare (accent: Color) (p: Vec2) : Scene =
        rectangle { bounds (p.X - 4.0f) (p.Y - 4.0f) 8.0f 8.0f; radius 2.0f; fill Color.White; stroke accent 1.5f }

    /// The frame of the selection, its handles and the handle that turns it, the size or the angle or the offset it is at.
    let private selectionLayer (ui: Ui<Msg>) (env: Env) (m: Model) : Scene =
        let accent = ui.Theme.Accent
        let nodes = Model.shown m
        let sel = Doc.chosen m.Selected nodes |> List.filter (fun n -> not n.Hidden)
        match Doc.boundsOf env sel with
        | None -> Empty
        | Some frame ->
            let screen (r: Rect) = Viewport.rectToScreen m.View r
            let each =
                sel |> List.map (fun n ->
                    let r = screen (Doc.frame env n)
                    let o = outline r (if n.Locked then Color.withAlpha 0.5f accent else accent) 1.0f
                    if n.Rotation = 0.0f then o else Scene.rotate n.Rotation (Rect.center r) o)
            let r = screen frame
            let handles = Doc.handles sel
            let single = match sel with [ n ] -> Some n | _ -> None
            let turn =
                match single with
                | Some n when not n.Locked ->
                    let c = Rect.center r
                    let grip = Group [ line (c.X - 0.5f) (r.Y - 26.0f) 1.0f 26.0f accent
                                       circle { bounds (c.X - 5.0f) (r.Y - 31.0f) 10.0f 10.0f; fill Color.White; stroke accent 1.5f } ]
                    if n.Rotation = 0.0f then grip else Scene.rotate n.Rotation c grip
                | _ -> Empty
            let frameLine = if List.length sel > 1 then outline r accent 1.0f else Empty
            let caption =
                match m.Gesture, single with
                | Rotate _, Some n -> sprintf "%d°" (int (Scalar.round n.Rotation))
                | Move _, _ -> sprintf "x %d   y %d" (int (Scalar.round frame.X)) (int (Scalar.round frame.Y))
                | _ -> sprintf "%d × %d" (int (Scalar.round frame.W)) (int (Scalar.round frame.H))
            let cw = Chip.width ui caption
            Group [ Group each
                    frameLine
                    turn
                    Group (handles |> List.map (fun h -> handleSquare accent (Handle.position r h)))
                    shift (r.X + r.W * 0.5f - cw * 0.5f) (r.Y + r.H + 10.0f) (Chip.view ui caption accent Color.White) ]

    let private guidesLayer (m: Model) : Scene =
        let z, pan = m.View.Zoom, m.View.Pan
        Group (m.Live.Guides |> List.map (fun g ->
            if g.Vertical then line (g.At * z + pan.X - 0.5f) (g.From * z + pan.Y) 1.0f ((g.To - g.From) * z) guideColor
            else line (g.From * z + pan.X) (g.At * z + pan.Y - 0.5f) ((g.To - g.From) * z) 1.0f guideColor))

    let private marqueeLayer (ui: Ui<Msg>) (m: Model) : Scene =
        match m.Live.Box with
        | Some box when (match m.Gesture with Marquee _ -> true | _ -> false) ->
            let r = Viewport.rectToScreen m.View box
            Group [ rectangle { bounds r; fill (Color.withAlpha 0.12f ui.Theme.Accent) }
                    outline r ui.Theme.Accent 1.0f ]
        | _ -> Empty

    /// What the pointer is over, when that is not already selected: a hairline round it, so that a click is not a guess.
    let private hoverLayer (ui: Ui<Msg>) (env: Env) (m: Model) : Scene =
        if Gesture.isActive m.Gesture || m.Pan.IsSome || m.Space then Empty
        else
            match Model.probe env m m.Pointer with
            | OnNode id when not (List.contains id m.Selected) ->
                (match Doc.find id m.Nodes with
                 | Some n ->
                    let r = Viewport.rectToScreen m.View (Doc.frame env n)
                    let o = outline r (Color.withAlpha 0.6f ui.Theme.Accent) 1.0f
                    if n.Rotation = 0.0f then o else Scene.rotate n.Rotation (Rect.center r) o
                 | None -> Empty)
            | _ -> Empty

    /// Each element for the keyboard and for assistive technology: a control that takes the focus, which is its selection, and that the arrow keys move.
    let private describe (ui: Ui<Msg>) (env: Env) (m: Model) : Scene =
        if m.Play then Empty
        else
            Group (m.Nodes |> List.filter (fun n -> not n.Hidden) |> List.map (fun n ->
                let r = Viewport.rectToScreen m.View (Doc.frame env n)
                let id = "node-" + string n.Id
                let picture = Scene.inert (Group [ rectangle { bounds r; fill Color.Transparent }; shift r.X r.Y (Ui.focusRing ui id r.W r.H 4.0f) ])
                Ui.semantic ui id Role.Button (Nodes.label n)
                    (fun sem -> { sem with Description = "Arrow keys move it, Delete removes it"; Selected = List.contains n.Id m.Selected })
                    (fun a -> match a with SemanticAction.Activate -> ui.Send(Select [ n.Id ]) | _ -> ())
                    picture))

    /// The hint over an empty page.
    let private emptyHint (ui: Ui<Msg>) (size: Vec2) : Scene =
        let line1 = "Nothing here yet"
        let line2 = "Click an element on the left, or press Ctrl+K and type what you want to do"
        let w1, w2 = Ui.textWidth ui 18.0f line1, Ui.textWidth ui 13.0f line2
        Group [ shift (size.X * 0.5f - w1 * 0.5f) (size.Y * 0.5f - 24.0f) (Text(line1, Ui.textStyle ui 18.0f ui.Theme.Text))
                shift (size.X * 0.5f - w2 * 0.5f) (size.Y * 0.5f + 4.0f) (Text(line2, Ui.textStyle ui 13.0f ui.Theme.TextMuted)) ]

    /// The surface as a scene of `size` (the canvas): its corner is where the pointer's coordinates start.  `ui` is the editor's own (the chrome); the design has its own theme.
    let view (ui: Ui<Msg>) (env: Env) (m: Model) (extent: Vec2) : Scene =
        let th = designTheme m
        let dui = { ui with Theme = th; State = (if m.Play then m.Ui else UiState.empty) }
        let send = ui.Send
        let pointer =
            Cursor(cursor env m, Reactive(
                (fun e ->
                    match e with
                    | PointerDown (p, b) -> send (SurfaceDown(p, b)); true
                    | PointerMove p -> send (SurfaceMove p); true
                    | PointerUp (p, b) -> send (SurfaceUp(p, b)); true
                    | PointerLeave _ -> send SurfaceLeave; false
                    | Scroll d -> send (Wheel d); true
                    | _ -> false),
                rectangle { bounds 0.0f 0.0f extent.X extent.Y; fill Color.Transparent }))
        let page = Viewport.rectToScreen m.View (Model.pageRect m)
        let title =
            if m.Play then Empty
            else shift page.X (page.Y - 20.0f) (Text(sprintf "Page · %d × %d" (int m.Page.X) (int m.Page.Y), Ui.textStyle ui 11.0f ui.Theme.TextMuted))
        let overlays =
            if m.Play then Empty
            else Scene.inert (Group [ hoverLayer ui env m; guidesLayer m; selectionLayer ui env m; marqueeLayer ui m ])
        Clip(Rect.create 0.0f 0.0f extent.X extent.Y,
             Group [ rectangle { bounds 0.0f 0.0f extent.X extent.Y; fill (Color.lerp ui.Theme.Background Color.Black 0.5f) }
                     (let design = Scene.translate m.View.Pan.X m.View.Pan.Y (Scene.scale m.View.Zoom m.View.Zoom (world dui m))
                      // a shape takes the pointer whatever its fill: the page and its grid are pictures, and only in the preview do the widgets in them take it
                      if m.Play then design else Scene.inert design)
                     Scene.inert title
                     overlays
                     describe ui env m
                     (if m.Nodes.IsEmpty && not m.Play then Scene.inert (emptyHint ui extent) else Empty)
                     // the pointer is the topmost layer: a shape takes a hit whether or not it is reactive, so a handler below the page, its overlays or the
                     // semantic nodes would never be reached.  In Play mode the widgets take the pointer themselves.
                     (if m.Play then Empty else pointer) ])

    // ---- the rulers ------------------------------------------------------------------------------

    /// The step between two numbered ticks: the first of 1, 2, 5, 10 ... that leaves at least 64 pixels between them.
    let private tickStep (zoom: float32) : float32 =
        [ 1.0f; 2.0f; 5.0f; 10.0f; 20.0f; 50.0f; 100.0f; 200.0f; 500.0f; 1000.0f; 2000.0f; 5000.0f; 10000.0f ]
        |> List.tryFind (fun s -> s * zoom >= 64.0f)
        |> Option.defaultValue 10000.0f

    /// The rulers along the top and the left of the canvas, in the space of the region: the page's units, a mark at the pointer.
    let rulers (ui: Ui<Msg>) (m: Model) (region: Rect) (canvas: Rect) : Scene =
        if not m.ShowRulers || m.Play then Empty
        else
            let th = ui.Theme
            let z, pan = m.View.Zoom, m.View.Pan
            let minor = tickStep z / 5.0f
            let style = Ui.textStyle ui 10.0f th.TextMuted
            let k = Layout.rulerW
            /// The page's coordinates that fall in [lo, hi], every `minor` of them, and whether the tick is a numbered one.
            let marks (lo: float32) (hi: float32) : (float32 * bool) list =
                let a, b = int (Scalar.floor (lo / minor)), int (Scalar.floor (hi / minor)) + 1
                [ for i in a .. b -> float32 i * minor, (i % 5 = 0) ]
            let label (v: float32) = string (int (Scalar.round v))
            let top =
                Group [ for (v, major) in marks (-pan.X / z) ((canvas.W - pan.X) / z) ->
                            let sx = v * z + pan.X
                            Group [ line sx (if major then 14.0f else 17.0f) 1.0f (if major then 6.0f else 3.0f) th.TextMuted
                                    (if major then shift (sx + 3.0f) 1.0f (Text(label v, style)) else Empty) ] ]
            let left =
                Group [ for (v, major) in marks (-pan.Y / z) ((canvas.H - pan.Y) / z) ->
                            let sy = v * z + pan.Y
                            Group [ line (if major then 14.0f else 17.0f) sy (if major then 6.0f else 3.0f) 1.0f th.TextMuted
                                    (if major then shift 3.0f (sy - 3.0f) (Scene.rotate -90.0f Vec2.zero (Text(label v, style))) else Empty) ] ]
            let p = m.Pointer
            let mark =
                if p.X >= 0.0f && p.Y >= 0.0f && p.X <= canvas.W && p.Y <= canvas.H then
                    Group [ line (canvas.X - region.X + p.X) 0.0f 1.0f k th.Accent
                            line 0.0f (canvas.Y - region.Y + p.Y) k 1.0f th.Accent ]
                else Empty
            Group [ rectangle { bounds 0.0f 0.0f region.W k; fill th.Surface }
                    rectangle { bounds 0.0f 0.0f k region.H; fill th.Surface }
                    line 0.0f (k - 1.0f) region.W 1.0f th.Border
                    line (k - 1.0f) 0.0f 1.0f region.H th.Border
                    Clip(Rect.create k 0.0f (region.W - k) k, shift (canvas.X - region.X) 0.0f top)
                    Clip(Rect.create 0.0f k k (region.H - k), shift 0.0f (canvas.Y - region.Y) left)
                    Clip(Rect.create k 0.0f (region.W - k) k, mark)
                    Clip(Rect.create 0.0f k k (region.H - k), Empty) ]
