namespace FSharp.Wasm.Ide.WidgetEditor

open FSharp.Math
open FSharp.Wasm.Graph
open FSharp.Wasm.Info

/// A design as a document of the data layer (docs/widget-graph.md of the GUI, step 2): the page is an `Info.Element` `ui.page` with the elements as its children, each of a kind of `FSharp.Gui.Screen`.
/// What the surface does with an element (`X`, `Y`, `Locked`, `Hidden`, `Group`) is the editor's and goes along, so that nothing is lost on the way to a document.  The id of an element is its place in the
/// document, not a property: a page read from a document gives the ids `1, 2, 3...` in the order of the stack, as a file always did.
module Page =

    let private kinds =
        [ KButton, "ui.button"; KLabel, "ui.label"; KHeading, "ui.heading"; KToggle, "ui.toggle"; KCheck, "ui.check"; KSlider, "ui.slider"
          KText, "ui.text"; KProgress, "ui.progress"; KCard, "ui.card"; KDivider, "ui.divider"; KBox, "ui.box"; KIcon, "ui.icon" ]

    [<Literal>]
    let PageKind = "ui.page"

    /// The element as data: an `Info.Element` of the kinds that `FSharp.Gui.Screen` draws.
    let nodeToElement (n: Node) : Element =
        let kind = kinds |> List.find (fun (k, _) -> k = n.Kind) |> snd
        let num (v: float32) = Num(float v)
        Element.leaf kind
            [ "text", Atom.Text n.Text; "variant", Atom.Text (Model.variantName n.Variant); "on", Bool n.On; "value", num n.Value
              "x", num n.X; "y", num n.Y; "w", num n.W; "h", num n.H; "fontSize", num n.FontSize; "rotation", num n.Rotation; "opacity", num n.Opacity
              "tone", Num(float n.Tone); "radius", num n.Radius; "locked", Bool n.Locked; "hidden", Bool n.Hidden; "group", Num(float n.Group) ]

    /// The element of a design, with the id that it is to have; what the element does not say is what a new element of its kind has (so that a document of an older editor opens in a newer one).
    let nodeOfElement (id: int) (e: Element) : Node option =
        match kinds |> List.tryFind (fun (_, name) -> name = e.Kind) with
        | None -> None
        | Some(kind, _) ->
            let d = Model.newNode id kind 0.0f 0.0f
            let num (name: string) (fallback: float32) = match Element.prop name e with Num v -> float32 v | _ -> fallback
            let int' (name: string) (fallback: int) = match Element.prop name e with Num v -> int v | _ -> fallback
            let flag (name: string) (fallback: bool) = match Element.prop name e with Bool b -> b | _ -> fallback
            let text (name: string) (fallback: string) = match Element.prop name e with Atom.Text s -> s | _ -> fallback
            let variant = text "variant" (Model.variantName d.Variant)
            Some { d with
                     X = num "x" d.X; Y = num "y" d.Y; W = num "w" d.W; H = num "h" d.H
                     Text = text "text" d.Text
                     On = flag "on" d.On
                     Value = num "value" d.Value
                     Variant = (match Model.variants |> List.tryFind (fun v -> Model.variantName v = variant) with Some v -> v | None -> d.Variant)
                     FontSize = num "fontSize" d.FontSize
                     Rotation = num "rotation" d.Rotation
                     Opacity = num "opacity" d.Opacity
                     Tone = int' "tone" d.Tone
                     Radius = num "radius" d.Radius
                     Locked = flag "locked" d.Locked
                     Hidden = flag "hidden" d.Hidden
                     Group = int' "group" d.Group }

    /// The page and its elements as one element.
    let root (page: Vec2) (nodes: Node list) : Element =
        Element.node PageKind [ "w", Num(float page.X); "h", Num(float page.Y) ] (nodes |> List.map nodeToElement)

    /// The page and the elements of a `ui.page` (the page as large as the file said, or not smaller than a pointer can work with: 16 pixels).  Elements of a kind that nobody knows are left out.
    let ofRoot (e: Element) : (Vec2 * Node list) option =
        if e.Kind <> PageKind then None
        else
            let size name fallback = match Element.prop name e with Num v when v >= 16.0 -> float32 v | _ -> fallback
            let nodes = e.Kids |> List.choose (nodeOfElement 0) |> List.mapi (fun i n -> { n with Id = i + 1 })
            Some(Vec2.create (size "w" 1280.0f) (size "h" 800.0f), nodes)

    /// The design as nodes of a `Doc`: the first consumer of the graph half of `Info`.
    let create (doc: Doc) (page: Vec2) (nodes: Node list) : Info.Placed * Applied = Info.create doc (root page nodes)

    /// The design that the node `id` of a `Doc` holds.
    let read (doc: Doc) (id: int) : (Vec2 * Node list) option = ofRoot (Info.read doc id)

    /// The design changed in a `Doc` by the smallest patch: what did not change stays as it is, with its ids.
    let update (doc: Doc) (id: int) (page: Vec2) (nodes: Node list) : Info.Placed * Applied = Info.update doc id (root page nodes)

    // ---- the history -------------------------------------------------------------------------------------------------------------------
    // The log of the editor is a `Graph.Timeline` over a document that holds the design *with its ids, the next id and the selection*: undoing an addition puts the selection back, and a later addition
    // does not reuse an id.  That is not the file (which has no ids and no selection): it is what a step of the log must be able to give back.

    let private selectionText (ids: int list) : string = System.String.Join(",", ids |> List.map string)

    let private selectionOfText (text: string) : int list =
        text.Split([| ',' |], System.StringSplitOptions.RemoveEmptyEntries) |> Array.toList |> List.choose FSharp.Wasm.Data.Numbers.parseInt

    /// What a step of the log holds of a model.
    let historyRoot (s: Snapshot) : Element =
        let withId (n: Node) = { nodeToElement n with Props = ("id", Num(float n.Id)) :: (nodeToElement n).Props |> List.sortBy fst }
        Element.node PageKind
            [ "w", Num(float s.Page.X); "h", Num(float s.Page.Y); "next", Num(float s.NextId); "selected", Atom.Text (selectionText s.Selected) ]
            (s.Nodes |> List.map withId)

    /// What `historyRoot` made, with the ids that it held.
    let ofHistoryRoot (e: Element) : Snapshot option =
        if e.Kind <> PageKind then None
        else
            let nodes = e.Kids |> List.choose (fun k -> match Element.prop "id" k with Num id -> nodeOfElement (int id) k | _ -> None)
            let num name fallback = match Element.prop name e with Num v -> float32 v | _ -> fallback
            Some { Nodes = nodes; NextId = (match Element.prop "next" e with Num v -> int v | _ -> 1); Selected = selectionOfText (Element.str "selected" e); Page = Vec2.create (num "w" 1280.0f) (num "h" 800.0f) }
