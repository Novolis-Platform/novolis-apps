namespace StellarCartography;

/// <summary>How the chart is projected. Perspective is a camera. Isometric keeps the equal-axis elevation.</summary>
internal enum UniverseViewKind
{
    Perspective,
    Isometric,
    GalacticPlane,
    LocalPlane,
    CorewardElevation,
    SpinwardElevation,
}
