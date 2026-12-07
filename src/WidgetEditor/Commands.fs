namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Icons
open FSharp.Graphics.Interact

/// Everything the editor can do, once.  The toolbar, the context menu, the command palette, the help and the keyboard are all read from this list, so that an action is as reachable
/// with the mouse as with the keys, shows the key that does it wherever it is offered, and a new one is one entry here.
type EditorCommand =
    { Id: string
      Title: string
      /// What the palette and the help sort it under.
      Group: string
      /// The ways to press it, the first one is shown: "Ctrl+C", "Delete", a typed "g".
      Keys: string list
      Icon: Icon
      /// The message for the model that does it (it may depend on the selection).
      Run: Model -> Msg
      /// Whether it can be done now (a copy needs something selected).
      Enabled: Model -> bool
      /// Whether it is switched on, for the ones that are switches (the grid, the rulers).
      Active: Model -> bool }

module Commands =
    let private always (_: Model) = true
    let private never (_: Model) = false
    let private some (m: Model) = not m.Selected.IsEmpty
    let private several (m: Model) = m.Selected.Length > 1
    let private three (m: Model) = m.Selected.Length > 2
    let private grouped (m: Model) = Model.selectedNodes m |> List.exists (fun n -> n.Group <> 0)

    let private make (id: string) (group: string) (title: string) (keys: string list) (icon: Icon) (run: Model -> Msg) : EditorCommand =
        { Id = id; Title = title; Group = group; Keys = keys; Icon = icon; Run = run; Enabled = always; Active = never }

    let private (|>>) (c: EditorCommand) (enabled: Model -> bool) : EditorCommand = { c with Enabled = enabled }
    let private on (isOn: Model -> bool) (c: EditorCommand) : EditorCommand = { c with Active = isOn }
    let private msg (m: Msg) : Model -> Msg = fun _ -> m

    /// The icon of an element kind: what the palette, the layers and the commands that add one show.
    let kindIcon (k: Kind) : Icon =
        match k with
        | KButton -> Lucide.mousePointerClick
        | KLabel -> Lucide.text
        | KHeading -> Lucide.heading
        | KToggle -> Lucide.toggleLeft
        | KCheck -> Lucide.squareCheck
        | KSlider -> Lucide.slidersHorizontal
        | KText -> Lucide.textCursorInput
        | KProgress -> Lucide.loader
        | KCard -> Lucide.rectangleHorizontal
        | KDivider -> Lucide.separatorHorizontal
        | KBox -> Lucide.square
        | KIcon -> Lucide.shapes

    let private align (id: string) (title: string) (icon: Icon) (a: Alignment) : EditorCommand =
        make id "Arrange" title [] icon (msg (AlignSel a)) |>> some

    let private pageCommands : EditorCommand list =
        Pages.presets
        |> List.map (fun (name, size) ->
            make ("page-" + name.ToLowerInvariant()) "Page" (sprintf "Page size: %s (%d × %d)" name (int size.X) (int size.Y)) []
                 (if size.X > size.Y then Lucide.monitor else Lucide.smartphone) (msg (SetPage size)))

    let private templateCommands : EditorCommand list =
        Model.templates
        |> List.map (fun (id, title, _, _) -> make ("template-" + id) "File" ("New from template: " + title) [] Lucide.layoutTemplate (msg (Template id)))

    let private addCommands : EditorCommand list =
        Kind.all |> List.map (fun k -> make ("add-" + (Kind.name k).ToLowerInvariant()) "Add" ("Add " + Kind.name k) [] (kindIcon k) (msg (Add k)))

    let all : EditorCommand list =
        [ // File
          make "save" "File" "Download document (.json)" [ "Ctrl+S" ] Lucide.download (msg SaveFile)
          make "open" "File" "Open a document (.json)" [ "Ctrl+O" ] Lucide.folderOpen (msg OpenFile)
          make "paste-document" "File" "Paste a document from the clipboard" [] Lucide.clipboardPaste (msg PasteDocument)
          make "copy-json" "File" "Copy document as JSON" [] Lucide.fileJson (msg CopyJson)
          make "copy-code" "File" "Copy the F# code" [] Lucide.code (msg CopyCode)
          make "export" "File" "Show the F# code" [ "e" ] Lucide.code (msg ToggleCode) |> on (fun m -> m.ShowCode)
          yield! templateCommands
          // Edit
          make "undo" "Edit" "Undo" [ "Ctrl+Z" ] Lucide.undo2 (msg Undo) |>> Model.canUndo
          make "redo" "Edit" "Redo" [ "Ctrl+Y"; "Ctrl+Shift+Z" ] Lucide.redo2 (msg Redo) |>> Model.canRedo
          make "cut" "Edit" "Cut" [ "Ctrl+X" ] Lucide.scissors (msg Cut) |>> some
          make "copy" "Edit" "Copy" [ "Ctrl+C" ] Lucide.copy (msg Copy) |>> some
          make "paste" "Edit" "Paste" [ "Ctrl+V" ] Lucide.clipboardPaste (msg Paste)
          make "duplicate" "Edit" "Duplicate" [ "Ctrl+D" ] Lucide.copyPlus (msg Duplicate) |>> some
          make "delete" "Edit" "Delete" [ "Delete"; "Backspace" ] Lucide.trash2 (msg Delete) |>> some
          make "select-all" "Edit" "Select all" [ "Ctrl+A" ] Lucide.mousePointer2 (msg SelectAll)
          make "deselect" "Edit" "Deselect" [ "Ctrl+Shift+A" ] Lucide.x (msg Deselect) |>> some
          make "rename" "Edit" "Edit the text of the element" [ "F2"; "Enter" ] Lucide.pencil (fun m -> match m.Selected with [ id ] -> BeginInline id | _ -> Deselect)
             |>> (fun m -> match Model.selectedNodes m with [ n ] -> Kind.hasText n.Kind | _ -> false)
          make "group" "Edit" "Group" [ "Ctrl+G" ] Lucide.layers (msg GroupSel) |>> several
          make "ungroup" "Edit" "Ungroup" [ "Ctrl+Shift+G" ] Lucide.squareDashed (msg UngroupSel) |>> grouped
          make "lock" "Edit" "Lock or unlock" [ "l" ] Lucide.lock (msg LockSel) |>> some
          make "hide" "Edit" "Hide" [ "h" ] Lucide.eyeOff (msg HideSel) |>> some
          make "show-all" "Edit" "Show all hidden elements" [] Lucide.eye (msg ShowAll)
          make "unlock-all" "Edit" "Unlock all elements" [] Lucide.lockOpen (msg UnlockAll)
          // Arrange
          make "to-front" "Arrange" "Bring to front" [ "Home" ] Lucide.bringToFront (msg ToFront) |>> some
          make "to-back" "Arrange" "Send to back" [ "End" ] Lucide.sendToBack (msg ToBack) |>> some
          make "forward" "Arrange" "Bring forward" [ "PageUp" ] Lucide.arrowUp (msg Forward) |>> some
          make "backward" "Arrange" "Send backward" [ "PageDown" ] Lucide.arrowDown (msg Backward) |>> some
          align "align-left" "Align left" Lucide.alignStartVertical AlignLeft
          align "align-centre" "Align horizontal centres" Lucide.alignCenterVertical AlignCentre
          align "align-right" "Align right" Lucide.alignEndVertical AlignRight
          align "align-top" "Align top" Lucide.alignStartHorizontal AlignTop
          align "align-middle" "Align vertical middles" Lucide.alignCenterHorizontal AlignMiddle
          align "align-bottom" "Align bottom" Lucide.alignEndHorizontal AlignBottom
          make "distribute-h" "Arrange" "Distribute horizontally" [] Lucide.alignHorizontalDistributeCenter (msg (DistributeSel true)) |>> three
          make "distribute-v" "Arrange" "Distribute vertically" [] Lucide.alignVerticalDistributeCenter (msg (DistributeSel false)) |>> three
          // View
          make "zoom-in" "View" "Zoom in" [ "Ctrl+Plus"; "+"; "=" ] Lucide.zoomIn (msg ZoomIn)
          make "zoom-out" "View" "Zoom out" [ "Ctrl+Minus"; "-" ] Lucide.zoomOut (msg ZoomOut)
          make "zoom-fit" "View" "Zoom to fit the page" [ "Ctrl+0"; "0" ] Lucide.scan (msg ZoomFit)
          make "zoom-100" "View" "Zoom to 100 %" [ "Ctrl+1"; "1" ] Lucide.maximize (msg Zoom100)
          make "zoom-sel" "View" "Zoom to the selection" [ "Ctrl+2"; "2" ] Lucide.crosshair (msg ZoomSelection) |>> some
          make "toggle-grid" "View" "Show the grid" [ "g" ] Lucide.grid3x3 (msg ToggleGrid) |> on (fun m -> m.ShowGrid)
          make "toggle-rulers" "View" "Show the rulers" [ "r" ] Lucide.ruler (msg ToggleRulers) |> on (fun m -> m.ShowRulers)
          make "toggle-snap" "View" "Snap to the grid and to other elements" [ "s" ] Lucide.magnet (msg ToggleSnap) |> on (fun m -> m.SnapOn)
          make "toggle-theme" "View" "Design in the light or the dark theme" [ "t" ] Lucide.moon (msg ToggleTheme) |> on (fun m -> m.DarkDesign)
          make "toggle-play" "View" "Preview: use the elements" [ "p" ] Lucide.play (msg TogglePlay) |> on (fun m -> m.Play)
          yield! pageCommands
          // Add
          yield! addCommands
          // Help
          make "palette" "Help" "Command palette" [ "Ctrl+K" ] Lucide.command (msg OpenPalette)
          make "help" "Help" "Keyboard and mouse help" [ "?"; "F1" ] Lucide.keyboard (msg OpenHelp) ]

    let find (id: string) : EditorCommand option = all |> List.tryFind (fun c -> c.Id = id)

    /// A key as it is shown: a letter in capitals (the key is `l`, the cap says L), a chord or a named key as it is.
    let showKey (key: string) : string = if key.Length = 1 then key.ToUpperInvariant() else key

    /// The key to show for a command: the first of its ways.
    let shortcut (c: EditorCommand) : string =
        match c.Keys with
        | k :: _ -> showKey k
        | [] -> ""

    /// The message that a key or a chord stands for, when its command can be done now.  `Hide` takes the selected elements one by one.
    let resolve (m: Model) (key: string) : Msg option =
        all
        |> List.tryFind (fun c -> List.contains key c.Keys)
        |> Option.bind (fun c -> if c.Enabled m then Some (c.Run m) else None)

    /// The commands whose group, title or id contain every word of the query, the ones that can be done now first.
    let search (m: Model) (query: string) : EditorCommand list =
        let words = query.ToLowerInvariant().Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries) |> Array.toList
        let hay (c: EditorCommand) = (c.Group + " " + c.Title + " " + c.Id).ToLowerInvariant()
        let hits = all |> List.filter (fun c -> words |> List.forall (fun w -> (hay c).Contains w))
        (hits |> List.filter (fun c -> c.Enabled m)) @ (hits |> List.filter (fun c -> not (c.Enabled m)))

    /// The groups of the help, in order, with their commands that have a key.
    let help : (string * EditorCommand list) list =
        [ "File"; "Edit"; "Arrange"; "View"; "Help" ]
        |> List.map (fun g -> g, all |> List.filter (fun c -> c.Group = g && not c.Keys.IsEmpty))
