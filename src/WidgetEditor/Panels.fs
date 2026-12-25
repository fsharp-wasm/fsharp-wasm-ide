namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Icons
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Graphics.SceneDsl
open FSharp.Graphics.Icons
open FSharp.Gui
open FSharp.Graphics.Interact

/// Where the command buttons of a panel are in the window, by the id of the control: what the tooltips are placed by.
type Placed = (string * Rect) list

/// The panels of the editor: the title bar and the toolbar above, the elements and the layers on the left, the inspector on the right, the code below, the status bar.  Each is a function of
/// the model; what it shows of a command is read from `Commands`, so a button, its tooltip, its menu entry and its key are one definition.
module Panels =

    let private text (ui: Ui<Msg>) (size: float32) (color: Color) (s: string) : Scene = Text(s, Ui.textStyle ui size color)

    /// A caption over a group of controls: small, muted, upper case.
    let private heading (ui: Ui<Msg>) (s: string) : Scene = text ui 11.0f ui.Theme.TextMuted (s.ToUpperInvariant())

    /// A rectangle that the pointer can hover, press, drag from and release: `at` turns a point of the rectangle (its own space) into the space the model wants it in.  What the release means
    /// (a click, a drop) is the model's: it knows whether the pointer moved.  A press takes the focus, like every control of the toolkit.
    let private dragSource (ui: Ui<Msg>) (id: string) (at: Vec2 -> Vec2) (press: Vec2 -> Msg) (move: Vec2 -> Msg) (release: Vec2 -> Msg) (r: Rect) : Scene =
        let pressed = ref false
        let tell (u: UiMsg) = ui.Send(ui.Lift u)
        shift r.X r.Y
            (Cursor(CursorKind.Grab, Reactive(
                (fun e ->
                    match e with
                    | PointerEnter _ -> tell (UiMsg.Hover id); true
                    | PointerLeave _ -> tell (UiMsg.Unhover id); true
                    | PointerDown(p, 0) ->
                        pressed.Value <- true
                        tell (UiMsg.Press id)
                        tell (UiMsg.Focus id)
                        ui.Send(press (at p))
                        true
                    | PointerMove p when pressed.Value -> ui.Send(move (at p)); true
                    | PointerUp(p, 0) when pressed.Value ->
                        pressed.Value <- false
                        tell UiMsg.Release
                        ui.Send(release (at p))
                        true
                    | _ -> false),
                rectangle { bounds 0.0f 0.0f r.W r.H; fill Color.Transparent })))

    /// A small icon button that is not a command (the eye and the lock of a layer, a tile of the icon list).
    let private plainButton (ui: Ui<Msg>) (cid: string) (name: string) (side: float32) (glyph: float32) (icon: Icon) (ink: Color) (act: unit -> unit) : Scene =
        let th = ui.Theme
        let hover = Ui.isHover ui cid
        let body =
            Group [ rectangle { bounds 0.0f 0.0f side side; radius 6.0f; fill (if hover then th.SurfaceRaised else Color.Transparent) }
                    shift ((side - glyph) * 0.5f) ((side - glyph) * 0.5f) (Chrome.icon glyph (if hover then th.Text else ink) icon)
                    Ui.focusRing ui cid side side 6.0f ]
        Ui.semantic ui cid Role.Button name (fun s -> s) (fun a -> match a with SemanticAction.Activate -> act () | _ -> ()) (Ui.interactive ui cid act body)

    /// A panel's ground, with its edge towards the surface.
    let private ground (ui: Ui<Msg>) (r: Rect) (edgeAtLeft: bool) : Scene =
        let th = ui.Theme
        Group [ rectangle { bounds r; fill th.Surface }
                rectangle { bounds (if edgeAtLeft then r.X else r.X + r.W - 1.0f) r.Y 1.0f r.H; fill th.Border } ]

    /// The buttons of a list of command ids at the right edge of the window.
    let private rightRow (ui: Ui<Msg>) (m: Model) (win: Vec2) (y: float32) (ids: string list) : Scene list * Placed =
        let items = Chrome.commands ids
        let _, _, width = Chrome.row ui m 0.0f 0.0f items
        let scenes, placed, _ = Chrome.row ui m (win.X - width - 12.0f) y items
        scenes, placed

    // ---- the bars ---------------------------------------------------------------------------------

    /// The mark of the tool: an accent tile with a little layout in it.
    let private logo (th: Theme) : Scene =
        Group [ rectangle { bounds 0.0f 0.0f 28.0f 28.0f; radius 8.0f; vgradient th.AccentHover th.AccentPressed; shadow 0 2 6 (rgba 0 0 0 90) }
                rectangle { bounds 6.0f 7.0f 16.0f 5.0f; radius 2.0f; fill th.OnAccent }
                rectangle { bounds 6.0f 15.0f 9.0f 6.0f; radius 2.0f; fill (Color.withAlpha 0.75f th.OnAccent) }
                rectangle { bounds 17.0f 15.0f 5.0f 6.0f; radius 2.0f; fill (Color.withAlpha 0.75f th.OnAccent) } ]

    /// The title bar: the tool, a search field that opens the command palette (every command is one search away), and the file, preview and help buttons.
    let titleBar (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene * Placed =
        let th = ui.Theme
        let name = "Widget Editor"
        let nameW = Ui.textWidth ui 15.0f name
        let pillW = max 180.0f (min 440.0f (win.X * 0.32f))
        let pillX = (win.X - pillW) * 0.5f
        let hover = Ui.isHover ui "search-pill"
        let key = "Ctrl+K"
        let pill =
            Group [ rectangle { bounds 0.0f 0.0f pillW 30.0f; radius 15.0f; fill th.Background; stroke (if hover then th.Focus else th.Border) 1.0f }
                    shift 14.0f 6.0f (Chrome.icon 18.0f th.TextMuted Lucide.search)
                    shift 40.0f 8.0f (text ui 13.0f th.TextMuted (if pillW > 300.0f then "Search commands, add elements …" else "Search commands …"))
                    shift (pillW - Chip.width ui key - 10.0f) 6.0f (Chip.view ui key th.SurfaceRaised th.TextMuted)
                    Ui.focusRing ui "search-pill" pillW 30.0f 15.0f ]
        let open' () = ui.Send OpenPalette
        let search =
            shift pillX 8.0f
                (Ui.semantic ui "search-pill" Role.Button "Search commands (Ctrl+K)" (fun s -> s) (fun a -> match a with SemanticAction.Activate -> open' () | _ -> ())
                    (Ui.interactive ui "search-pill" open' pill))
        let buttons, placed = rightRow ui m win 7.0f [ "save"; "open"; ""; "export"; "toggle-play"; "toggle-theme"; ""; "help" ]
        Group [ rectangle { bounds 0.0f 0.0f win.X Layout.titleH; vgradient th.SurfaceRaised th.Surface }
                rectangle { bounds 0.0f (Layout.titleH - 1.0f) win.X 1.0f; fill th.Border }
                shift 16.0f 9.0f (logo th)
                shift 54.0f 13.0f (text ui 15.0f th.Text name)
                shift (54.0f + nameW + 10.0f) 14.0f (Chip.view ui "FSharp.Graphics" th.Background th.TextMuted)
                search
                Group buttons ], placed

    let private toolbarIds : string list =
        [ "undo"; "redo"; ""; "cut"; "copy"; "paste"; "duplicate"; "delete"; ""; "group"; "ungroup"; "lock"; "hide"; ""
          "to-front"; "to-back"; "forward"; "backward"; ""
          "align-left"; "align-centre"; "align-right"; "align-top"; "align-middle"; "align-bottom"; ""; "distribute-h"; "distribute-v" ]

    /// The toolbar: what is done most, in the order a design is made (take back, edit, group, stack, align).
    let toolbar (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene * Placed =
        let th = ui.Theme
        let scenes, placed, _ = Chrome.row ui m 12.0f (Layout.titleH + 5.0f) (Chrome.commands toolbarIds)
        Group [ rectangle { bounds 0.0f Layout.titleH win.X Layout.toolbarH; fill th.Surface }
                rectangle { bounds 0.0f (Layout.topH - 1.0f) win.X 1.0f; fill th.Border }
                Group scenes ], placed

    // ---- the elements -----------------------------------------------------------------------------

    let private tileW, tileH, tileGap = 62.0f, 58.0f, 7.0f
    let private tileRect (i: int) : Rect = Rect.create (float32 (i % 3) * (tileW + tileGap)) (float32 (i / 3) * (tileH + tileGap)) tileW tileH

    /// Where the tiles start in the window: a drag starts on one of them, and the pointer is then reported in its space.
    let private paletteOrigin : Vec2 = Vec2.create 16.0f (Layout.topH + 36.0f)

    let private paletteBottom : float32 = paletteOrigin.Y + float32 ((Kind.all.Length + 2) / 3) * (tileH + tileGap)

    /// One element of the palette: a click adds it in the middle of what is seen, a drag puts it where it is let go; the keyboard adds it with Enter.
    let private tile (ui: Ui<Msg>) (canvas: Rect) (i: int) (k: Kind) : Scene =
        let th = ui.Theme
        let r = tileRect i
        let name = Kind.name k
        let cid = "add-" + name.ToLowerInvariant()
        let hover, pressed = Ui.isHover ui cid, Ui.isPressed ui cid
        let body =
            Group [ rectangle { bounds 0.0f 0.0f tileW tileH; radius 8.0f
                                fill (if pressed then Color.withAlpha 0.25f th.Accent elif hover then th.SurfaceRaised else th.Background)
                                stroke (if hover then th.Accent else th.Border) 1.0f }
                    shift ((tileW - 22.0f) * 0.5f) 9.0f (Chrome.icon 22.0f (if hover then th.Focus else th.Text) (EditorCommands.kindIcon k))
                    shift ((tileW - Ui.textWidth ui 10.0f name) * 0.5f) 38.0f (text ui 10.0f th.TextMuted name)
                    Ui.focusRing ui cid tileW tileH 8.0f ]
        let at (p: Vec2) = Vec2.add (Vec2.add paletteOrigin (Vec2.create r.X r.Y)) p
        let source = dragSource ui cid at (fun p -> DragPress(k, p)) (fun p -> DragMove(p, canvas)) (fun p -> DragRelease(p, canvas)) (Rect.create 0.0f 0.0f tileW tileH)
        shift r.X r.Y
            (Ui.semantic ui cid Role.Button ("Add " + name) (fun s -> { s with Description = "Click to add it, or drag it onto the page" })
                (fun a -> match a with SemanticAction.Activate -> ui.Send(Add k) | _ -> ())
                (Group [ body; source ]))

    let private palette (ui: Ui<Msg>) (canvas: Rect) : Scene =
        let th = ui.Theme
        Group [ shift 16.0f (Layout.topH + 12.0f) (heading ui "Elements")
                shift (16.0f + 200.0f - Ui.textWidth ui 10.0f "drag or click") (Layout.topH + 14.0f) (text ui 10.0f th.TextMuted "drag or click")
                shift paletteOrigin.X paletteOrigin.Y (Group (Kind.all |> List.mapi (tile ui canvas))) ]

    /// The row of the layers list: the eye, the lock, the kind and the name; a press on the name selects, a drag puts the element elsewhere in the stack.
    let private layerRow (ui: Ui<Msg>) (m: Model) (count: int) (i: int) (n: Node) : Scene =
        let th = ui.Theme
        let y = float32 i * Layers.rowH
        let selected = List.contains n.Id m.Selected
        let cid = "layer-" + string n.Id
        let hover = Ui.isHover ui cid
        let lifted = Drag.payload m.LayerDrag = Some n.Id
        let label = Nodes.label n
        let ty = (Layers.rowH - th.FontSize * 1.2f) * 0.5f
        let ink = if selected then th.Text else th.TextMuted
        let body =
            Opacity((if lifted || n.Hidden then 0.45f else 1.0f),
                    Group [ rectangle { bounds 0.0f 2.0f Layers.rowW (Layers.rowH - 4.0f); radius 6.0f
                                        fill (if selected then Color.withAlpha 0.22f th.Accent elif hover then th.SurfaceRaised else Color.Transparent)
                                        stroke (if selected then th.Accent else Color.Transparent) 1.0f }
                            shift 52.0f ((Layers.rowH - 14.0f) * 0.5f) (Chrome.icon 14.0f ink (EditorCommands.kindIcon n.Kind))
                            shift 74.0f ty (Text(Chrome.fit ui th.FontSize (Layers.rowW - 84.0f) label, Ui.textStyle ui th.FontSize ink)) ])
        let eye = plainButton ui ("layer-eye-" + string n.Id) ((if n.Hidden then "Show " else "Hide ") + label) 22.0f 14.0f (if n.Hidden then Lucide.eyeOff else Lucide.eye) (if n.Hidden then th.Focus else th.TextMuted) (fun () -> ui.Send(ToggleHidden n.Id))
        let lock = plainButton ui ("layer-lock-" + string n.Id) ((if n.Locked then "Unlock " else "Lock ") + label) 22.0f 14.0f (if n.Locked then Lucide.lock else Lucide.lockOpen) (if n.Locked then th.Focus else Color.withAlpha 0.45f th.TextMuted) (fun () -> ui.Send(ToggleLock n.Id))
        let drag =
            dragSource ui cid (fun p -> Vec2.add p (Vec2.create 50.0f y)) (fun p -> LayerPress(n.Id, p)) LayerMove LayerRelease (Rect.create 50.0f y (Layers.rowW - 50.0f) Layers.rowH)
        let described (content: Scene) =
            Ui.semantic ui cid Role.Button ("Layer " + string (i + 1) + " of " + string count + ": " + label)
                (fun s -> { s with Description = "Select it; drag it to put it elsewhere in the stack"; Selected = selected })
                (fun a -> match a with SemanticAction.Activate -> ui.Send(Select [ n.Id ]) | _ -> ())
                content
        Group [ shift 0.0f y body
                shift 2.0f (y + 3.0f) eye
                shift 26.0f (y + 3.0f) lock
                described drag ]

    /// The layers, the one in front on top; the list scrolls when it does not fit.  The pointer is reported in the space of the list (a row is `Layers.rowH` high), which is what the model's slots are in.
    let private layers (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene =
        let th = ui.Theme
        let top = paletteBottom + 12.0f
        let nodes = Layers.shown m.Nodes
        let count = nodes.Length
        let mark =
            match Drag.over m.LayerDrag with
            | Some d -> rectangle { bounds d.Mark.X d.Mark.Y d.Mark.W d.Mark.H; radius 1.5f; fill th.Accent }
            | None -> Empty
        // the first shape fixes the extent of the list, so that the scroll view measures all of it
        let content =
            Group [ rectangle { bounds 0.0f 0.0f Layers.rowW (max Layers.rowH (float32 count * Layers.rowH)); fill Color.Transparent }
                    Group (nodes |> List.mapi (layerRow ui m count))
                    mark ]
        let height = max 56.0f (win.Y - Layout.statusH - top - 30.0f)
        Group [ rectangle { bounds 12.0f (top - 6.0f) (Layout.paletteW - 24.0f) 1.0f; fill th.Border }
                shift 16.0f top (heading ui "Layers")
                shift (16.0f + 200.0f - Chip.width ui (string count)) (top - 2.0f) (Chip.view ui (string count) th.Background th.TextMuted)
                (if count = 0 then shift 16.0f (top + 26.0f) (text ui 12.0f th.TextMuted "No elements yet")
                 else
                    shift 12.0f (top + 24.0f)
                        (ScrollView.viewNamed ui "layers-scroll" "Layers" { Width = Layers.rowW + 12.0f; Height = height; Offset = m.LayersScroll; OnScroll = fun v -> ui.Send(ScrollLayers v) } content)) ]

    /// The left panel: the elements to add and the layers.
    let leftPanel (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene =
        let canvas = Layout.canvas win m
        Group [ ground ui (Rect.create 0.0f Layout.topH Layout.paletteW (win.Y - Layout.topH - Layout.statusH)) false
                palette ui canvas
                layers ui m win ]

    // ---- the inspector ----------------------------------------------------------------------------

    let private px (lo: float32) (hi: float32) : Properties.Range = Properties.range lo hi 1.0f |> Properties.unit " px"
    let private percent : Properties.Range = Properties.range 0.0f 100.0f 1.0f |> Properties.unit " %"

    /// The icon of an element of the kind Icon and the way to choose another: a search over the whole set, shown as a grid of icons.
    let private iconField (ui: Ui<Msg>) (m: Model) (n: Node) : Scene =
        let th = ui.Theme
        let current = match Lucide.tryFind n.Text with Some i -> i | None -> Lucide.circleHelp
        match m.IconPicker with
        | None ->
            Properties.field ui "Icon" ""
                (row { gap 8
                       child (Chrome.icon 28.0f th.Text current)
                       child (Button.view ui "insp-icon-change" { Button.make n.Text (fun () -> ui.Send(PickIcons(Some ""))) with Variant = Button.Secondary; Width = ValueSome 176.0f }) })
        | Some q ->
            let needle = q.ToLowerInvariant()
            let hits = Lucide.all |> List.filter (fun i -> needle = "" || i.Name.Contains needle)
            let shown = hits |> List.truncate 42
            let side, gap = 32.0f, 4.0f
            let cell (i: Icon) =
                plainButton ui ("icon-" + i.Name) i.Name side 20.0f i (if i.Name = n.Text then th.Focus else th.Text) (fun () -> ui.Send(SetIcon(n.Id, i.Name)))
            let line (k: int) = row { gap 4; children (shown |> List.skip (k * 6) |> List.truncate 6 |> List.map cell) }
            column { gap 8
                     child (Properties.text ui "insp-icons" "Search the icons" (q + "▏") "e.g. pump, arrow, user")
                     child (column { gap 4; children [ for k in 0 .. (shown.Length + 5) / 6 - 1 -> line k ] })
                     child (Label.view ui Label.Caption
                                (if hits.IsEmpty then sprintf "No icon matches “%s”" q
                                 elif hits.Length > shown.Length then sprintf "%d of %d icons: type more to narrow them" shown.Length hits.Length
                                 else sprintf "%d icons" hits.Length))
                     child (Button.view ui "insp-icon-done" { Button.make "Done" (fun () -> ui.Send(PickIcons None)) with Variant = Button.Secondary; Width = ValueSome Properties.Width }) }

    /// The properties of the one selected element: what it says, where it is, how it looks.
    let private singleRows (ui: Ui<Msg>) (m: Model) (n: Node) : Scene list =
        let th = ui.Theme
        let send = ui.Send
        let design = DesignSurface.designTheme m
        let size = (Nodes.env ui).Size n
        let angle = if n.Rotation < 0.0f then n.Rotation + 360.0f else n.Rotation
        let tones = Model.tones |> List.mapi (fun i name -> name, Nodes.tone design i)
        [ yield Group [ Chrome.icon 20.0f th.Focus (EditorCommands.kindIcon n.Kind)
                        shift 28.0f 1.0f (text ui 15.0f th.Text (Kind.name n.Kind))
                        shift (Properties.Width - Chip.width ui ("#" + string n.Id)) 2.0f (Chip.view ui ("#" + string n.Id) th.Background th.TextMuted) ]
          if Kind.hasText n.Kind then yield Properties.text ui "insp-text" "Text" n.Text "(empty)"
          if n.Kind = KIcon then yield iconField ui m n
          yield heading ui "Layout"
          yield Properties.number ui "insp-x" "X" (px -4000.0f 4000.0f) n.X (fun v -> send (Msg.MoveTo(n.Id, v, n.Y)))
          yield Properties.number ui "insp-y" "Y" (px -4000.0f 4000.0f) n.Y (fun v -> send (Msg.MoveTo(n.Id, n.X, v)))
          if Kind.hasWidth n.Kind then yield Properties.number ui "insp-w" (if n.Kind = KIcon then "Size" else "Width") (px 8.0f 4000.0f) size.X (fun v -> send (SetW(n.Id, v)))
          if Kind.hasHeight n.Kind then yield Properties.number ui "insp-h" "Height" (px 8.0f 4000.0f) size.Y (fun v -> send (SetH(n.Id, v)))
          yield Properties.angle ui "insp-rot" "Rotation" angle (fun v -> send (SetRotation(n.Id, v)))
          yield heading ui "Look"
          yield Properties.slider ui "insp-opacity" "Opacity" percent (n.Opacity * 100.0f) (fun v -> send (SetOpacity(n.Id, v / 100.0f)))
          if Kind.hasFontSize n.Kind then
              let range = Properties.range 8.0f 96.0f 1.0f |> Properties.unit " px"
              yield column { gap 6
                             child (Properties.number ui "insp-fontsize" "Font size" range n.FontSize (fun v -> send (SetFontSize(n.Id, v))))
                             child (Properties.presets ui "insp-fontsize" range [ 12.0f; 16.0f; 24.0f; 36.0f ] n.FontSize (fun v -> send (SetFontSize(n.Id, v)))) }
          if Kind.hasValue n.Kind then yield Properties.slider ui "insp-v" "Value" percent (n.Value * 100.0f) (fun v -> send (SetValue(n.Id, v / 100.0f)))
          if Kind.hasOn n.Kind then yield Properties.toggle ui "insp-on" "Checked / on" n.On (fun v -> send (SetOn(n.Id, v)))
          if n.Kind = KBox then yield Properties.slider ui "insp-radius" "Corner radius" (px 0.0f 64.0f) n.Radius (fun v -> send (SetRadius(n.Id, v)))
          if Kind.hasTone n.Kind then yield Properties.color ui "insp-tone" "Colour" tones n.Tone (fun i -> send (SetTone(n.Id, i)))
          yield heading ui "Arrange"
          yield Properties.toggle ui "insp-locked" "Locked" n.Locked (fun _ -> send (ToggleLock n.Id))
          yield Properties.toggle ui "insp-hidden" "Hidden" n.Hidden (fun _ -> send (ToggleHidden n.Id))
          // last: the open list of a dropdown is drawn over what is below it
          if n.Kind = KButton then
              yield Properties.field ui "Variant" ""
                      (Dropdown.view ui "insp-variant"
                          { Options = Model.variants |> List.map Model.variantName
                            Selected = (match List.tryFindIndex ((=) n.Variant) Model.variants with Some i -> i | None -> 0)
                            Open = m.VariantOpen; Width = Properties.Width
                            OnToggle = (fun () -> send ToggleVariantMenu)
                            OnSelect = fun i -> send (SetVariant(n.Id, Model.variants.[i])) }) ]

    /// What several selected elements have in common: how many, of which kinds, and the opacity of all.
    let private multiRows (ui: Ui<Msg>) (m: Model) (env: Env) (sel: Node list) : Scene list =
        let th = ui.Theme
        let send = ui.Send
        let kinds =
            sel |> List.map (fun n -> n.Kind) |> List.distinct
            |> List.map (fun k -> sprintf "%d %s" (sel |> List.filter (fun n -> n.Kind = k) |> List.length) (Kind.name k))
            |> String.concat " · "
        let frame = Doc.boundsOf env sel
        let average = (sel |> List.sumBy (fun n -> n.Opacity)) / float32 sel.Length
        [ yield text ui 15.0f th.Text (sprintf "%d elements" sel.Length)
          yield Label.view ui Label.Caption kinds
          match frame with
          | Some f -> yield Label.view ui Label.Caption (sprintf "Frame %d × %d at %d, %d" (int (Scalar.round f.W)) (int (Scalar.round f.H)) (int (Scalar.round f.X)) (int (Scalar.round f.Y)))
          | None -> ()
          yield Properties.slider ui "insp-opacity-all" "Opacity of all" percent (average * 100.0f) (fun v -> send (SetOpacityAll(v / 100.0f)))
          yield Chrome.paragraph ui 12.0f th.TextMuted Properties.Width "Group them (Ctrl+G) to move and size them as one. Shift+click adds or takes out an element." ]

    /// The page: its size, the design theme and the helpers of the surface, and a few places to start from.
    let private pageRows (ui: Ui<Msg>) (m: Model) : Scene list =
        let th = ui.Theme
        let send = ui.Send
        let size = px 120.0f 4000.0f
        let half = ValueSome ((Properties.Width - 4.0f) * 0.5f)
        let preset (name: string, s: Vec2) =
            Button.view ui ("page-" + name.ToLowerInvariant())
                { Button.make name (fun () -> send (SetPage s)) with Variant = (if s = m.Page then Button.Primary else Button.Secondary); Width = half }
        let pairs (items: 'a list) : 'a list list = [ for k in 0 .. (items.Length + 1) / 2 - 1 -> items |> List.skip (k * 2) |> List.truncate 2 ]
        [ yield text ui 15.0f th.Text "Page"
          yield Properties.number ui "page-w" "Width" size m.Page.X (fun v -> send (SetPage(Vec2.create v m.Page.Y)))
          yield Properties.number ui "page-h" "Height" size m.Page.Y (fun v -> send (SetPage(Vec2.create m.Page.X v)))
          yield column { gap 4; children (pairs Pages.presets |> List.map (fun p -> row { gap 4; children (p |> List.map preset) })) }
          yield heading ui "Design"
          yield Properties.toggle ui "view-dark" "Dark design theme" m.DarkDesign (fun _ -> send ToggleTheme)
          yield Properties.toggle ui "view-grid" "Show the grid" m.ShowGrid (fun _ -> send ToggleGrid)
          yield Properties.toggle ui "view-rulers" "Show the rulers" m.ShowRulers (fun _ -> send ToggleRulers)
          yield Properties.toggle ui "view-snap" "Snap to grid and elements" m.SnapOn (fun _ -> send ToggleSnap)
          yield heading ui "Start from"
          yield column { gap 4
                         children (Model.templates |> List.map (fun (id, title, _, _) ->
                             Button.view ui ("template-" + id) { Button.make title (fun () -> send (Template id)) with Variant = Button.Secondary; Width = ValueSome Properties.Width })) }
          yield heading ui "Good to know"
          yield column { gap 4
                         children ([ "Ctrl+K opens every command, with its key."
                                     "Right-click for the menu of what you can do."
                                     "Shift+click adds to the selection."
                                     "Ctrl+wheel zooms, Space+drag pans."
                                     "? lists all keys and gestures." ] |> List.map (fun s -> Label.view ui Label.Caption s)) } ]

    /// The rows of buttons at the top of the inspector, by what is selected: the ones that act on it.
    let private strip (m: Model) : string list list =
        match m.Selected with
        | [] -> [ [ "paste"; "select-all"; ""; "zoom-fit"; "zoom-100"; "zoom-in"; "zoom-out" ] ]
        | [ _ ] -> [ [ "duplicate"; "delete"; ""; "lock"; "hide"; ""; "rename" ]; [ "to-front"; "to-back"; "forward"; "backward"; ""; "zoom-sel" ] ]
        | _ ->
            [ [ "group"; "ungroup"; ""; "duplicate"; "delete"; ""; "lock"; "hide" ]
              [ "align-left"; "align-centre"; "align-right"; "align-top"; "align-middle"; "align-bottom" ]
              [ "distribute-h"; "distribute-v"; ""; "to-front"; "to-back"; "forward"; "backward" ] ]

    let private stripRowH = 36.0f

    /// The inspector: the tools for what is selected on top, and its properties below, scrolling.
    let inspector (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene * Placed =
        let th = ui.Theme
        let x0 = win.X - Layout.inspectorW
        let h = win.Y - Layout.topH - Layout.statusH
        let env = Nodes.env ui
        let rows = strip m
        let stripScenes =
            rows |> List.mapi (fun i ids -> Chrome.row ui m (x0 + 10.0f) (Layout.topH + 6.0f + float32 i * stripRowH) (Chrome.commands ids))
        let stripH = float32 rows.Length * stripRowH + 10.0f
        let body =
            match Model.selectedNodes m with
            | [] -> pageRows ui m
            | [ n ] -> singleRows ui m n
            | sel -> multiRows ui m env sel
        let top = Layout.topH + stripH + 6.0f
        let content = column { gap 14; children body }
        let scroll =
            ScrollView.viewNamed ui "inspector-scroll" "Properties" { Width = Properties.Width + 22.0f; Height = win.Y - Layout.statusH - top - 6.0f; Offset = m.InspectorScroll; OnScroll = fun v -> ui.Send(ScrollInspector v) }
                (Group [ rectangle { bounds 0.0f 0.0f 1.0f 1.0f; fill Color.Transparent }; content ])
        Group [ ground ui (Rect.create x0 Layout.topH Layout.inspectorW h) true
                Group (stripScenes |> List.collect (fun (scenes, _, _) -> scenes))
                rectangle { bounds (x0 + 10.0f) (Layout.topH + stripH) (Layout.inspectorW - 20.0f) 1.0f; fill th.Border }
                shift (x0 + 22.0f) top scroll ],
        stripScenes |> List.collect (fun (_, placed, _) -> placed)

    // ---- the code ---------------------------------------------------------------------------------

    /// The F# the design is, under the surface: what "Export F#" shows.
    let codePanel (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene * Placed =
        let th = ui.Theme
        let region = Layout.region win m
        let y = win.Y - Layout.statusH - Layout.codeH
        let lines =
            Export.generate (Nodes.env ui).Size m
            |> List.map (fun l ->
                let color = if l.TrimStart().StartsWith "open" then th.TextMuted else th.Text
                Text((if l = "" then " " else l), Ui.textStyle ui 12.0f color))
        let buttons, placed, _ = Chrome.miniRow ui m (region.X + region.W - 62.0f) (y + 8.0f) (Chrome.commands [ "copy-code"; "export" ])
        Group [ rectangle { bounds region.X y region.W Layout.codeH; fill th.SurfaceRaised }
                rectangle { bounds region.X y region.W 1.0f; fill th.Border }
                shift (region.X + 16.0f) (y + 12.0f) (heading ui "Generated F#")
                Group buttons
                shift (region.X + 16.0f) (y + 38.0f)
                    (ScrollView.viewNamed ui "code-scroll" "Generated F# code"
                        { Width = region.W - 32.0f; Height = Layout.codeH - 46.0f; Offset = m.CodeScroll; OnScroll = fun v -> ui.Send(ScrollCode v) }
                        (column { gap 3; children lines })) ], placed

    // ---- the status bar ---------------------------------------------------------------------------

    /// The status bar: where the pointer is on the page, what is selected, and the view (grid, rulers, snapping and the zoom).
    let statusBar (ui: Ui<Msg>) (m: Model) (win: Vec2) : Scene * Placed =
        let th = ui.Theme
        let y = win.Y - Layout.statusH
        let canvas = Layout.canvas win m
        let p = m.Pointer
        let over = m.Over && not m.Play && p.X >= 0.0f && p.Y >= 0.0f && p.X <= canvas.W && p.Y <= canvas.H
        let at = Model.toWorld m p
        let position = if over then sprintf "x %d   y %d" (int (Scalar.round at.X)) (int (Scalar.round at.Y)) else ""
        let selection =
            match Model.selectedNodes m with
            | [] -> sprintf "%d elements" m.Nodes.Length
            | [ n ] ->
                let s = (Nodes.env ui).Size n
                sprintf "%s · %d × %d" (Nodes.label n) (int (Scalar.round s.X)) (int (Scalar.round s.Y))
            | sel -> sprintf "%d selected" sel.Length
        let hint = if m.Play then "Preview: the elements work like in the app. Press P to go back to editing." else "Ctrl+K: every command · ? : keys and gestures"
        let width = 4.0f * 24.0f + 10.0f + 58.0f + 2.0f * 24.0f
        let x0 = win.X - width - 12.0f
        let first, placedA, endA = Chrome.miniRow ui m x0 (y + 2.0f) (Chrome.commands [ "toggle-grid"; "toggle-rulers"; "toggle-snap"; ""; "zoom-out" ])
        let percentText = sprintf "%d %%" (int (Scalar.round (m.View.Zoom * 100.0f)))
        let reset () = ui.Send Zoom100
        let hover = Ui.isHover ui "zoom-percent"
        let percentButton =
            shift endA (y + 2.0f)
                (Ui.semantic ui "zoom-percent" Role.Button "Zoom to 100 %" (fun s -> s) (fun a -> match a with SemanticAction.Activate -> reset () | _ -> ())
                    (Ui.interactive ui "zoom-percent" reset
                        (Group [ rectangle { bounds 0.0f 0.0f 56.0f 22.0f; radius 6.0f; fill (if hover then th.SurfaceRaised else Color.Transparent) }
                                 shift ((56.0f - Ui.textWidth ui 12.0f percentText) * 0.5f) 4.0f (text ui 12.0f th.Text percentText)
                                 Ui.focusRing ui "zoom-percent" 56.0f 22.0f 6.0f ])))
        let second, placedB, _ = Chrome.miniRow ui m (endA + 58.0f) (y + 2.0f) (Chrome.commands [ "zoom-in"; "zoom-fit" ])
        let left = 14.0f
        let selW = Ui.textWidth ui 12.0f selection
        let posW = if position = "" then 0.0f else Ui.textWidth ui 12.0f position + 24.0f
        let hintX = left + selW + posW + 36.0f
        Group [ rectangle { bounds 0.0f y win.X Layout.statusH; fill th.Surface }
                rectangle { bounds 0.0f y win.X 1.0f; fill th.Border }
                shift left (y + 6.0f) (text ui 12.0f th.Text selection)
                (if position = "" then Empty else shift (left + selW + 24.0f) (y + 6.0f) (text ui 12.0f th.TextMuted position))
                (if hintX + Ui.textWidth ui 11.0f hint < x0 - 12.0f then shift hintX (y + 7.0f) (text ui 11.0f th.TextMuted hint) else Empty)
                Group first
                percentButton
                Group second ], placedA @ placedB

    // ---- while an element is dragged ----------------------------------------------------------------

    /// While an element of the palette is dragged: the surface that takes the drop says so, over it the widget itself (a picture of it, half transparent) is at the place where it would land, at
    /// the size it has, and its name is at the pointer.
    let dragFeedback (ui: Ui<Msg>) (env: Env) (m: Model) (canvas: Rect) : Scene =
        match m.Drag with
        | Dragging (kind, _, at, _) ->
            let design = { ui with Theme = DesignSurface.designTheme m; State = UiState.empty }
            let node = Model.newNode 0 kind 0.0f 0.0f
            let over = Rect.contains at canvas
            let accent = ui.Theme.Accent
            let local = Vec2.create (at.X - canvas.X) (at.Y - canvas.Y)
            let w = Model.toWorld m local
            let size = env.Size node
            let screen = Viewport.rectToScreen m.View (Rect.create (Model.snap w.X) (Model.snap w.Y) size.X size.Y)
            let target =
                rectangle { bounds (canvas.X + 1.0f) (canvas.Y + 1.0f) (canvas.W - 2.0f) (canvas.H - 2.0f)
                            fill (Color.withAlpha (if over then 0.06f else 0.03f) accent); stroke (Color.withAlpha (if over then 0.9f else 0.4f) accent) 2.0f }
            let landing =
                if over then
                    Clip(canvas,
                         Group [ rectangle { bounds (canvas.X + screen.X) (canvas.Y + screen.Y) screen.W screen.H; radius 4.0f; fill (Color.withAlpha 0.10f accent); stroke accent 1.5f }
                                 shift (canvas.X + screen.X) (canvas.Y + screen.Y)
                                     (Scene.scale m.View.Zoom m.View.Zoom (Opacity(0.75f, Scene.inert (Nodes.widget design node)))) ])
                else Empty
            Scene.inert (Group [ target; landing; shift (at.X + 14.0f) (at.Y + 14.0f) (Chip.view ui (Kind.name kind) accent ui.Theme.OnAccent) ])
        | _ -> Empty
