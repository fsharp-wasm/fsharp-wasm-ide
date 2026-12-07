namespace FSharp.Wasm.Ide.WidgetEditor

open FSharp.Math
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Graphics.SceneDsl
open FSharp.Graphics.Widgets

/// The window: the panels of `Panels` around the design surface of `Surface`, and over them what opens on top (the context menu, the command palette, the list of keys, the toast).
module View =

    /// Whole-window view.  `ui` carries the editor's theme, the text engine, the state of the controls and the dispatch.
    let view (ui: Ui<Msg>) (win: Vec2) (m: Model) : Scene =
        let ui = { ui with State = m.Ui }
        let th = ui.Theme
        let env = Nodes.env ui
        let region = Layout.region win m
        let canvas = Layout.canvas win m
        let title, titleButtons = Panels.titleBar ui m win
        let tools, toolButtons = Panels.toolbar ui m win
        let inspector, inspectorButtons = Panels.inspector ui m win
        let status, statusButtons = Panels.statusBar ui m win
        let code, codeButtons = if m.ShowCode then Panels.codePanel ui m win else Empty, []
        // a command button says what it does when the pointer rests on it, unless something is open over the window
        let covered = m.Menu.IsSome || m.Palette.IsSome || m.Help
        let tooltip = if covered then Empty else Chrome.tooltipFor ui win (titleButtons @ toolButtons @ inspectorButtons @ statusButtons @ codeButtons)
        // The regions, in the order the keyboard walks them: the toolbar, the elements, the surface, the inspector.
        let regionOf (id: string) (role: Role) (name: string) (order: int) (content: Scene) : Scene =
            Semantic({ Semantics.create id role name with Order = order }, content)
        let menu =
            match m.Menu with
            | Some menu -> Chrome.contextMenu ui m win (Vec2.create (canvas.X + menu.At.X) (canvas.Y + menu.At.Y)) menu.Entries
            | None -> Empty
        let page =
            Group [ rectangle { bounds 0.0f 0.0f win.X win.Y; fill th.Background }
                    regionOf "surface" Role.Region "Design surface" 2
                        (Group [ shift canvas.X canvas.Y (Surface.view ui env m (Vec2.create canvas.W canvas.H))
                                 shift region.X region.Y (Surface.rulers ui m region canvas) ])
                    regionOf "elements" Role.Region "Elements and layers" 1 (Panels.leftPanel ui m win)
                    regionOf "inspector" Role.Region "Inspector" 3 inspector
                    code
                    regionOf "toolbar" Role.Toolbar "Editor actions" 0 (Group [ tools; title ])
                    status
                    Panels.dragFeedback ui env m canvas
                    tooltip
                    menu
                    Chrome.commandPalette ui m win
                    (if m.Help then Chrome.help ui win else Empty)
                    (match m.Toast with Some t -> Chrome.toast ui win t | None -> Empty) ]
        Ui.rootText ui (fun k -> ui.Send(Key k)) (fun t -> ui.Send(Typed t)) page
