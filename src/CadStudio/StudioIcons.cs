using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;

namespace CadStudio;

internal static class StudioIcons
{
    public static Control Create(string name)
    {
        return new Viewbox
        {
            Width = 16,
            Height = 16,
            IsHitTestVisible = false,
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(Data(name)),
                Stroke = GraphicalProfile.TextBrush,
                StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent,
                Stretch = Stretch.Uniform,
                Width = 24,
                Height = 24,
                IsHitTestVisible = false,
            },
        };
    }

    public static void Tint(Control? content, IBrush brush)
    {
        if (content is Viewbox { Child: Avalonia.Controls.Shapes.Path path })
            path.Stroke = brush;
    }

    private static string Data(string name) => name switch
    {
        "select" => "M5,3 L5,19 L9,15 L12,22 L15,21 L12,14 L18,14 Z",
        "move" => "M12,3 V21 M3,12 H21 M12,3 L9,6 M12,3 L15,6 M12,21 L9,18 M12,21 L15,18 M3,12 L6,9 M3,12 L6,15 M21,12 L18,9 M21,12 L18,15",
        "line" => "M5,19 L19,5",
        "circle" => "M12,4 A8,8 0 1 1 11.9,4",
        "rect" => "M5,6 H19 V18 H5 Z",
        "wall" => "M4,18 V8 L12,4 L20,8 V18",
        "dimension" => "M4,12 H20 M4,8 V16 M20,8 V16",
        "box" => "M4,8 L12,4 L20,8 L20,16 L12,20 L4,16 Z M4,8 L12,12 L20,8 M12,12 V20",
        "cylinder" => "M7,6 A5,2.5 0 1 1 17,6 A5,2.5 0 1 1 7,6 M7,6 V18 A5,2.5 0 0 0 17,18 V6",
        "sphere" => "M12,4 A8,8 0 1 1 11.9,4 M4,12 H20 M12,4 C8,8 8,16 12,20 M12,4 C16,8 16,16 12,20",
        "cone" => "M12,4 L20,18 A8,3 0 1 1 4,18 Z",
        "tube" => "M7,6 A5,2.5 0 1 1 17,6 A5,2.5 0 1 1 7,6 M9,6 A3,1.4 0 1 1 15,6 A3,1.4 0 1 1 9,6 M7,6 V18 A5,2.5 0 0 0 17,18 V6",
        "wedge" => "M4,18 L20,18 L20,8 L4,18 Z M4,18 L4,10 L20,8",
        "arc" => "M5,16 A8,8 0 0 1 19,8",
        "polyline" => "M4,16 L9,8 L14,14 L20,6",
        "spline" => "M4,16 C8,4 16,20 20,8",
        "copy" => "M8,8 H18 V20 H8 Z M6,16 H4 V4 H14 V6",
        "rotate" => "M12,5 A7,7 0 1 1 6,9 M12,5 L12,9 M12,5 L16,6",
        "scale" => "M5,19 L19,5 M14,5 H19 V10 M5,14 V19 H10",
        "offset" => "M6,6 H18 V18 H6 Z M9,9 H15 V15 H9 Z",
        "extrude" => "M7,16 H17 V20 H7 Z M12,15 V5 M8,9 L12,5 L16,9",
        "sketch" => "M5,19 L8,18 L19,7 L17,5 L6,16 Z M15,7 L17,9",
        "cut" => "M5,6 H19 V18 H5 Z M8,12 H16",
        "hole" => "M5,6 H19 V18 H5 Z M12,9 A3,3 0 1 1 11.9,9",
        "fillet" => "M6,18 V10 A8,8 0 0 1 14,6 H18",
        "sweep" => "M5,16 C9,16 9,8 13,8 H19 M16,5 L19,8 L16,11",
        "loft" => "M7,18 H17 L15,6 H9 Z M8,12 H16",
        "shell" => "M5,6 H19 V18 H5 Z M8,9 H16 V15 H8 Z",
        "measure" => "M4,16 L16,4 L20,8 L8,20 Z M8,12 L10,14 M11,9 L13,11",
        "more" => "M6,12 H6.1 M12,12 H12.1 M18,12 H18.1",
        "boolean" => "M5,7 H13 V17 H5 Z M11,7 H19 V17 H11 Z",
        "mirror" => "M12,4 V20 M6,8 L10,12 L6,16 M18,8 L14,12 L18,16",
        "array" => "M4,8 H9 V13 H4 Z M10,8 H15 V13 H10 Z M16,8 H21 V13 H16 Z",
        "wire" => "M4,8 L12,4 L20,8 L20,16 L12,20 L4,16 Z M4,8 L12,12 L20,8 M12,12 V20",
        "hidden" => "M4,8 L12,4 L20,8 L20,16 L12,20 L4,16 Z M12,12 V20",
        "shade" => "M4,8 L12,4 L20,8 L12,12 Z M4,8 V16 L12,20 V12 M20,8 V16 L12,20",
        "simple" => "M4,8 L12,4 L20,8 L12,12 Z M4,8 V16 L12,20 V12 M20,8 V16 L12,20 M4,8 L12,12 L20,8",
        "edges" => "M4,8 L12,4 L20,8 L12,12 Z M4,8 V16 L12,20 V12 M20,8 V16 L12,20 M4,8 L12,12 L20,8 M12,12 V20",
        "walk" => "M12,4 A2,2 0 1 1 11.9,4 M10,9 H14 L16,14 M10,9 L8,20 M14,9 L16,20 M9,13 H15",
        "top" => "M5,8 H19 V16 H5 Z M8,8 V16 M16,8 V16",
        "front" => "M6,5 H18 V19 H6 Z M6,12 H18",
        "right" => "M8,5 H16 V19 H8 Z M16,5 L20,8 V16 L16,19",
        "iso" => "M4,9 L12,5 L20,9 L12,13 Z M4,9 V15 L12,19 V13 M20,9 V15 L12,19",
        "quad" => "M4,4 H11 V11 H4 Z M13,4 H20 V11 H13 Z M4,13 H11 V20 H4 Z M13,13 H20 V20 H13 Z",
        "plan" => "M4,6 H20 V18 H4 Z M4,12 H20 M12,6 V18",
        "draft3d" => "M4,8 L12,4 L20,8 L20,16 L12,20 L4,16 Z M4,8 L12,12 L20,8 M12,12 V20",
        "model" => "M5,7 L12,4 L19,7 L19,17 L12,20 L5,17 Z M8,9 L12,11 L16,9 M8,14 L12,16 L16,14",
        "stage" => "M12,4 V8 M7,7 L9,10 M17,7 L15,10 M6,14 H18 L16,20 H8 Z",
        "undo" => "M8,8 H15 A5,5 0 1 1 15,18 H10 M8,8 L11,5 M8,8 L11,11",
        "redo" => "M16,8 H9 A5,5 0 1 0 9,18 H14 M16,8 L13,5 M16,8 L13,11",
        "fit" => "M5,9 V5 H9 M15,5 H19 V9 M19,15 V19 H15 M9,19 H5 V15",
        "frame" => "M8,8 H16 V16 H8 Z M5,9 V5 H9 M15,5 H19 V9 M19,15 V19 H15 M9,19 H5 V15",
        "isolate" => "M5,5 H10 M14,5 H19 M19,5 V10 M19,14 V19 M19,19 H14 M10,19 H5 M5,19 V14 M5,10 V5 M9,9 H15 V15 H9 Z",
        "space" => "M4,18 V8 L12,4 L20,8 V18 H4 Z M4,8 H20",
        "support" => "M7,8 H17 V12 H7 Z M5,16 H19 V19 H5 Z M12,12 V16",
        "commit" => "M5,12 L10,17 L19,7",
        "leave" => "M10,5 H6 V19 H10 M12,12 H20 M16,8 L20,12 L16,16",
        _ => "M6,6 H18 V18 H6 Z",
    };
}
