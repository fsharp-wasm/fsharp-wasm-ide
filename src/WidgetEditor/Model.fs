namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Data
open FSharp.Wasm.Edit
open FSharp.Graphics.Interact
open FSharp.Graphics.Tea
open FSharp.Graphics.Widgets

type Kind =
    | KButton | KLabel | KHeading | KToggle | KCheck | KSlider | KText | KProgress | KCard | KDivider | KBox | KIcon

module Kind =
    let all = [ KButton; KLabel; KHeading; KToggle; KCheck; KSlider; KText; KProgress; KCard; KDivider; KBox; KIcon ]
    let name = function
        | KButton -> "Button" | KLabel -> "Label" | KHeading -> "Heading" | KToggle -> "Toggle"
        | KCheck -> "CheckBox" | KSlider -> "Slider" | KText -> "TextField" | KProgress -> "Progress"
        | KCard -> "Card" | KDivider -> "Divider" | KBox -> "Box" | KIcon -> "Icon"
    /// The element has a text of its own (an icon's text is the name of the icon, picked in the inspector, not typed).
    let hasText = function KSlider | KProgress | KDivider | KBox | KIcon -> false | _ -> true
    /// The width is the element's to set; for an icon it is the size.
    let hasWidth = function KButton | KSlider | KText | KProgress | KDivider | KBox | KIcon -> true | _ -> false
    let hasHeight = function KBox -> true | _ -> false
    let hasValue = function KSlider | KProgress -> true | _ -> false
    let hasOn = function KToggle | KCheck -> true | _ -> false
    let hasTone = function KBox | KIcon -> true | _ -> false
    /// The elements whose letters have a size of their own (a button, a toggle and a field take the size of the theme).
    let hasFontSize = function KLabel | KHeading | KCard -> true | _ -> false
    /// The size of the letters of an element that has not been given one: what the toolkit draws it with.
    let naturalFontSize = function KHeading | KCard -> 18.0f | KLabel -> 14.0f | _ -> 0.0f
    let defaultText = function
        | KButton -> "Button" | KLabel -> "Label text" | KHeading -> "Heading" | KToggle -> "Toggle me"
        | KCheck -> "Check me" | KText -> "" | KCard -> "Card title" | KIcon -> "shapes" | _ -> ""
    /// Width and height of a new element of the kinds that have them (0: it takes the size of what it shows).
    let defaultSize = function
        | KSlider | KText | KProgress | KDivider -> Vec2.create 220.0f 0.0f
        | KBox -> Vec2.create 200.0f 120.0f
        | KIcon -> Vec2.create 32.0f 0.0f
        | _ -> Vec2.zero

/// One element on the design surface.  `X`, `Y` are the corner in the space of the page; `W` and `H` are 0 where the element takes the size of what it shows.
type Node =
    { Id: int
      Kind: Kind
      X: float32
      Y: float32
      W: float32
      H: float32
      Text: string
      On: bool
      Value: float32
      Variant: Button.Variant
      /// The size of the letters, in pixels (0 for an element that has none of its own).
      FontSize: float32
      /// Degrees, turned about the middle of the element.
      Rotation: float32
      /// 1 is opaque.
      Opacity: float32
      /// The colour of a box or an icon: an index into `Tones`.
      Tone: int
      /// The rounding of a box's corners.
      Radius: float32
      /// A locked element is drawn and listed, but the surface does not take it.
      Locked: bool
      Hidden: bool
      /// 0 for none; elements of the same group are picked, moved and resized as one.
      Group: int }

/// What the log of changes keeps: the elements, the page and which are selected, so that undoing an addition or a deletion puts the selection back where it was.
type Snapshot = { Nodes: Node list; NextId: int; Selected: int list; Page: Vec2 }

/// What the model asks of the host about the elements it holds.
type Env =
    { /// The size of an element as it is built: what it shows, or the width and height it was given.
      Size: Node -> Vec2 }

module Env =
    /// Good for a test that has no drawing: the width it has, a control's height.
    let rough : Env = { Size = fun n -> Vec2.create (if n.W > 0.0f then n.W else 120.0f) (if n.H > 0.0f then n.H else 34.0f) }

type Target =
    | OnHandle of Handle
    | OnRotate
    | OnNode of int
    | OnNothing

/// What an open context menu lists: the ids of commands, `"-"` for a rule.
type Menu = { At: Vec2; Entries: string list }

type PaletteState = { Query: string; Index: int }

type Model =
    { Nodes: Node list
      NextId: int
      Page: Vec2
      /// The undo log: every change of the elements is a `Replace` of the whole set; the moves of one drag, the keystrokes of one text and the nudges of one element are one step.
      History: History<Snapshot>
      Selected: int list
      // ---- the surface
      View: Viewport
      /// The size of the surface in the window (set by the host's layout); the view is fitted to the page the first time it is known.
      Surface: Vec2
      Fitted: bool
      Gesture: Gesture
      /// What the gesture shows while it runs.
      Live: Preview
      /// A pan in progress: where the pointer was at the press and where the view was.
      Pan: (Vec2 * Vec2) option
      /// The pointer in the space of the surface (pixels), and the modifier keys as the host last told them.
      Pointer: Vec2
      /// Whether the pointer is over the surface: the position in the status bar is shown while it is.
      Over: bool
      Mods: Modifiers
      Space: bool
      /// The element that a click without a move opens for typing: the one that was the only one selected when the press began.
      Armed: int option
      Inline: int option
      Clipboard: Node list
      PasteCount: int
      NextGroup: int
      // ---- the lists
      /// An element of the palette being pressed or dragged (window coordinates); where it would land is where the pointer is.
      Drag: Session<Kind>
      /// An element of the layers list being pressed or dragged (the pointer in the space of the list); where it would land is the drop the session holds.
      LayerDrag: Session<int>
      Ui: UiState
      // ---- what is shown
      DarkDesign: bool
      Play: bool
      ShowCode: bool
      CodeScroll: float32
      InspectorScroll: float32
      LayersScroll: float32
      VariantOpen: bool
      ShowGrid: bool
      ShowRulers: bool
      SnapOn: bool
      Menu: Menu option
      Palette: PaletteState option
      Help: bool
      /// The icons list of the inspector is open, with its filter text.
      IconPicker: string option
      Toast: string option }

type Msg =
    | UiMsg of UiMsg
    // ---- the surface
    | Resized of Vec2
    | SurfaceDown of Vec2 * button: int
    | SurfaceMove of Vec2
    | SurfaceUp of Vec2 * button: int
    | SurfaceLeave
    | Wheel of Vec2
    | SetMods of int
    /// The elements (with the rest of their groups) picked as the selection.
    | Select of int list
    // ---- the elements
    | Add of Kind
    | AddAt of Kind * Vec2
    | MoveTo of id: int * x: float32 * y: float32
    | SetW of id: int * w: float32
    | SetH of id: int * h: float32
    | SetText of id: int * string
    | SetOn of id: int * bool
    | SetValue of id: int * float32
    | SetVariant of id: int * Button.Variant
    | SetFontSize of int * float32
    | SetRotation of int * float32
    | SetOpacity of int * float32
    | SetOpacityAll of float32
    | SetTone of int * int
    | SetRadius of int * float32
    | SetIcon of int * string
    | SetPage of Vec2
    | ToggleVariantMenu
    | PickIcons of string option
    // ---- editing
    | Delete
    | Duplicate
    | Cut
    | Copy
    | Paste
    /// Elements from outside (the text of the system clipboard, parsed by the application) pasted like the ones copied here.
    | PasteNodes of Node list
    | SelectAll
    | Deselect
    | GroupSel
    | UngroupSel
    | ToFront
    | ToBack
    | Forward
    | Backward
    | MoveLayer of id: int * by: int
    | AlignSel of Alignment
    | DistributeSel of horizontal: bool
    | NudgeSel of Vec2
    | ToggleLock of int
    | ToggleHidden of int
    | LockSel
    | HideSel
    | UnlockAll
    | ShowAll
    | Undo
    | Redo
    | Template of string
    /// A whole document in place of this one: a file, a template.
    | LoadDocument of Vec2 * Node list
    // ---- palette and layers lists
    /// A press on a palette entry, a move of the pointer, the release: where (window coordinates) and the design surface in the window (the one place a drop lands).
    | DragPress of Kind * Vec2
    | DragMove of Vec2 * Rect
    | DragRelease of Vec2 * Rect
    | DragCancel
    /// A press on a row of the layers list, a move of the pointer, the release: the pointer in the space of the list (its corner is the origin, a row is `Layers.rowH` high).
    | LayerPress of int * Vec2
    | LayerMove of Vec2
    | LayerRelease of Vec2
    | LayerCancel
    | BeginInline of int
    | EndInline
    // ---- keys
    | Key of string
    /// What the person typed, as the platform made it (the layout, Shift, Caps Lock, AltGr, accents applied): into the text of the element when its field has the focus.
    | Typed of string
    /// A shortcut with Ctrl or Cmd, as the glue names it ("Ctrl+C", "Ctrl+Shift+G", "Ctrl+Plus").
    | Chord of string
    // ---- the view
    | ZoomIn
    | ZoomOut
    | ZoomFit
    | Zoom100
    | ZoomSelection
    | ToggleGrid
    | ToggleRulers
    | ToggleSnap
    | ToggleTheme
    | TogglePlay
    | ToggleCode
    | ScrollCode of float32
    | ScrollInspector of float32
    | ScrollLayers of float32
    | OpenMenu of Vec2 * string list
    | CloseMenu
    | OpenPalette
    | ClosePalette
    | PaletteMove of int
    | OpenHelp
    | CloseHelp
    | Notify of string
    | ClearToast
    // ---- asked of the host (the model does nothing with them: the application's effects do)
    | SaveFile
    | CopyCode
    | CopyJson
    | OpenFile
    | PasteDocument

/// The layers: the elements in the order they are stacked, the one in front first.
module Layers =
    let rowH = 28.0f
    let rowW = 196.0f

    /// The elements as the list shows them: the one in front on top.
    let shown (nodes: Node list) : Node list = List.rev nodes

    /// The rows of the list as places that a drop can go to, in the space of the list.  Nothing nests.
    let slots (nodes: Node list) : Slot list =
        shown nodes |> List.mapi (fun i n -> { Id = n.Id; Bounds = Rect.create 0.0f (float32 i * rowH) rowW rowH; Flow = Flow.Down; Nests = false })

    /// The elements after `id` was dropped at `drop`: above a row is in front of it (later in the stack), below is behind it.  A drop on itself changes nothing.
    let reorder (nodes: Node list) (id: int) (drop: Drop) : Node list =
        match nodes |> List.tryFind (fun n -> n.Id = id) with
        | Some moving when drop.Target <> id ->
            let rest = nodes |> List.filter (fun n -> n.Id <> id)
            (match rest |> List.tryFindIndex (fun n -> n.Id = drop.Target) with
             | Some at ->
                let index = if drop.Position = Before then at + 1 else at
                List.take index rest @ [ moving ] @ List.skip index rest
             | None -> nodes)
        | _ -> nodes

    /// Where one press of a key takes the element: a session of the keyboard from the place above its row, `by` places on, and the drop it ends on.  Moving down starts one place later,
    /// because the place below an element is the one it is in.
    let stepped (nodes: Node list) (id: int) (by: int) : Drop option =
        let all = slots nodes
        match all |> List.tryFind (fun s -> s.Id = id) with
        | Some own ->
            let session = Keyboard.grab id all (Some (Drop.place own Before)) |> Keyboard.step all (if by > 0 then by + 1 else by)
            Drag.release session |> Option.map snd
        | None -> None

/// The page sizes the inspector offers.
module Pages =
    let presets : (string * Vec2) list =
        [ "Desktop", Vec2.create 1280.0f 800.0f
          "Laptop", Vec2.create 1024.0f 700.0f
          "Tablet", Vec2.create 820.0f 1100.0f
          "Phone", Vec2.create 390.0f 780.0f
          "Card", Vec2.create 520.0f 340.0f ]

/// The set of elements as a document: what a gesture and a command read and write.  Pure, and the same under .NET and as WebAssembly GC.
module Doc =
    let frame (env: Env) (n: Node) : Rect =
        let s = env.Size n
        Rect.create n.X n.Y s.X s.Y

    let item (env: Env) (n: Node) : Item = { Id = n.Id; Bounds = frame env n }
    let find (id: int) (nodes: Node list) : Node option = nodes |> List.tryFind (fun n -> n.Id = id)
    /// The elements that are drawn, back to front, as the engine's items.
    let items (env: Env) (nodes: Node list) : Item list = nodes |> List.filter (fun n -> not n.Hidden) |> List.map (item env)
    /// The elements that the surface can take: shown and not locked.
    let pickable (env: Env) (nodes: Node list) : Item list = nodes |> List.filter (fun n -> not n.Hidden && not n.Locked) |> List.map (item env)
    let chosen (ids: int list) (nodes: Node list) : Node list = nodes |> List.filter (fun n -> List.contains n.Id ids)
    /// The ids that are picked with these: every element of a group the ids touch.
    let withGroup (nodes: Node list) (ids: int list) : int list =
        let groups = nodes |> List.filter (fun n -> n.Group <> 0 && List.contains n.Id ids) |> List.map (fun n -> n.Group)
        nodes |> List.filter (fun n -> List.contains n.Id ids || (n.Group <> 0 && List.contains n.Group groups)) |> List.map (fun n -> n.Id)

    /// The box round a set of elements, or nothing.
    let boundsOf (env: Env) (nodes: Node list) : Rect option =
        match nodes with
        | [] -> None
        | _ -> Some (Arrange.bounds (nodes |> List.map (item env)))

    /// The point turned by `degrees` about `c`.
    let turn (degrees: float32) (c: Vec2) (p: Vec2) : Vec2 =
        let a = degrees * 0.017453292f
        let s, k = MathF.Sin a, MathF.Cos a
        let dx, dy = p.X - c.X, p.Y - c.Y
        Vec2.create (c.X + dx * k - dy * s) (c.Y + dx * s + dy * k)

    /// The topmost pickable element at a point of the page (the front one first); a turned element is tested in its own frame, and a thin one has a margin that a pointer can hit.
    let topAt (env: Env) (reach: float32) (nodes: Node list) (p: Vec2) : int option =
        nodes
        |> List.rev
        |> List.tryFind (fun n ->
            not n.Hidden && not n.Locked
            && (let f = frame env n
                let q = if n.Rotation = 0.0f then p else turn (-n.Rotation) (Rect.center f) p
                Rect.contains q (Rect.expand reach f)))
        |> Option.map (fun n -> n.Id)

    /// The elements with the new frames of a gesture written in.  A resize writes the width (and the height of the elements that have one) too.
    let place (resized: bool) (moved: Item list) (nodes: Node list) : Node list =
        nodes
        |> List.map (fun n ->
            match moved |> List.tryFind (fun i -> i.Id = n.Id) with
            | None -> n
            | Some i ->
                let at = { n with X = i.Bounds.X; Y = i.Bounds.Y }
                if resized then
                    { at with W = (if Kind.hasWidth n.Kind then Scalar.round i.Bounds.W else n.W)
                              H = (if Kind.hasHeight n.Kind then Scalar.round i.Bounds.H else n.H) }
                else at)

    /// The handles the selection's frame offers: all eight for what can be sized both ways, the two sides for what can only be widened, none for a turned or locked element.
    let handles (selected: Node list) : Handle list =
        if List.isEmpty selected || selected |> List.exists (fun n -> n.Rotation <> 0.0f || n.Locked) then []
        elif selected |> List.exists (fun n -> Kind.hasHeight n.Kind) then Handle.all
        elif selected |> List.exists (fun n -> Kind.hasWidth n.Kind) then Handle.sides
        else []

    /// An element of the same kind and look with another place and identity: for a duplicate and a paste.
    let copyOf (id: int) (dx: float32) (dy: float32) (n: Node) : Node = { n with Id = id; X = n.X + dx; Y = n.Y + dy }

module Model =
    let variants = [ Button.Primary; Button.Secondary; Button.Danger; Button.Ghost ]
    /// The name of a variant as the inspector's dropdown lists it (what `%A` prints for a case without fields).
    let variantName (v: Button.Variant) : string =
        match v with
        | Button.Primary -> "Primary"
        | Button.Secondary -> "Secondary"
        | Button.Danger -> "Danger"
        | Button.Ghost -> "Ghost"
    let grid = 8.0f
    let snap (v: float32) = MathF.Round(v / grid) * grid
    /// The names of the tones of a box and an icon, in the order of `Node.Tone`.
    let tones = [ "Surface"; "Raised"; "Accent"; "Success"; "Danger"; "Muted"; "Text" ]

    let newNode (id: int) (kind: Kind) (x: float32) (y: float32) : Node =
        let size = Kind.defaultSize kind
        { Id = id; Kind = kind; X = x; Y = y; W = size.X; H = size.Y
          Text = Kind.defaultText kind; On = (kind = KToggle); Value = 0.5f; Variant = Button.Primary
          FontSize = Kind.naturalFontSize kind; Rotation = 0.0f; Opacity = 1.0f
          Tone = (match kind with KIcon -> 2 | _ -> 0); Radius = 8.0f; Locked = false; Hidden = false; Group = 0 }

    let private sample : Node list =
        let mk id kind x y f = f (newNode id kind x y)
        [ mk 1 KBox 24.0f 24.0f (fun n -> { n with W = 360.0f; H = 304.0f; Tone = 0 })
          mk 2 KHeading 48.0f 48.0f (fun n -> { n with Text = "Sign in" })
          mk 3 KLabel 48.0f 88.0f (fun n -> { n with Text = "Welcome back. Please enter your details." })
          mk 4 KText 48.0f 128.0f (fun n -> { n with W = 312.0f })
          mk 5 KCheck 48.0f 184.0f (fun n -> { n with Text = "Remember me"; On = true })
          mk 6 KButton 48.0f 232.0f (fun n -> { n with Text = "Sign in"; W = 312.0f }) ]

    /// A few starting points: what the "Template" commands put on the page.
    let templates : (string * string * Vec2 * Node list) list =
        let mk id kind x y f = f (newNode id kind x y)
        let stat id x label value =
            [ mk id KBox x 40.0f (fun n -> { n with W = 168.0f; H = 96.0f; Tone = 1 })
              mk (id + 1) KLabel (x + 16.0f) 56.0f (fun n -> { n with Text = label })
              mk (id + 2) KHeading (x + 16.0f) 84.0f (fun n -> { n with Text = value; FontSize = 28.0f }) ]
        [ "signin", "Sign in form", Vec2.create 420.0f 360.0f, sample
          "dashboard", "Dashboard cards", Vec2.create 640.0f 360.0f,
            [ mk 1 KHeading 40.0f 0.0f (fun n -> { n with Text = "Overview"; Y = 16.0f })
              yield! stat 2 40.0f "Revenue" "€ 48.2k"
              yield! stat 5 232.0f "Orders" "1 284"
              yield! stat 8 424.0f "Conversion" "3.4 %"
              mk 11 KProgress 40.0f 168.0f (fun n -> { n with W = 552.0f; Value = 0.72f })
              mk 12 KLabel 40.0f 188.0f (fun n -> { n with Text = "Quarter goal: 72 % reached" })
              mk 13 KButton 40.0f 232.0f (fun n -> { n with Text = "Export report"; W = 180.0f })
              mk 14 KButton 232.0f 232.0f (fun n -> { n with Text = "Share"; Variant = Button.Secondary; W = 120.0f }) ]
          "settings", "Settings panel", Vec2.create 480.0f 420.0f,
            [ mk 1 KBox 16.0f 16.0f (fun n -> { n with W = 448.0f; H = 388.0f })
              mk 2 KHeading 40.0f 36.0f (fun n -> { n with Text = "Settings" })
              mk 3 KToggle 40.0f 88.0f (fun n -> { n with Text = "Notifications"; On = true })
              mk 4 KToggle 40.0f 128.0f (fun n -> { n with Text = "Dark mode"; On = false })
              mk 5 KCheck 40.0f 168.0f (fun n -> { n with Text = "Send weekly summary"; On = true })
              mk 6 KDivider 40.0f 212.0f (fun n -> { n with W = 400.0f })
              mk 7 KLabel 40.0f 228.0f (fun n -> { n with Text = "Volume" })
              mk 8 KSlider 40.0f 256.0f (fun n -> { n with W = 400.0f; Value = 0.6f })
              mk 9 KButton 40.0f 340.0f (fun n -> { n with Text = "Save"; W = 140.0f })
              mk 10 KButton 196.0f 340.0f (fun n -> { n with Text = "Cancel"; Variant = Button.Ghost; W = 120.0f }) ]
          "empty", "Empty page", Vec2.create 1280.0f 800.0f, [] ]

    let init () : Model * Cmd<Msg> =
        { Nodes = sample; NextId = 7; Page = Vec2.create 420.0f 360.0f; History = History.create 200; Selected = [ 6 ]
          View = Viewport.identity; Surface = Vec2.zero; Fitted = false
          Gesture = NoGesture; Live = Gesture.none; Pan = None; Pointer = Vec2.zero; Over = false; Mods = Modifiers.none; Space = false; Armed = None
          Inline = None; Clipboard = []; PasteCount = 0; NextGroup = 1
          Drag = Idle; LayerDrag = Idle; Ui = UiState.empty
          DarkDesign = true; Play = false; ShowCode = false; CodeScroll = 0.0f; InspectorScroll = 0.0f; LayersScroll = 0.0f; VariantOpen = false
          ShowGrid = true; ShowRulers = true; SnapOn = true
          Menu = None; Palette = None; Help = false; IconPicker = None; Toast = None }, Cmd.none

    // ---- reading the model ------------------------------------------------------------------------

    let selectedNodes (m: Model) : Node list = Doc.chosen m.Selected m.Nodes
    let private single (m: Model) : Node option = match m.Selected with [ id ] -> Doc.find id m.Nodes | _ -> None
    let pageRect (m: Model) : Rect = Rect.create 0.0f 0.0f m.Page.X m.Page.Y
    let toWorld (m: Model) (p: Vec2) : Vec2 = Viewport.toWorld m.View p
    let config (m: Model) : Gesture.Config =
        { Reach = Snap.reach m.View.Zoom; Grid = (if m.SnapOn then grid else 0.0f); MinSize = 16.0f; Targets = [ pageRect m ] }

    /// The elements as they would be if the running gesture ended now: what the surface draws.
    let shown (m: Model) : Node list =
        match m.Gesture with
        | Move _ -> Doc.place false m.Live.Items m.Nodes
        | Resize _ -> Doc.place true m.Live.Items m.Nodes
        | Rotate (c, _, _, _) ->
            (match m.Live.Angle, m.Selected with
             | Some a, [ id ] -> m.Nodes |> List.map (fun n -> if n.Id = id then { n with Rotation = a } else n)
             | _ -> m.Nodes)
        | _ -> m.Nodes

    /// The frame of the selection in the space of the page, as it is now.
    let selectionFrame (env: Env) (m: Model) : Rect option = Doc.boundsOf env (selectedNodes { m with Nodes = shown m })

    /// What the pointer (in the space of the surface) is over: a handle of the selection, its turn handle, an element, or nothing.
    let probe (env: Env) (m: Model) (p: Vec2) : Target =
        let sel = selectedNodes { m with Nodes = shown m }
        let screen =
            match Doc.boundsOf env sel with
            | Some f -> Some (Viewport.rectToScreen m.View f)
            | None -> None
        let near (a: Vec2) = Vec2.distance a p <= 8.0f
        let handle =
            match screen with
            | Some r -> Doc.handles sel |> List.tryFind (fun h -> near (Handle.position r h))
            | None -> None
        let turned =
            match sel, screen with
            | [ n ], Some r when not n.Locked ->
                let c = Rect.center r
                let top = Vec2.create c.X (r.Y - 26.0f)
                near (if n.Rotation = 0.0f then top else Doc.turn n.Rotation c top)
            | _ -> false
        match handle with
        | Some h -> OnHandle h
        | None when turned -> OnRotate
        | None ->
            match Doc.topAt env (3.0f / m.View.Zoom) m.Nodes (toWorld m p) with
            | Some id -> OnNode id
            | None -> OnNothing

    // ---- small steps ------------------------------------------------------------------------------

    let private mapNode id f (m: Model) =
        { m with Nodes = m.Nodes |> List.map (fun n -> if n.Id = id then f n else n) }

    let private mapSelected f (m: Model) =
        { m with Nodes = m.Nodes |> List.map (fun n -> if List.contains n.Id m.Selected then f n else n) }

    /// Elements added at the end (in front), selected.
    let private append (added: Node list) (m: Model) : Model =
        { m with Nodes = m.Nodes @ added; NextId = (added |> List.fold (fun a n -> max a (n.Id + 1)) m.NextId); Selected = added |> List.map (fun n -> n.Id) }

    let private addAt (kind: Kind) (x: float32) (y: float32) (m: Model) : Model =
        append [ newNode m.NextId kind (snap x) (snap y) ] m

    /// A new element where the palette puts it: in the middle of what can be seen of the page, cascaded so that new elements never stack exactly on top of each other.
    let private addCascaded (kind: Kind) (m: Model) : Model =
        let seen = Viewport.visible m.Surface m.View
        let mid = Vec2.create (seen.X + seen.W * 0.5f) (seen.Y + seen.H * 0.5f)
        let page = pageRect m
        let at = if Rect.contains mid page then mid else Rect.center page
        let k = float32 (m.Nodes.Length % 6) * 16.0f
        addAt kind (at.X - 60.0f + k) (at.Y - 20.0f + k) m

    /// The design surface as the one place a palette drop can land.
    let private surfaceSlot (canvas: Rect) : Slot = { Id = 0; Bounds = canvas; Flow = Flow.Down; Nests = true }

    let private moveLayer (m: Model) (id: int) (by: int) : Model =
        match Layers.stepped m.Nodes id by with
        | Some drop -> { m with Nodes = Layers.reorder m.Nodes id drop }
        | None -> m

    /// The selected elements moved to the front or the back of the stack, keeping their order among themselves.
    let private restack (front: bool) (m: Model) : Model =
        let mine, rest = m.Nodes |> List.partition (fun n -> List.contains n.Id m.Selected)
        { m with Nodes = (if front then rest @ mine else mine @ rest) }

    /// The selected elements one place towards the head of the list (back in the stack), a block of them together.
    let private towardsHead (isSelected: Node -> bool) (nodes: Node list) : Node list =
        nodes
        |> List.fold (fun acc x ->
            match acc with
            | h :: t when isSelected x && not (isSelected h) -> h :: x :: t
            | _ -> x :: acc) []
        |> List.rev

    /// The selected elements one place on in the stack: past the neighbour that is not selected.
    let private shiftStack (forward: bool) (m: Model) : Model =
        let isSelected (n: Node) = List.contains n.Id m.Selected
        { m with Nodes = (if forward then List.rev (towardsHead isSelected (List.rev m.Nodes)) else towardsHead isSelected m.Nodes) }

    let private align (env: Env) (a: Alignment) (m: Model) : Model =
        let sel = selectedNodes m
        let items = sel |> List.map (Doc.item env)
        let moved = if List.length sel > 1 then Arrange.align a items else Arrange.alignIn (pageRect m) a items
        { m with Nodes = Doc.place false moved m.Nodes }

    let private distribute (env: Env) (horizontal: bool) (m: Model) : Model =
        let moved = selectedNodes m |> List.map (Doc.item env) |> Arrange.distribute horizontal
        { m with Nodes = Doc.place false moved m.Nodes }

    /// The fit of the page into the surface, with room for the rulers' edge.
    let private fitPage (m: Model) : Viewport = Viewport.fit m.Surface 48.0f (pageRect m)

    let private zoomBy (up: bool) (m: Model) : Viewport =
        let anchor = Vec2.create (m.Surface.X * 0.5f) (m.Surface.Y * 0.5f)
        let target = Viewport.stepZoom up m.View.Zoom
        Viewport.zoomAt anchor (target / m.View.Zoom) m.View

    let private delete (m: Model) : Model =
        { m with Nodes = m.Nodes |> List.filter (fun n -> not (List.contains n.Id m.Selected)); Selected = [] }

    /// The selected elements as copies with fresh ids (and fresh groups, one for each group copied), placed `d` from where they are.
    let private copies (m: Model) (nodes: Node list) (d: float32) : Node list * int * int =
        let groups = nodes |> List.map (fun n -> n.Group) |> List.filter (fun g -> g <> 0) |> List.distinct
        let regroup g = match List.tryFindIndex ((=) g) groups with Some i -> m.NextGroup + i | None -> 0
        let made = nodes |> List.mapi (fun i n -> { Doc.copyOf (m.NextId + i) d d n with Group = regroup n.Group })
        made, m.NextId + made.Length, m.NextGroup + groups.Length

    let private pasteNodes (nodes: Node list) (m: Model) : Model =
        match nodes with
        | [] -> m
        | _ ->
            let step = float32 (m.PasteCount + 1) * 16.0f
            let made, next, nextGroup = copies m nodes step
            { (append made m) with NextId = next; NextGroup = nextGroup; PasteCount = m.PasteCount + 1 }

    let private duplicate (m: Model) : Model =
        match selectedNodes m with
        | [] -> m
        | sel ->
            let made, next, nextGroup = copies m sel 16.0f
            { (append made m) with NextId = next; NextGroup = nextGroup }

    let private group (m: Model) : Model =
        if List.length m.Selected < 2 then m
        else { (mapSelected (fun n -> { n with Group = m.NextGroup }) m) with NextGroup = m.NextGroup + 1 }

    let private ungroup (m: Model) : Model = mapSelected (fun n -> { n with Group = 0 }) m

    let private nudge (d: Vec2) (env: Env) (m: Model) : Model =
        let moved = selectedNodes m |> List.filter (fun n -> not n.Locked) |> List.map (Doc.item env) |> Arrange.nudge d
        { m with Nodes = Doc.place false moved m.Nodes }

    let private loaded (page: Vec2) (nodes: Node list) (m: Model) : Model =
        let top = nodes |> List.fold (fun a n -> max a (n.Id + 1)) 1
        let groups = nodes |> List.fold (fun a n -> max a (n.Group + 1)) 1
        { m with Nodes = nodes; NextId = top; NextGroup = groups; Page = page; Selected = []; Inline = None; Fitted = false }

    // ---- the keyboard -----------------------------------------------------------------------------

    /// Whether what is typed goes into a text (an element's, the inspector's field, the filter of a list, the palette's search) and not to the shortcuts.
    let typing (m: Model) : bool =
        m.Inline.IsSome || m.Palette.IsSome || m.IconPicker.IsSome || m.Ui.Focus = Some "insp-text" || m.Ui.Focus = Some "insp-icons"

    /// The text being typed: what is on top takes it (the palette's query, the filter of the icon list), then the element's own text, then the inspector's field.
    let private typeInto (apply: string -> string) (m: Model) : Model =
        match m.Palette, m.IconPicker, m.Inline, m.Ui.Focus, single m with
        | Some p, _, _, _, _ -> { m with Palette = Some { Query = apply p.Query; Index = 0 } }
        | _, Some q, _, _, _ -> { m with IconPicker = Some (apply q) }
        | _, _, Some id, _, _ -> mapNode id (fun n -> { n with Text = apply n.Text }) m
        | _, _, _, Some "insp-text", Some n -> mapNode n.Id (fun n -> { n with Text = apply n.Text }) m
        | _ -> m

    let private key (env: Env) (m: Model) (k: string) : Model =
        let step = if m.Mods.Shift then grid else 1.0f
        match m.Palette, m.Inline with
        | Some p, _ ->
            (match k with
             | "Escape" -> { m with Palette = None }
             | "Up" -> { m with Palette = Some { p with Index = max 0 (p.Index - 1) } }
             | "Down" -> { m with Palette = Some { p with Index = p.Index + 1 } }
             | "Tab" | "Enter" -> m
             | _ -> typeInto (TextEdit.apply m.Ui.Shift k) m)
        | None, Some _ ->
            (match k with
             | "Enter" | "Escape" -> { m with Inline = None }
             | "Tab" -> m
             | _ -> typeInto (TextEdit.apply m.Ui.Shift k) m)
        | None, None ->
            match m.IconPicker, m.Ui.Focus, single m with
            | Some _, _, _ when k = "Escape" -> { m with IconPicker = None }
            | Some _, _, _ when k <> "Tab" && k <> "Enter" -> typeInto (TextEdit.apply m.Ui.Shift k) m
            | _, Some "insp-text", Some _ when k <> "Tab" ->
                (match k with
                 | "Enter" | "Escape" -> { m with Ui = UiState.update m.Ui UiMsg.Blur }
                 | _ -> typeInto (TextEdit.apply m.Ui.Shift k) m)
            | _ ->
                match k with
                | "Escape" ->
                    if Gesture.isActive m.Gesture then { m with Gesture = NoGesture; Live = Gesture.none }
                    elif m.Drag <> Idle then { m with Drag = Idle }
                    elif m.LayerDrag <> Idle then { m with LayerDrag = Idle }
                    elif m.Menu.IsSome then { m with Menu = None }
                    elif m.Help then { m with Help = false }
                    elif m.VariantOpen then { m with VariantOpen = false }
                    elif not m.Selected.IsEmpty then { m with Selected = [] }
                    else m
                | "Left" -> nudge (Vec2.create (-step) 0.0f) env m
                | "Right" -> nudge (Vec2.create step 0.0f) env m
                | "Up" -> nudge (Vec2.create 0.0f (-step)) env m
                | "Down" -> nudge (Vec2.create 0.0f step) env m
                | _ -> m

    // ---- the pointer on the surface ---------------------------------------------------------------

    let private down (env: Env) (m: Model) (p: Vec2) (button: int) : Model =
        let m = { m with Menu = None; Pointer = p; Over = true; Ui = UiState.update m.Ui UiMsg.Blur; VariantOpen = false }
        if m.Play then m
        elif button = 1 || (button = 0 && m.Space) then { m with Pan = Some (p, m.View.Pan) }
        elif button = 2 then
            // a right press picks what is under it (unless it is picked already) and opens the menu for it
            let hit = Doc.topAt env (3.0f / m.View.Zoom) m.Nodes (toWorld m p)
            let sel = match hit with Some id when not (List.contains id m.Selected) -> Doc.withGroup m.Nodes [ id ] | Some _ -> m.Selected | None -> []
            let entries =
                if sel.IsEmpty then [ "paste"; "select-all"; "-"; "zoom-fit"; "toggle-grid"; "toggle-rulers" ]
                else [ "cut"; "copy"; "paste"; "duplicate"; "delete"; "-"; "group"; "ungroup"; "-"; "to-front"; "to-back"; "-"; "lock"; "hide" ]
            { m with Selected = sel; Menu = Some { At = p; Entries = entries } }
        elif button <> 0 then m
        else
            let w = toWorld m p
            let sel = selectedNodes m
            match probe env m p with
            | OnHandle h -> { m with Gesture = Gesture.resize h w (sel |> List.map (Doc.item env)); Live = Gesture.none; Armed = None }
            | OnRotate ->
                (match sel with
                 | [ n ] -> { m with Gesture = Gesture.rotate (Rect.center (Doc.frame env n)) w n.Rotation; Live = Gesture.none; Armed = None }
                 | _ -> m)
            | OnNode id ->
                let hit = Doc.withGroup m.Nodes [ id ]
                let picked =
                    if m.Mods.Shift then
                        if hit |> List.forall (fun i -> List.contains i m.Selected) then m.Selected |> List.filter (fun i -> not (List.contains i hit))
                        else m.Selected @ (hit |> List.filter (fun i -> not (List.contains i m.Selected)))
                    elif List.contains id m.Selected then m.Selected
                    else hit
                let was = (m.Selected = [ id ])
                { m with Selected = picked
                         Gesture = Gesture.move w (picked |> List.choose (fun i -> Doc.find i m.Nodes) |> List.filter (fun n -> not n.Locked) |> List.map (Doc.item env))
                         Live = Gesture.none
                         Armed = (match Doc.find id m.Nodes with Some n when was && Kind.hasText n.Kind -> Some id | _ -> None) }
            | OnNothing ->
                { m with Selected = (if m.Mods.Shift then m.Selected else [])
                         Gesture = Gesture.marquee w m.Mods.Shift (if m.Mods.Shift then m.Selected else []); Live = Gesture.none; Armed = None }

    let private moved (env: Env) (m: Model) (p: Vec2) : Model =
        let m = { m with Pointer = p; Over = true }
        match m.Pan with
        | Some (origin, pan0) -> { m with View = { m.View with Pan = Vec2.add pan0 (Vec2.sub p origin) } }
        | None ->
            if Gesture.isActive m.Gesture then
                let g, live = Gesture.drag (config m) m.Mods (Doc.items env m.Nodes) (toWorld m p) m.Gesture
                { m with Gesture = g; Live = live }
            else m

    let private up (env: Env) (m: Model) (p: Vec2) (button: int) : Model =
        let m = { m with Pointer = p }
        match m.Pan with
        | Some _ -> { m with Pan = None }
        | None when button <> 0 -> m
        | None ->
            let far = Gesture.moved m.View.Zoom m.Gesture
            let ended = { m with Gesture = NoGesture; Live = Gesture.none }
            match m.Gesture with
            | Marquee (_, _, additive, before) when far ->
                let box = defaultArg m.Live.Box (Rect.create 0.0f 0.0f 0.0f 0.0f)
                { ended with Selected = Doc.withGroup m.Nodes (Selection.within additive before box (Doc.pickable env m.Nodes)) }
            | Move _ when far -> { ended with Nodes = Doc.place false m.Live.Items m.Nodes }
            | Resize _ when far -> { ended with Nodes = Doc.place true m.Live.Items m.Nodes }
            | Rotate _ when far ->
                (match m.Live.Angle, m.Selected with
                 | Some a, [ id ] -> mapNode id (fun n -> { n with Rotation = a }) ended
                 | _ -> ended)
            | Move _ ->
                // a click: on one of several selected things it narrows the selection to that one; on the one that was the only one selected it opens its text for typing
                (match m.Armed with
                 | Some id when not m.Mods.Shift -> { ended with Inline = Some id; Ui = UiState.update ended.Ui UiMsg.Blur }
                 | _ ->
                    match Doc.topAt env (3.0f / m.View.Zoom) m.Nodes (toWorld m p) with
                    | Some id when not m.Mods.Shift && List.length m.Selected > 1 -> { ended with Selected = Doc.withGroup m.Nodes [ id ] }
                    | _ -> ended)
            | _ -> ended

    let private wheel (m: Model) (d: Vec2) : Model =
        if m.Mods.Ctrl then { m with View = Viewport.zoomAt m.Pointer (Viewport.wheelFactor d.Y) m.View }
        elif m.Mods.Shift then { m with View = Viewport.panBy (Vec2.create (d.Y * 48.0f) 0.0f) m.View }
        else { m with View = Viewport.panBy (Vec2.create (-d.X * 48.0f) (d.Y * 48.0f)) m.View }

    // ---- one step ---------------------------------------------------------------------------------

    let private stepOnce (env: Env) (m: Model) (msg: Msg) : Model =
        match msg with
        | UiMsg u -> { m with Ui = UiState.update m.Ui u }
        // they act on the log, not on the elements: `update` answers them before a step is taken
        | Undo | Redo -> m
        | SaveFile | CopyCode | CopyJson | OpenFile | PasteDocument -> m
        | Resized size ->
            let m1 = { m with Surface = size }
            if m.Fitted || size.X < 64.0f || size.Y < 64.0f then m1 else { m1 with View = fitPage m1; Fitted = true }
        | SurfaceDown (p, button) -> down env m p button
        | SurfaceMove p -> moved env m p
        | SurfaceUp (p, button) -> up env m p button
        | SurfaceLeave -> { m with Over = false }
        | Wheel d -> wheel m d
        | SetMods mask -> { m with Mods = Modifiers.ofMask mask; Space = (mask &&& 8) <> 0 }
        | Select ids -> { m with Selected = Doc.withGroup m.Nodes ids }
        | Add kind -> addCascaded kind m
        | AddAt (kind, p) -> addAt kind p.X p.Y m
        | DragPress (kind, p) -> { m with Drag = Drag.press kind p }
        | DragMove (p, canvas) -> { m with Drag = Drag.move [ surfaceSlot canvas ] p m.Drag }
        | DragRelease (p, canvas) ->
            let landed = Drag.move [ surfaceSlot canvas ] p m.Drag
            let m1 = { m with Drag = Idle }
            (match m.Drag, Drag.release landed with
             // let go without having moved: a click on the entry adds it
             | Pressed (kind, _), _ -> addCascaded kind m1
             // let go over the surface: the element lands there, at the place of the page that is under the pointer
             | _, Some (kind, _) when Rect.contains p canvas ->
                let w = toWorld m (Vec2.create (p.X - canvas.X) (p.Y - canvas.Y))
                addAt kind w.X w.Y m1
             | _ -> m1)
        | DragCancel -> { m with Drag = Idle }
        | LayerPress (id, p) -> { m with LayerDrag = Drag.press id p; Selected = (if m.Mods.Shift then m.Selected @ [ id ] else [ id ]) }
        | LayerMove p -> { m with LayerDrag = Drag.move (Layers.slots m.Nodes) p m.LayerDrag }
        | LayerRelease p ->
            let landed = Drag.move (Layers.slots m.Nodes) p m.LayerDrag
            let m1 = { m with LayerDrag = Idle }
            (match Drag.release landed with
             | Some (id, drop) -> { m1 with Nodes = Layers.reorder m.Nodes id drop }
             | None -> m1)
        | LayerCancel -> { m with LayerDrag = Idle }
        | MoveLayer (id, by) -> moveLayer m id by
        | BeginInline id ->
            (match Doc.find id m.Nodes with
             | Some n when Kind.hasText n.Kind && not m.Play && not n.Locked -> { m with Inline = Some id; Selected = [ id ]; Ui = UiState.update m.Ui UiMsg.Blur }
             | _ -> m)
        | EndInline -> { m with Inline = None }
        | MoveTo (id, x, y) -> mapNode id (fun n -> { n with X = x; Y = y }) m
        | SetW (id, w) -> mapNode id (fun n -> { n with W = max 8.0f (Scalar.round w) }) m
        | SetH (id, h) -> mapNode id (fun n -> { n with H = max 8.0f (Scalar.round h) }) m
        | SetText (id, t) -> mapNode id (fun n -> { n with Text = t }) m
        | SetOn (id, v) -> mapNode id (fun n -> { n with On = v }) m
        | SetValue (id, v) -> mapNode id (fun n -> { n with Value = v }) m
        | SetFontSize (id, v) -> mapNode id (fun n -> { n with FontSize = Scalar.clamp 8.0f 96.0f v }) m
        | SetRotation (id, v) -> mapNode id (fun n -> { n with Rotation = Rotation.normalise 0.0f v }) m
        | SetOpacity (id, v) -> mapNode id (fun n -> { n with Opacity = Scalar.clamp 0.0f 1.0f v }) m
        | SetOpacityAll v -> mapSelected (fun n -> { n with Opacity = Scalar.clamp 0.0f 1.0f v }) m
        | SetTone (id, t) -> mapNode id (fun n -> { n with Tone = max 0 (min (tones.Length - 1) t) }) m
        | SetRadius (id, v) -> mapNode id (fun n -> { n with Radius = Scalar.clamp 0.0f 64.0f v }) m
        | SetIcon (id, name) -> mapNode id (fun n -> { n with Text = name }) { m with IconPicker = None }
        | SetPage size -> { m with Page = size; Fitted = false }
        | ToggleVariantMenu -> { m with VariantOpen = not m.VariantOpen }
        | SetVariant (id, v) -> mapNode id (fun n -> { n with Variant = v }) { m with VariantOpen = false }
        | PickIcons q -> { m with IconPicker = q }
        | Delete -> delete m
        | Duplicate -> duplicate m
        | Copy -> { m with Clipboard = selectedNodes m; PasteCount = 0 }
        | Cut -> delete { m with Clipboard = selectedNodes m; PasteCount = 0 }
        | Paste -> pasteNodes m.Clipboard m
        | PasteNodes nodes -> pasteNodes nodes m
        | SelectAll -> { m with Selected = m.Nodes |> List.filter (fun n -> not n.Hidden && not n.Locked) |> List.map (fun n -> n.Id) }
        | Deselect -> { m with Selected = [] }
        | GroupSel -> group m
        | UngroupSel -> ungroup m
        | ToFront -> restack true m
        | ToBack -> restack false m
        | Forward -> shiftStack true m
        | Backward -> shiftStack false m
        | AlignSel a -> align env a m
        | DistributeSel horizontal -> distribute env horizontal m
        | NudgeSel d -> nudge d env m
        | ToggleLock id -> mapNode id (fun n -> { n with Locked = not n.Locked }) m
        | ToggleHidden id -> mapNode id (fun n -> { n with Hidden = not n.Hidden }) { m with Selected = m.Selected |> List.filter ((<>) id) }
        | LockSel ->
            let lock = selectedNodes m |> List.exists (fun n -> not n.Locked)
            { (mapSelected (fun n -> { n with Locked = lock }) m) with Selected = (if lock then [] else m.Selected) }
        | HideSel -> { (mapSelected (fun n -> { n with Hidden = true }) m) with Selected = [] }
        | UnlockAll -> { m with Nodes = m.Nodes |> List.map (fun n -> { n with Locked = false }) }
        | ShowAll -> { m with Nodes = m.Nodes |> List.map (fun n -> { n with Hidden = false }) }
        | Template id ->
            (match templates |> List.tryFind (fun (i, _, _, _) -> i = id) with
             | Some (_, _, page, nodes) -> loaded page nodes m
             | None -> m)
        | LoadDocument (page, nodes) -> loaded page nodes m
        | ZoomIn -> { m with View = zoomBy true m }
        | ZoomOut -> { m with View = zoomBy false m }
        | ZoomFit -> { m with View = fitPage m }
        | Zoom100 -> { m with View = Viewport.centred m.Surface 1.0f (Rect.center (pageRect m)) }
        | ZoomSelection ->
            (match selectionFrame env m with
             | Some f -> { m with View = Viewport.fit m.Surface 96.0f f }
             | None -> { m with View = fitPage m })
        | ToggleGrid -> { m with ShowGrid = not m.ShowGrid }
        | ToggleRulers -> { m with ShowRulers = not m.ShowRulers }
        | ToggleSnap -> { m with SnapOn = not m.SnapOn }
        | ToggleTheme -> { m with DarkDesign = not m.DarkDesign }
        | TogglePlay -> { m with Play = not m.Play; Selected = (if m.Play then m.Selected else []); Gesture = NoGesture; Menu = None; Inline = None }
        | ToggleCode -> { m with ShowCode = not m.ShowCode; CodeScroll = 0.0f }
        | ScrollCode v -> { m with CodeScroll = v }
        | ScrollInspector v -> { m with InspectorScroll = v }
        | ScrollLayers v -> { m with LayersScroll = v }
        | OpenMenu (at, entries) -> { m with Menu = Some { At = at; Entries = entries } }
        | CloseMenu -> { m with Menu = None }
        | OpenPalette -> { m with Palette = Some { Query = ""; Index = 0 }; Menu = None; Help = false }
        | ClosePalette -> { m with Palette = None }
        | PaletteMove by -> (match m.Palette with Some p -> { m with Palette = Some { p with Index = max 0 (p.Index + by) } } | None -> m)
        | OpenHelp -> { m with Help = true; Menu = None; Palette = None }
        | CloseHelp -> { m with Help = false }
        | Notify text -> { m with Toast = Some text }
        | ClearToast -> { m with Toast = None }
        | Key k -> key env m k
        | Typed text -> typeInto (TextEdit.typed text) m
        // the shortcuts are the application's (the commands know them): a chord that reaches the model unresolved does nothing
        | Chord _ -> m

    /// The strip of the rulers: the surface's own coordinates start inside it (`Layout.canvas`).
    let rulerStrip = 20.0f
    let private cornerOf (m: Model) : float32 = if m.ShowRulers && not m.Play then rulerStrip else 0.0f

    /// A step, and the end of the typing on the surface when the element is no longer the one selected, or is gone, or the surface is not being edited.
    let private step (env: Env) (m: Model) (msg: Msg) : Model =
        let r = stepOnce env m msg
        // the corner the surface's coordinates start at has moved (the rulers came or went, the preview began or ended) and the pointer has not: it is where it was on the screen
        let r = (let d = cornerOf m - cornerOf r in if d = 0.0f then r else { r with Pointer = Vec2.add r.Pointer (Vec2.create d d) })
        match r.Inline with
        | Some id when r.Selected <> [ id ] || r.Play || not (r.Nodes |> List.exists (fun n -> n.Id = id)) -> { r with Inline = None }
        | _ -> r

    // ---- the log ----------------------------------------------------------------------------------

    let private snapshot (m: Model) : Snapshot = { Nodes = m.Nodes; NextId = m.NextId; Selected = m.Selected; Page = m.Page }

    /// The set of elements as one item, so that the log of changes is `Replace [0]` of it.
    let private shape : Shape<Snapshot> = { Kids = (fun _ -> []); WithKids = (fun s _ -> s) }

    /// What ends a step of the log, so that the next change is a step of its own: another element, another text.
    let private closed (h: History<Snapshot>) : History<Snapshot> = { h with Open = "" }

    /// Which steps of the log one message continues: the width of one drag of a slider, the keystrokes into one text, the nudges of one selection are one step.
    let private logKey (m: Model) (msg: Msg) : string =
        let sel = String.Join(",", m.Selected |> List.map string)
        match msg with
        | Key ("Enter" | "Escape" | "Tab") -> ""
        | Key _ | Typed _ when m.Inline.IsSome -> "inline:" + sel
        | Key _ | Typed _ when m.Ui.Focus = Some "insp-text" -> "text:" + sel
        | Key ("Left" | "Right" | "Up" | "Down") | NudgeSel _ -> "nudge:" + sel
        | MoveTo (id, _, _) -> "move:" + string id
        | SetW (id, _) -> "w:" + string id
        | SetH (id, _) -> "h:" + string id
        | SetText (id, _) -> "text:" + string id
        | SetValue (id, _) -> "value:" + string id
        | SetFontSize (id, _) -> "fontsize:" + string id
        | SetRotation (id, _) -> "rotation:" + string id
        | SetOpacity (id, _) -> "opacity:" + string id
        | SetOpacityAll _ -> "opacity:" + sel
        | SetRadius (id, _) -> "radius:" + string id
        | _ -> ""

    let private restore (s: Snapshot) (h: History<Snapshot>) (m: Model) : Model =
        { m with Nodes = s.Nodes; NextId = s.NextId; Selected = s.Selected; Page = s.Page; History = h; VariantOpen = false; Inline = None }

    let canUndo (m: Model) : bool = History.canUndo m.History
    let canRedo (m: Model) : bool = History.canRedo m.History

    /// What a message changes in the document, as a step of the log: the pointer, the view and the lists move all the time and change no element.
    let private recorded (env: Env) (m: Model) (msg: Msg) : Model =
        let m' = step env m msg
        if m'.Nodes = m.Nodes && m'.NextId = m.NextId && m'.Page = m.Page then
            // another selection ends the step in progress (the next drag is another step)
            (if m'.Selected <> m.Selected then { m' with History = closed m'.History } else m')
        else
            { m' with History = History.record (logKey m msg) (Replace ([ 0 ], snapshot m, snapshot m')) m.History }

    let update (env: Env) (m: Model) (msg: Msg) : Model * Cmd<Msg> =
        match msg with
        | Undo | Key "Undo" ->
            (match History.undo shape [ snapshot m ] m.History with
             | Some ([ s ], h) -> restore s h m
             | _ -> m), Cmd.none
        | Redo | Key "Redo" ->
            (match History.redo shape [ snapshot m ] m.History with
             | Some ([ s ], h) -> restore s h m
             | _ -> m), Cmd.none
        // the pointer and the focus move all the time and change no element: no log, no comparison
        | UiMsg u ->
            let m' = step env m msg
            // another control gets the focus: what is typed next is a change of its own
            (match u with
             // the focus of an element on the surface is its selection (the keyboard walks the elements; assistive technology activates them)
             | UiMsg.Focus id when id.StartsWith "node-" ->
                { m' with Selected = (match Numbers.parseInt (id.Substring 5) with Some n -> Doc.withGroup m'.Nodes [ n ] | None -> m'.Selected); History = closed m'.History }
             | UiMsg.Focus _ | UiMsg.Blur -> { m' with History = closed m'.History }
             | _ -> m'), Cmd.none
        | SurfaceMove _ | Wheel _ | SetMods _ | Resized _ | SurfaceLeave | ScrollCode _ | ScrollInspector _ | ScrollLayers _ -> step env m msg, Cmd.none
        | _ -> recorded env m msg, Cmd.none
