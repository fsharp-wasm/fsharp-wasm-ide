namespace FSharp.Wasm.Ide.WidgetEditor

open FSharp.Math
open FSharp.Wasm.Icons
open FSharp.Graphics.Core
open FSharp.Graphics.Scene
open FSharp.Graphics.SceneDsl
open FSharp.Graphics.Icons
open FSharp.Gui
open FSharp.Wasm.Graph
open FSharp.Wasm.Info

/// How an element looks: the widget of the toolkit it stands for, built the way the exported code builds it.
module Nodes =

    /// The colour of a tone (a box's fill, an icon's ink) in a theme.
    let tone (th: Theme) (i: int) : Color =
        match i with
        | 0 -> th.Surface
        | 1 -> th.SurfaceRaised
        | 2 -> th.Accent
        | 3 -> th.Success
        | 4 -> th.Danger
        | 5 -> th.TextMuted
        | _ -> th.Text

    let private sized (n: Node) : float32 voption = if Kind.hasFontSize n.Kind && n.FontSize > 0.0f then ValueSome n.FontSize else ValueNone

    /// The element as it is built, before it is turned and faded.
    let baseOf (ui: Ui<Msg>) (n: Node) : Scene =
        let id = sprintf "n%d" n.Id
        let th = ui.Theme
        match n.Kind with
        | KButton ->
            Button.view ui id
                { Button.make n.Text ignore with
                    Variant = n.Variant
                    Width = (if n.W > 0.0f then ValueSome n.W else ValueNone) }
        | KLabel -> Label.viewSized ui Label.Body (sized n) n.Text
        | KHeading -> Label.viewSized ui Label.Heading (sized n) n.Text
        | KToggle -> Toggle.view ui id n.Text n.On (fun v -> ui.Send(SetOn(n.Id, v)))
        | KCheck -> CheckBox.view ui id n.Text n.On (fun v -> ui.Send(SetOn(n.Id, v)))
        | KSlider ->
            Slider.view ui id
                { Min = 0.0f; Max = 1.0f; Value = n.Value; Width = n.W
                  OnChange = fun v -> ui.Send(SetValue(n.Id, v)) }
        | KText -> TextField.view ui id { Value = n.Text; Placeholder = "Type here"; Width = n.W }
        | KProgress -> ProgressBar.view ui n.W n.Value
        | KCard -> Panel.view ui Panel.card (Label.viewSized ui Label.Heading (sized n) n.Text)
        | KDivider -> Divider.horizontal ui n.W
        | KBox ->
            rectangle { bounds 0.0f 0.0f n.W n.H; radius n.Radius; fill (tone th n.Tone); stroke th.Border 1.0f }
        | KIcon ->
            let icon = match Lucide.tryFind n.Text with Some i -> i | None -> Lucide.circleHelp
            IconScene.view n.W (tone th n.Tone) icon

    /// The element as data: an `Info.Element` of the kinds that `FSharp.Gui.Screen` draws (docs/widget-graph.md of the GUI).  What the surface does with an element (`X`, `Y`, `Locked`, `Hidden`, `Group`) is the editor's and goes along,
    /// so that nothing is lost on the way to a document; what the toolkit draws is the rest.  The id is the node's place in its document, not a property.
    let toElement (n: Node) : Element =
        let kind =
            match n.Kind with
            | KButton -> "ui.button" | KLabel -> "ui.label" | KHeading -> "ui.heading" | KToggle -> "ui.toggle" | KCheck -> "ui.check" | KSlider -> "ui.slider"
            | KText -> "ui.text" | KProgress -> "ui.progress" | KCard -> "ui.card" | KDivider -> "ui.divider" | KBox -> "ui.box" | KIcon -> "ui.icon"
        let num (v: float32) = Num(float v)
        Element.leaf kind
            [ "text", Atom.Text n.Text; "variant", Atom.Text (Model.variantName n.Variant); "on", Bool n.On; "value", num n.Value
              "x", num n.X; "y", num n.Y; "w", num n.W; "h", num n.H; "fontSize", num n.FontSize; "rotation", num n.Rotation; "opacity", num n.Opacity
              "tone", Num(float n.Tone); "radius", num n.Radius; "locked", Bool n.Locked; "hidden", Bool n.Hidden; "group", Num(float n.Group) ]

    /// How big the element is: what it shows, or the width and height it was given.  Never smaller than a pointer can pick.
    let size (ui: Ui<Msg>) (n: Node) : Vec2 =
        match n.Kind with
        | KBox -> Vec2.create (max 8.0f n.W) (max 8.0f n.H)
        | KIcon -> Vec2.create (max 8.0f n.W) (max 8.0f n.W)
        | _ ->
            let b = Ui.measure ui (baseOf ui n)
            Vec2.create (max b.W 24.0f) (max b.H 18.0f)

    /// The element as it is drawn: turned about its middle, and faded.
    let widget (ui: Ui<Msg>) (n: Node) : Scene =
        let w = baseOf ui n
        let s = size ui n
        let turned = if n.Rotation = 0.0f then w else Scene.rotate n.Rotation (Vec2.create (s.X * 0.5f) (s.Y * 0.5f)) w
        if n.Opacity >= 1.0f then turned else Scene.opacity n.Opacity turned

    /// What the model asks of the host about the size of an element.  The sizes do not depend on the colours, so the dark theme measures for both.
    let env (ui: Ui<Msg>) : Env = { Size = size { ui with Theme = Theme.dark } }

    /// The name of an element as the layers and the screen reader say it.
    let label (n: Node) : string =
        let what = if n.Kind = KIcon then "Icon · " + n.Text elif Kind.hasText n.Kind && n.Text <> "" then Kind.name n.Kind + " · " + n.Text else Kind.name n.Kind
        what
