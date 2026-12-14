using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Space-haul atmosphere and freight marks for the mobile bridge.
/// Chrome fills stay on the graphical profile. The starfield is sky, not shell color.
/// </summary>
internal static class HaulChrome
{
  public static readonly IBrush SkyInk = new SolidColorBrush(Color.FromRgb(230, 251, 255));
  public static readonly IBrush SkyMuted = new SolidColorBrush(Color.FromArgb(210, 154, 214, 255));

  public static Control Starfield() => new StarfieldCanvas();

  public static Border Metric(string label, out TextBlock value)
  {
    value = new TextBlock
    {
      Text = "—",
      FontFamily = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.BodyFont,
      FontSize = 18,
      FontWeight = FontWeight.SemiBold,
      Foreground = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.TextBrush,
    };
    return new Border
    {
      Background = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.SurfaceBrush,
      BorderBrush = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.BorderBrush,
      BorderThickness = new Thickness(1),
      CornerRadius = new CornerRadius(12),
      Padding = new Thickness(10, 8),
      Child = new StackPanel
      {
        Spacing = 2,
        Children =
        {
          new TextBlock
          {
            Text = label,
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            Foreground = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.MutedBrush,
          },
          value,
        },
      },
    };
  }

  public static Border ReceiptFrame(TextBlock body)
  {
    body.FontSize = 16;
    body.TextWrapping = TextWrapping.Wrap;
    return new Border
    {
      Background = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.SurfaceBrush,
      BorderBrush = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.AccentBrush,
      BorderThickness = new Thickness(1),
      CornerRadius = new CornerRadius(12),
      Padding = new Thickness(12, 10),
      Child = body,
    };
  }

  public static void PaintReceipt(Border frame, bool ok)
  {
    frame.BorderBrush = ok
      ? Novolis.Avalonia.GraphicalProfile.GraphicalProfile.AccentBrush
      : Novolis.Avalonia.GraphicalProfile.GraphicalProfile.DangerBrush;
    frame.BorderThickness = new Thickness(ok ? 1 : 2);
  }

  public static Button BuildOffer(CaptainJobBoard.SpotCandidate job, bool selected)
  {
    var copy = RouteCardCopy(job);
    var loss = copy.CashChange < 0;
    var ink = loss
      ? Novolis.Avalonia.GraphicalProfile.GraphicalProfile.DangerBrush
      : Novolis.Avalonia.GraphicalProfile.GraphicalProfile.AccentBrush;
    var button = new Button
    {
      MinHeight = 96,
      HorizontalAlignment = HorizontalAlignment.Stretch,
      HorizontalContentAlignment = HorizontalAlignment.Stretch,
      Padding = new Thickness(0),
      Background = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.SurfaceBrush,
      BorderBrush = selected
        ? Novolis.Avalonia.GraphicalProfile.GraphicalProfile.AccentBrush
        : loss
          ? Novolis.Avalonia.GraphicalProfile.GraphicalProfile.DangerBrush
          : Novolis.Avalonia.GraphicalProfile.GraphicalProfile.BorderBrush,
      BorderThickness = new Thickness(selected ? 2 : 1),
      CornerRadius = new CornerRadius(14),
      Content = new Grid
      {
        ColumnDefinitions = new ColumnDefinitions("6,*"),
        Children =
        {
          new Border
          {
            Background = ink,
            CornerRadius = new CornerRadius(14, 0, 0, 14),
          },
          new StackPanel
          {
            Margin = new Thickness(12, 10, 12, 10),
            Spacing = 2,
            [Grid.ColumnProperty] = 1,
            Children =
            {
              new TextBlock
              {
                Text = copy.Title,
                FontSize = 17,
                FontWeight = FontWeight.SemiBold,
                Foreground = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.TextBrush,
                TextWrapping = TextWrapping.Wrap,
              },
              new TextBlock
              {
                Text = copy.ContractLine,
                FontSize = 14,
                Foreground = Novolis.Avalonia.GraphicalProfile.GraphicalProfile.MutedBrush,
                TextWrapping = TextWrapping.Wrap,
              },
              new TextBlock
              {
                Text = copy.CashLine,
                FontSize = 20,
                FontWeight = FontWeight.SemiBold,
                Foreground = ink,
                TextWrapping = TextWrapping.Wrap,
              },
            },
          },
        },
      },
    };
    AutomationProperties.SetName(button, copy.Accessible);
    return button;
  }

  /// <summary>
  /// Player card from the quote already on the job. Cash change is that quote.
  /// Cash on arrival is the cash on screen plus the same change — the card does not invent a second balance.
  /// </summary>
  internal static RouteCard RouteCardCopy(CaptainJobBoard.SpotCandidate job)
  {
    var contract = WholeCredits(job.ContractPay);
    var receive = WholeCredits(HaulQuote.Payday(job.ContractPay));
    var change = WholeCredits(job.QuotedNet);
    var signed = $"{change:+0;-0;0}";
    var days = job.Hours > 0 ? $"{HaulQuote.Days(job.Hours)} days" : "At this dock";
    var where = job.AtOrigin ? days : $"Fly to {job.OriginName} first · {days}";
    var poorer = change < 0 ? " · you come back poorer" : "";
    var title = $"{CargoName(job.SkuLabel)} → {job.DestName}";
    var contractLine = $"{where}. Contract value {contract}. You receive {receive}.";
    var cashLine = $"Cash change {signed}. Cash on arrival is the cash on screen plus {signed}{poorer}.";
    return new RouteCard(title, contractLine, cashLine, change, $"{title}. {contractLine} {cashLine}");
  }

  internal readonly record struct RouteCard(
    string Title,
    string ContractLine,
    string CashLine,
    int CashChange,
    string Accessible);

  private static string CargoName(string sku) =>
    sku.Equals("Raw", StringComparison.OrdinalIgnoreCase) ? "Ore"
    : sku.Equals("Capital", StringComparison.OrdinalIgnoreCase) ? "Parts"
    : sku;

  private static int WholeCredits(decimal amount) =>
    (int)Math.Round(amount, 0, MidpointRounding.AwayFromZero);

  public static IBrush RouteBrush(string name)
  {
    IBrush[] brushes =
    [
      Novolis.Avalonia.GraphicalProfile.GraphicalProfile.AccentBrush,
      Novolis.Avalonia.GraphicalProfile.GraphicalProfile.ActionBrush,
      Novolis.Avalonia.GraphicalProfile.GraphicalProfile.AccentFillBrush,
      Novolis.Avalonia.GraphicalProfile.GraphicalProfile.ActionSoftBrush,
    ];
    var hash = 17;
    foreach (var ch in name)
      hash = unchecked(hash * 31 + ch);
    return brushes[Math.Abs(hash) % brushes.Length];
  }

  private sealed class StarfieldCanvas : Control
  {
    private readonly (double X, double Y, double R, byte A)[] _stars;

    public StarfieldCanvas()
    {
      IsHitTestVisible = false;
      var rng = new Random(11);
      _stars = new (double, double, double, byte)[64];
      for (var i = 0; i < _stars.Length; i++)
        _stars[i] = (rng.NextDouble(), rng.NextDouble(), rng.NextDouble() * 1.5 + 0.35, (byte)rng.Next(90, 230));
    }

    public override void Render(DrawingContext context)
    {
      var bounds = new Rect(Bounds.Size);
      context.FillRectangle(new SolidColorBrush(Color.FromRgb(1, 8, 18)), bounds);
      Nebula(context, bounds, 0.15, 0.18, Color.FromArgb(70, 47, 223, 255), 0.42);
      Nebula(context, bounds, 0.82, 0.08, Color.FromArgb(54, 143, 55, 255), 0.36);
      Nebula(context, bounds, 0.48, 0.78, Color.FromArgb(40, 35, 124, 255), 0.5);
      var ink = Color.FromRgb(230, 251, 255);
      foreach (var star in _stars)
      {
        context.DrawEllipse(
          new SolidColorBrush(Color.FromArgb(star.A, ink.R, ink.G, ink.B)),
          null,
          new Point(star.X * bounds.Width, star.Y * bounds.Height),
          star.R,
          star.R);
      }
    }

    private static void Nebula(DrawingContext context, Rect bounds, double x, double y, Color color, double radius)
    {
      var brush = new RadialGradientBrush
      {
        GradientOrigin = new RelativePoint(x, y, RelativeUnit.Relative),
        Center = new RelativePoint(x, y, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(radius, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(radius * 1.15, RelativeUnit.Relative),
        GradientStops =
        {
          new GradientStop(color, 0),
          new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
        },
      };
      context.FillRectangle(brush, bounds);
    }
  }
}
