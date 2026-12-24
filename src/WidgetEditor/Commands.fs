namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Wasm.Icons
open FSharp.Graphics.Icons
open FSharp.Graphics.Interact
open FSharp.Gui

/// Everything the editor can do, once: `Command` of the gui library over the model and the messages of this editor.  The toolbar, the context menu, the command palette, the help and the keyboard
/// are all read from the list (`EditorCommands.all`), so that an action is as reachable with the mouse as with the keys, shows the key that does it wherever it is offered, and a new one is one entry.
type EditorCommand = Command<Model, Msg>

module EditorCommands =
    let private some (m: Model) = not m.Selected.IsEmpty
    let private several (m: Model) = m.Selected.Length > 1
    let private three (m: Model) = m.Selected.Length > 2
    let private grouped (m: Model) = Model.selectedNodes m |> List.exists (fun n -> n.Group <> 0)

    let private make (id: string) (group: string) (title: string) (keys: string list) (icon: Icon) (run: Model -> Msg) : EditorCommand =
        Commands.make id group title keys run |> Commands.withIcon (fun size ink -> IconScene.view size ink icon)

    let private (|>>) (c: EditorCommand) (enabled: Model -> bool) : EditorCommand = Commands.whenEnabled enabled c
    let private on (isOn: Model -> bool) (c: EditorCommand) : EditorCommand = Commands.whenActive isOn c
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
