namespace FSharp.Wasm.Ide.WidgetEditor

open System
open FSharp.Math
open FSharp.Graphics.Widgets

/// Turns the design into F# source that uses the Widgets library directly.
module Export =

    let private esc (s: string) = s.Replace("\\", "\\\\").Replace("\"", "\\\"")
    let private f (v: float32) = sprintf "%.1ff" v

    let private variant = function
        | Button.Primary -> "Button.Primary" | Button.Secondary -> "Button.Secondary"
        | Button.Danger -> "Button.Danger" | Button.Ghost -> "Button.Ghost"

    /// `ValueSome 24.0f` for an element that has the size of its letters set, `ValueNone` for the one that takes the theme's.
    let private size (n: Node) : string = if Kind.hasFontSize n.Kind && n.FontSize > 0.0f then sprintf "(ValueSome %s)" (f n.FontSize) else "ValueNone"

    /// The theme field a tone stands for.
    let private tone (i: int) : string =
        match i with
        | 0 -> "Surface" | 1 -> "SurfaceRaised" | 2 -> "Accent" | 3 -> "Success" | 4 -> "Danger" | 5 -> "TextMuted" | _ -> "Text"

    /// The name of a Lucide icon as the library writes it: `mouse-pointer-click` is `mousePointerClick`.
    let iconName (name: string) : string =
        name.Split('-')
        |> Array.mapi (fun i part -> if i = 0 || part = "" then part else part.Substring(0, 1).ToUpperInvariant() + part.Substring 1)
        |> String.concat ""

    let private expr (n: Node) : string =
        let id = sprintf "\"n%d\"" n.Id
        match n.Kind with
        | KButton ->
            let width = if n.W > 0.0f then sprintf "; Width = ValueSome %s" (f n.W) else ""
            sprintf "Button.view ui %s { Button.make \"%s\" ignore with Variant = %s%s }" id (esc n.Text) (variant n.Variant) width
        | KLabel -> sprintf "Label.viewSized ui Label.Body %s \"%s\"" (size n) (esc n.Text)
        | KHeading -> sprintf "Label.viewSized ui Label.Heading %s \"%s\"" (size n) (esc n.Text)
        | KToggle -> sprintf "Toggle.view ui %s \"%s\" %b ignore" id (esc n.Text) n.On
        | KCheck -> sprintf "CheckBox.view ui %s \"%s\" %b ignore" id (esc n.Text) n.On
        | KSlider -> sprintf "Slider.view ui %s { Min = 0.0f; Max = 1.0f; Value = %s; Width = %s; OnChange = ignore }" id (f n.Value) (f n.W)
        | KText -> sprintf "TextField.view ui %s { Value = \"%s\"; Placeholder = \"Type here\"; Width = %s }" id (esc n.Text) (f n.W)
        | KProgress -> sprintf "ProgressBar.view ui %s %s" (f n.W) (f n.Value)
        | KCard -> sprintf "Panel.view ui Panel.card (Label.viewSized ui Label.Heading %s \"%s\")" (size n) (esc n.Text)
        | KDivider -> sprintf "Divider.horizontal ui %s" (f n.W)
        | KBox ->
            sprintf "rectangle { bounds 0.0f 0.0f %s %s; radius %s; fill ui.Theme.%s; stroke ui.Theme.Border 1.0f }" (f n.W) (f n.H) (f n.Radius) (tone n.Tone)
        | KIcon -> sprintf "IconScene.view %s ui.Theme.%s Lucide.%s" (f n.W) (tone n.Tone) (iconName n.Text)

    /// `size` is the width and height of an element as it is built: what a turned element turns about the middle of.  What is hidden is not exported.
    let generate (size: Node -> Vec2) (m: Model) : string list =
        [ yield "open FSharp.Math"
          yield "open FSharp.Wasm.Icons"
          yield "open FSharp.Graphics.Scene"
          yield "open FSharp.Graphics.SceneDsl"
          yield "open FSharp.Graphics.Icons"
          yield "open FSharp.Graphics.Widgets"
          yield ""
          yield sprintf "/// The page is %d x %d." (int m.Page.X) (int m.Page.Y)
          yield "let view (ui: Ui<'Msg>) : Scene ="
          yield "    Group ["
          for n in m.Nodes |> List.filter (fun n -> not n.Hidden) do
              let s = size n
              let turned = if n.Rotation = 0.0f then "" else sprintf " |> Scene.rotate %s (Vec2.create %s %s)" (f n.Rotation) (f (s.X * 0.5f)) (f (s.Y * 0.5f))
              let faded = if n.Opacity >= 1.0f then "" else sprintf " |> Scene.opacity %s" (f n.Opacity)
              yield sprintf "        (%s)%s%s |> shift %d %d" (expr n) turned faded (int n.X) (int n.Y)
          yield "    ]" ]
