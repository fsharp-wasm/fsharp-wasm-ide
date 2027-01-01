namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Edit
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Gui
open FSharp.Wasm.Graph
open FSharp.Wasm.Info

/// What the editor asks of the platform.  The model is pure and asks by messages (`SaveFile`, `CopyJson`, ...); the application answers them with these, so that the same program runs under a
/// headless test (`Effects.none`) and in the browser (local storage, a download, the clipboard).
type Effects =
    { /// Keeps the document between sessions; called after every change of the elements.
      Remember: string -> unit
      /// The document `Remember` kept, or "".
      Recall: unit -> string
      /// Gives the person a file: its name and its text.
      Download: string -> string -> unit
      /// Puts text on the system clipboard.
      Copy: string -> unit
      /// Reads the system clipboard: the text reaches the callback, possibly later, "" when it cannot be read.
      Read: (string -> unit) -> unit
      /// Asks the person for a document file: its text reaches the callback, later; never when the dialog is cancelled.
      Pick: (string -> unit) -> unit }

module Effects =
    let none : Effects = { Remember = ignore; Recall = (fun () -> ""); Download = (fun _ _ -> ()); Copy = ignore; Read = (fun k -> k ""); Pick = ignore }

/// Hosts the program: the model changes in `Dispatch`, which the handlers of the scene call, and the next frame's `Build` draws it.  A key, a typed text or a chord is first read as a command
/// (the list in `Commands` is the one place that knows the keys) unless the person is typing into a text.
type App(text: ITextEngine, effects: Effects) =
    let mutable model : Model = fst (Model.init ())
    let mutable version = 0
    /// The toast on show and the time it was first drawn: it goes after a few seconds.
    let mutable toastSeen : (string * float32) option = None

    let measuring () : Ui<Msg> = { Theme = Theme.dark; Text = text; State = UiState.empty; Time = 0.0f; Lift = UiMsg; Send = ignore }

    /// The log: a `Graph.Timeline` over a document that holds the design (with its ids and the selection, `Page.historyRoot`).  Every change of the elements is a step of it; the moves of one drag, the keystrokes of one
    /// text and the nudges of one element are one step (`Model.logKey`).  It is the host's, so that the model and its update are values.
    let mutable doc = Doc(1)
    let mutable root = 0
    let mutable timeline = Timeline(doc)
    /// The selection that the document holds: it is brought up to date (outside the log, a selection is no step to undo) before a step is written, so that undoing the step gives the selection that it started with.
    let mutable docSelected : int list = []

    /// The log starts from a model: what is in it now is the starting point, not a step to undo.
    let startLog (m: Model) =
        doc <- Doc(1)
        root <- (fst (Info.create doc (Page.historyRoot (Model.snapshot m)))).Id
        timeline <- Timeline(doc)
        timeline.Limit <- 200
        // the tape of a session keeps every step: a long one would grow without end; twice the undo is plenty to read what happened to a node
        timeline.TapeLimit <- 400
        docSelected <- m.Selected

    do
        // the document of the last session, when there is one; it is the starting point, not a step to undo
        match Persist.documentOfJson (effects.Recall ()) with
        | Some (page, nodes) when not nodes.IsEmpty ->
            let loaded, _ = Model.update (Nodes.env (measuring ())) model (LoadDocument(page, nodes))
            model <- loaded
        | _ -> ()
        startLog model

    member _.Model = model
    /// Counts the messages `update` has seen: a host that draws only what changed compares it between frames.
    member _.Version = version
    /// A toast is on show: the host draws every frame until it is gone.
    member _.Animating = model.Toast.IsSome

    member this.Ui(time: float32) : Ui<Msg> =
        { Theme = Theme.dark; Text = text; State = model.Ui; Time = time; Lift = UiMsg; Send = this.Dispatch }

    member this.Env : Env = Nodes.env (this.Ui 0.0f)

    /// The document as text: what is downloaded, copied and kept.
    member _.Document() : string = Persist.documentToJson model.Page model.Nodes

    /// The F# code of the design.
    member this.Code() : string = String.Join("\n", Export.generate this.Env.Size model)

    /// One message into the model, the change of the design kept as a step of the log, and the document kept when it changed.
    member this.Step(msg: Msg) =
        let before = model
        let after, _ = Model.update this.Env before msg
        model <- after
        version <- version + 1
        (match msg with
         | Restored _ -> ()
         | _ ->
            if Model.changed before after then
                let key = Model.logKey before msg
                let next = Page.historyRoot (Model.snapshot after)
                if before.Selected <> docSelected then doc.Edit("select", fun tx -> Info.updateIn doc root (Page.historyRoot (Model.snapshot before)) tx |> ignore) |> ignore
                docSelected <- after.Selected
                let write (tx: Tx) = Info.updateIn doc root next tx |> ignore
                (if key = "" then timeline.Do("step", write) else timeline.Extend(key, write)) |> ignore
            elif Model.endsStep before after msg then timeline.Seal())
        if model.CanUndo <> timeline.CanUndo || model.CanRedo <> timeline.CanRedo then model <- { model with CanUndo = timeline.CanUndo; CanRedo = timeline.CanRedo }
        if after.Nodes <> before.Nodes || after.Page <> before.Page then effects.Remember(this.Document())

    /// A step of the log taken back or done again: what the document held is given to the model, and is no step of the log.
    member private this.Travel(go: unit -> Applied option) =
        match go () with
        | Some _ ->
            (match Page.ofHistoryRoot (Info.read doc root) with
             | Some snapshot -> docSelected <- snapshot.Selected; this.Step(Restored snapshot)
             | None -> ())
        | None -> ()

    /// A document of this editor as text: it replaces the page and the elements (one step to undo), or says why it did not.
    member this.Load(text: string, otherwise: string) =
        match Persist.documentOfJson text with
        | Some (page, nodes) -> this.Step(LoadDocument(page, nodes)); this.Step(Notify "Document opened")
        | None -> this.Step(Notify otherwise)

    /// A message with its effects: what the model only asks for is done here.
    member this.Apply(msg: Msg) =
        match msg with
        | SaveFile ->
            effects.Download "widget-editor.json" (this.Document())
            this.Step(Notify "Document downloaded as widget-editor.json")
        | CopyJson ->
            effects.Copy(this.Document())
            this.Step(Notify "Document copied as JSON")
        | CopyCode ->
            effects.Copy(this.Code())
            this.Step(Notify "F# code copied")
        | OpenFile -> effects.Pick(fun t -> this.Load(t, "The file holds no document of this editor"))
        | PasteDocument -> effects.Read(fun t -> this.Load(t, "The clipboard holds no document: copy one with “Copy document as JSON”"))
        | Copy | Cut ->
            this.Step msg
            effects.Copy(Persist.clipboardJson model.Clipboard)
        | Paste ->
            // what another tab copied is on the system clipboard; otherwise what was copied here
            effects.Read(fun t ->
                match Persist.nodesOfJson t with
                | Some nodes when not nodes.IsEmpty -> this.Step(PasteNodes nodes)
                | _ -> this.Step Paste)
        | Undo | Key "Undo" -> this.Travel timeline.Undo
        | Redo | Key "Redo" -> this.Travel timeline.Redo
        | _ -> this.Step msg

    /// What a key, a typed text or a chord stands for: a command when the person is not typing, the text or the key otherwise.
    member this.Dispatch(msg: Msg) =
        let m = model
        match msg with
        | Chord c ->
            (match Commands.resolve EditorCommands.all m c with
             | Some command -> this.Apply command
             | None -> ())
        | Key "Enter" when m.Palette.IsSome ->
            this.Apply ClosePalette
            (match Palette.key false EditorCommands.all m "Enter" m.Palette.Value with
             | PaletteOutcome.Do command -> this.Apply command
             | _ -> ())
        | Key k when not (Model.typing m) ->
            (match Commands.resolve EditorCommands.all m k with
             | Some command -> this.Apply command
             | None -> this.Apply msg)
        | Typed t when not (Model.typing m) ->
            (match Commands.resolve EditorCommands.all m t with
             | Some command -> this.Apply command
             | None -> ())
        | _ -> this.Apply msg

    /// The scene of the current model for a window of `size`; `time` (milliseconds) drives the caret and the life of a toast.
    member this.Build(time: float32, size: Vec2) : Scene =
        // the surface is the window without the panels: the model fits the page to it the first time it is known
        let canvas = Layout.canvas size model
        let surface = Vec2.create canvas.W canvas.H
        if model.Surface <> surface then this.Step(Resized surface)
        (match model.Toast with
         | Some t ->
            (match toastSeen with
             | Some (seen, at) when seen = t -> if time - at > 2600.0f then this.Step ClearToast
             | _ -> toastSeen <- Some (t, time))
         | None -> toastSeen <- None)
        View.view (this.Ui time) size model
