namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Data
open FSharp.Wasm.Graph
open FSharp.Wasm.Info
open FSharp.Gui

/// A document as text: what is saved in the browser, downloaded as a file and put on the clipboard (so that elements copied in one editor can be pasted into another).
/// What a file lacks is the default of a new element, so that a document written by an older editor still opens in a newer one.
module Persist =

    let format = "fsharp-wasm-widget-editor"

    let private num (v: float32) : Json = JNum (float (MathF.Round(v * 1000.0f)) / 1000.0)

    let nodeToJson (n: Node) : Json =
        JObj [ "id", JNum (float n.Id)
               "kind", JStr (Kind.name n.Kind)
               "x", num n.X; "y", num n.Y; "w", num n.W; "h", num n.H
               "text", JStr n.Text
               "on", JBool n.On
               "value", num n.Value
               "variant", JStr (Model.variantName n.Variant)
               "fontSize", num n.FontSize
               "rotation", num n.Rotation
               "opacity", num n.Opacity
               "tone", JNum (float n.Tone)
               "radius", num n.Radius
               "locked", JBool n.Locked
               "hidden", JBool n.Hidden
               "group", JNum (float n.Group) ]

    let nodeOfJson (j: Json) : Node option =
        let name = Json.stringOr "kind" "" j
        match Kind.all |> List.tryFind (fun k -> Kind.name k = name) with
        | None -> None
        | Some kind ->
            let d = Model.newNode (Json.intOr "id" 0 j) kind 0.0f 0.0f
            let f (key: string) (fallback: float32) = float32 (Json.numberOr key (float fallback) j)
            let variant = Json.stringOr "variant" (Model.variantName d.Variant) j
            Some { d with
                     X = f "x" d.X; Y = f "y" d.Y; W = f "w" d.W; H = f "h" d.H
                     Text = Json.stringOr "text" d.Text j
                     On = Json.boolOr "on" d.On j
                     Value = f "value" d.Value
                     Variant = (match Model.variants |> List.tryFind (fun v -> Model.variantName v = variant) with Some v -> v | None -> d.Variant)
                     FontSize = f "fontSize" d.FontSize
                     Rotation = f "rotation" d.Rotation
                     Opacity = f "opacity" d.Opacity
                     Tone = Json.intOr "tone" d.Tone j
                     Radius = f "radius" d.Radius
                     Locked = Json.boolOr "locked" d.Locked j
                     Hidden = Json.boolOr "hidden" d.Hidden j
                     Group = Json.intOr "group" d.Group j }

    /// The first format: the elements as a flat list of records (`"nodes"`).  Still what the clipboard carries, so that an older editor can paste what a newer one copied.
    let documentV1ToJson (page: Vec2) (nodes: Node list) : string =
        Json.pretty (JObj [ "format", JStr format
                            "version", JNum 1.0
                            "page", JArr [ num page.X; num page.Y ]
                            "nodes", JArr (nodes |> List.map nodeToJson) ])

    let private atomToJson (a: Atom) : Json =
        match a with
        | Nil -> JNull
        | Bool b -> JBool b
        | Num n -> JNum n
        | Atom.Text t -> JStr t
        | Ref k -> JObj [ "ref", JNum (float k) ]

    let private atomOfJson (j: Json) : Atom =
        match j with
        | JBool b -> Bool b
        | JNum n -> Num n
        | JStr t -> Atom.Text t
        | JObj [ "ref", JNum k ] -> Ref (int k)
        | _ -> Nil

    /// An element as JSON: its kind, its properties as an object and its children.
    let rec private elementToJson (e: Element) : Json =
        JObj [ "kind", JStr e.Kind
               "props", JObj (e.Props |> List.map (fun (name, v) -> name, atomToJson v))
               "kids", JArr (e.Kids |> List.map elementToJson) ]

    let rec private elementOfJson (j: Json) : Element =
        let props = match Json.field "props" j with Some (JObj members) -> members |> List.map (fun (name, v) -> name, atomOfJson v) | _ -> []
        Element.node (Json.stringOr "kind" "" j) props (Json.listOf "kids" j |> List.map elementOfJson)

    /// The document of the editor as it is saved: the page as one element with the elements under it (docs/widget-graph.md), version 2.  `documentOfJson` reads this and the first format.
    let documentToJson (page: Vec2) (nodes: Node list) : string =
        Json.pretty (JObj [ "format", JStr format
                            "version", JNum 2.0
                            "root", elementToJson (Page.root page nodes) ])

    /// The elements of a document, given new ids in the order they come (a paste gets its own anyway; a file keeps the order of the stack).
    let private nodesIn (j: Json) : Node list =
        Json.listOf "nodes" j |> List.choose nodeOfJson |> List.mapi (fun i n -> { n with Id = i + 1 })

    let private ours (text: string) : Json option =
        match Json.tryParse text with
        | Some j when Json.stringOr "format" "" j = format -> Some j
        | _ -> None

    /// The page and the elements of a document, or nothing when the text is not one.
    let documentOfJson (text: string) : (Vec2 * Node list) option =
        match ours text with
        | Some j when (Json.field "root" j).IsSome -> Page.ofRoot (elementOfJson (Json.field "root" j).Value)
        | Some j ->
            let page =
                match Json.listOf "page" j with
                | [ JNum w; JNum h ] when w >= 16.0 && h >= 16.0 -> Vec2.create (float32 w) (float32 h)
                | _ -> Vec2.create 1280.0f 800.0f
            Some (page, nodesIn j)
        | None -> None

    /// The elements of a document without its page: what a paste takes.
    let nodesOfJson (text: string) : Node list option =
        match ours text with
        | Some j when (Json.field "root" j).IsSome -> Page.ofRoot (elementOfJson (Json.field "root" j).Value) |> Option.map snd
        | Some j -> Some (nodesIn j)
        | None -> None

    let clipboardJson (nodes: Node list) : string = documentV1ToJson Vec2.zero nodes
