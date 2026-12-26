using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.Cad.Ui;
using Novolis.Cad.Primitives;
using System.Numerics;

namespace CadStudio.Unit;

public sealed class ToolControllerTests
{
    [Test]
    public async Task Continuous_Line_Chains_Endpoints()
    {
        var (settings, session, bus, dispatcher) = DraftTestHarness.Create();
        settings.Settings.ContinuousLine = true;
        var tools = new CadToolController(dispatcher, settings);
        tools.ContinuousLine = true;
        dispatcher.EnterTool(CadToolKind.Line);

        tools.OnClick(new Vector3(0, 0, 0), 40);
        tools.OnClick(new Vector3(1, 0, 0), 40);
        tools.OnClick(new Vector3(2, 0, 1), 40);

        var lines = session.Document.Entities.Where(e => e.Kind == "line" && (e.Name?.StartsWith("Line") ?? false)).ToList();
        await Assert.That(session.Document.Entities.Count(e => e.Kind == "line")).IsGreaterThanOrEqualTo(3);
        await Assert.That(dispatcher.ActiveTool).IsEqualTo(CadToolKind.Line);
        _ = bus;
        _ = lines;
    }

    [Test]
    public async Task Spline_Close_Near_Start_Commits_Closed()
    {
        var (settings, session, _, dispatcher) = DraftTestHarness.Create();
        var tools = new CadToolController(dispatcher, settings);
        dispatcher.EnterTool(CadToolKind.Spline);
        tools.OnClick(new Vector3(0, 0, 0), 40);
        tools.OnClick(new Vector3(1, 0, 0), 40);
        tools.OnClick(new Vector3(1, 0, 1), 40);
        tools.OnClick(new Vector3(0.01f, 0, 0.01f), 40);

        var spline = session.Document.Entities.LastOrDefault(e => e.Kind == "spline");
        await Assert.That(spline).IsNotNull();
        await Assert.That(spline!.Closed).IsTrue();
    }

    [Test]
    public async Task Typed_Length_Completes_Line()
    {
        var (settings, session, _, dispatcher) = DraftTestHarness.Create();
        var tools = new CadToolController(dispatcher, settings);
        dispatcher.EnterTool(CadToolKind.Line);
        tools.OnClick(new Vector3(0, 0, 0), 40);
        tools.OnHover(new Vector3(1, 0, 0));
        await Assert.That(tools.TryApplyTyped("2.5")).IsTrue();

        var line = session.Document.Entities.LastOrDefault(e => e.Kind == "line" && e.B is { Length: >= 3 } && Math.Abs(e.B[0] - 2.5f) < 1e-4f);
        await Assert.That(line).IsNotNull();
        await Assert.That(line!.B![0]).IsEqualTo(2.5f);
        await Assert.That(line.B[2]).IsEqualTo(0f);
    }

    [Test]
    public async Task Typed_Coordinates_Place_Circle_Center_And_Radius()
    {
        var (settings, session, _, dispatcher) = DraftTestHarness.Create();
        var tools = new CadToolController(dispatcher, settings);
        dispatcher.EnterTool(CadToolKind.Circle);
        await Assert.That(tools.TryApplyTyped("1,2")).IsTrue();
        await Assert.That(tools.TryApplyTyped("0.75")).IsTrue();

        var circle = session.Document.Entities.LastOrDefault(e => e.Kind == "circle" && e.Radius > 0.7f);
        await Assert.That(circle).IsNotNull();
        await Assert.That(circle!.Center![0]).IsEqualTo(1f);
        await Assert.That(circle.Center[2]).IsEqualTo(2f);
        await Assert.That(circle.Radius).IsEqualTo(0.75f);
    }
}
