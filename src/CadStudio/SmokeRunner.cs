using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Cad.Commands;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.Cad.Session;
using Novolis.Avalonia.Ship.Design;
using Novolis.Avalonia.Ship.Design.Session;
using Novolis.Cad.Primitives;
using Novolis.Cad.Raylib;
using Novolis.Cad.SceneBridge;
using Novolis.Ship.Design;
using Novolis.Modeling;

namespace CadStudio;

/// <summary>Agent-first smoke: Cad Execute → bridge → Scene Execute (no UI).</summary>
public static class SmokeRunner
{
    public static int Run()
    {
        var check = new SmokeCheck();
        Console.WriteLine("Novolis CAD Studio smoke (agent-first)");
        var root = Path.Combine(Path.GetTempPath(), "novolis-cadstudio-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            RunSmoke(root, check);
        }
        finally
        {
            CadStills.Release();
            TryDelete(root);
        }

        Console.WriteLine(check.Failures == 0 ? "SMOKE_OK" : $"SMOKE_FAILED ({check.Failures})");
        return check.Failures == 0 ? 0 : 1;
    }

    private static void RunSmoke(string root, SmokeCheck check)
    {
        var settings = new CadEditorSettings(root);
        var document = new CadDocumentSession(settings);
        var bus = new CadCommandBus(document);
        var dispatcher = new CadCommandDispatcher(document, bus, settings);
        var cad = new CadSessionService(document, settings, bus, dispatcher)
        {
            AppId = "cad-studio-smoke",
            AppTitle = "Novolis CAD Studio",
        };
        var scene = new SceneSessionService { AppId = "cad-studio-scene-smoke" };
        var shipCadHost = new ShipCadSession(root);
        cad.SceneBridged += doc => scene.ReplaceDocument(doc);

        CheckActions(cad, scene, check);
        CheckCadModeling(cad, document, check);
        CheckSceneExport(cad, scene, document, root, check);
        CheckStudioCapture(document, root, check);
        CheckShipScope(cad, document, shipCadHost, check);
    }

    private static void CheckActions(CadSessionService cad, SceneSessionService scene, SmokeCheck check)
    {
        check.Ok("cad actions exportscene", cad.Actions().Actions.Any(a => a.Id == CadSessionActionIds.ExportScene));
        check.Ok("cad actions bridgescene", cad.Actions().Actions.Any(a => a.Id == CadSessionActionIds.BridgeScene));
        check.Ok("cad actions setstudioworkspace", cad.Actions().Actions.Any(a => a.Id == CadSessionActionIds.SetStudioWorkspace));
        check.Ok("cad actions sweep", cad.Actions().Actions.Any(a => a.Id == CadSessionActionIds.Sweep));
        check.Ok("cad actions loft", cad.Actions().Actions.Any(a => a.Id == CadSessionActionIds.Loft));
        check.Ok("cad actions shell", cad.Actions().Actions.Any(a => a.Id == CadSessionActionIds.Shell));
        check.Ok("scene actions setmeshmaterial", scene.Actions().Actions.Any(a => a.Id == SceneSessionActionIds.SetMeshMaterial));
        check.Ok("scene actions ensurestudiolights", scene.Actions().Actions.Any(a => a.Id == SceneSessionActionIds.EnsureStudioLights));
        check.Ok("scene actions saverenderpng", scene.Actions().Actions.Any(a => a.Id == SceneSessionActionIds.SaveRenderPng));
    }

    private static void CheckCadModeling(CadSessionService cad, CadDocumentSession document, SmokeCheck check)
    {
        var created = cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.New });
        check.Ok("cad new", created.Ok, created.Message);
        var workspace = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetStudioWorkspace,
            Workspace = "draft2d",
        });
        check.Ok("cad setstudioworkspace", workspace.Ok, workspace.Message);
        CheckRectAndExtrude(cad, document, check);
        CheckHoleAndHistory(cad, document, check);
        CheckFilletAndChamfer(cad, document, check);
        CheckSweepLoftShell(cad, document, check);
        CheckMannequinAndMaterial(cad, document, check);
    }

    private static void CheckRectAndExtrude(CadSessionService cad, CadDocumentSession document, SmokeCheck check)
    {
        var rect = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddRect,
            Properties = new Dictionary<string, string>
            {
                ["a"] = "0,0,0",
                ["b"] = "4,0,3",
            },
        });
        check.Ok("cad addrect", rect.Ok, rect.Message);
        var extrude = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ExtrudeProfile,
            Properties = new Dictionary<string, string>
            {
                ["points"] = "0,0,0;4,0,0;4,0,3;0,0,3",
                ["height"] = "2.4",
            },
        });
        check.Ok("cad extrudeprofile", extrude.Ok, extrude.Message);
        check.Ok("cad extrude kind", document.Document.Entities.Any(e => e.Kind == "extrude"));
        var sized = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetFeatureSize,
            EntityId = document.SelectedId,
            Properties = new Dictionary<string, string>
            {
                ["field"] = "height",
                ["value"] = "1.2",
            },
        });
        check.Ok("cad setfeaturesize", sized.Ok, sized.Message);
        check.Ok("cad extrude height", document.Document.Entities.Last(e => e.Kind == "extrude").Height == 1.2f);
    }

    private static void CheckHoleAndHistory(CadSessionService cad, CadDocumentSession document, SmokeCheck check)
    {
        var hole = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Hole,
            TargetId = document.Document.Entities.Last(e => e.Kind == "extrude").Id,
            Center = [2f, 1.2f, 1.5f],
            Properties = new Dictionary<string, string> { ["diameter"] = "0.4" },
        });
        check.Ok("cad hole", hole.Ok, hole.Message);
        check.Ok("cad hole kind", document.Document.Entities.Any(e => e.Kind == "hole"));
        var undoHole = cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Undo });
        check.Ok("cad undo hole", undoHole.Ok && document.Document.Entities.All(e => e.Kind != "hole"), undoHole.Message);
        var redoHole = cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Redo });
        check.Ok("cad redo hole", redoHole.Ok && document.Document.Entities.Any(e => e.Kind == "hole"), redoHole.Message);
    }

    private static void CheckFilletAndChamfer(CadSessionService cad, CadDocumentSession document, SmokeCheck check)
    {
        var box = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddBox,
            Center = [6f, 0.5f, 0f],
            Spacing = [0.5f, 0.5f, 0.5f],
        });
        check.Ok("cad addbox", box.Ok, box.Message);
        var fillet = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Fillet,
            TargetId = document.SelectedId,
            Properties = new Dictionary<string, string> { ["radius"] = "0.05" },
        });
        check.Ok("cad fillet", fillet.Ok, fillet.Message);
        check.Ok("cad fillet kind", document.Document.Entities.Any(e => e.Kind == "fillet"));

        var box2 = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddBox,
            Center = [8f, 0.5f, 0f],
            Spacing = [0.5f, 0.5f, 0.5f],
        });
        check.Ok("cad addbox chamfer host", box2.Ok, box2.Message);
        var chamfer = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Chamfer,
            TargetId = document.SelectedId,
            Properties = new Dictionary<string, string> { ["distance"] = "0.04" },
        });
        check.Ok("cad chamfer", chamfer.Ok, chamfer.Message);
        check.Ok("cad chamfer kind", document.Document.Entities.Any(e => e.Kind == "chamfer"));
    }

    private static void CheckSweepLoftShell(CadSessionService cad, CadDocumentSession document, SmokeCheck check)
    {
        var circle = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddCircle,
            Center = [12f, 0f, 0f],
            Properties = new Dictionary<string, string> { ["radius"] = "0.2" },
        });
        check.Ok("cad addcircle", circle.Ok, circle.Message);
        var circleId = document.SelectedId;
        var line = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddLine,
            Properties = new Dictionary<string, string>
            {
                ["a"] = "12,0,0",
                ["b"] = "12,1.2,0",
            },
        });
        check.Ok("cad addline", line.Ok, line.Message);
        var sweep = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Sweep,
            SourceId = circleId,
            TargetId = document.SelectedId,
        });
        check.Ok("cad sweep", sweep.Ok, sweep.Message);
        check.Ok("cad sweep kind", document.Document.Entities.Any(e => e.Kind == "sweep"));

        var lower = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddRect,
            Properties = new Dictionary<string, string>
            {
                ["a"] = "16,0,-0.4",
                ["b"] = "16.8,0,0.4",
            },
        });
        check.Ok("cad loft lower", lower.Ok, lower.Message);
        var lowerId = document.SelectedId;
        var upper = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddRect,
            Properties = new Dictionary<string, string>
            {
                ["a"] = "16.1,0.8,-0.2",
                ["b"] = "16.7,0.8,0.2",
            },
        });
        check.Ok("cad loft upper", upper.Ok, upper.Message);
        var loft = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Loft,
            MemberIds = [lowerId!.Value, document.SelectedId!.Value],
        });
        check.Ok("cad loft", loft.Ok, loft.Message);
        check.Ok("cad loft kind", document.Document.Entities.Any(e => e.Kind == "loft"));

        var box = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddBox,
            Center = [20f, 0.4f, 0f],
            Spacing = [0.4f, 0.4f, 0.4f],
        });
        check.Ok("cad shell host", box.Ok, box.Message);
        var shell = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Shell,
            TargetId = document.SelectedId,
            Properties = new Dictionary<string, string> { ["thickness"] = "0.04" },
        });
        check.Ok("cad shell", shell.Ok, shell.Message);
        check.Ok("cad shell kind", document.Document.Entities.Any(e => e.Kind == "shell"));
    }

    private static void CheckMannequinAndMaterial(CadSessionService cad, CadDocumentSession document, SmokeCheck check)
    {
        var mannequin = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.AddMannequin,
            Properties = new Dictionary<string, string>
            {
                ["name"] = "Pilot",
                ["pose"] = "stand",
                ["height"] = "1.8",
            },
        });
        check.Ok("cad addmannequin", mannequin.Ok, mannequin.Message);
        check.Ok("cad mannequin kind", document.Document.Entities.Any(e => e.Kind == "mannequin"));
        var sit = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.PoseMannequin,
            Properties = new Dictionary<string, string> { ["name"] = "Pilot", ["pose"] = "sit" },
        });
        check.Ok("cad posemannequin sit", sit.Ok && document.Document.Entities.Any(e => e.Kind == "mannequin" && e.Mode == "sit"), sit.Message);
        var mat = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetMaterial,
            Kind = "Concrete",
        });
        check.Ok("cad setmaterial", mat.Ok, mat.Message);
        var glass = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetMaterial,
            Kind = "Glass",
        });
        check.Ok("cad setmaterial glass", glass.Ok, glass.Message);
        var selected = document.Document.Entities.FirstOrDefault(e => e.Id == document.SelectedId);
        var resolved = selected is null ? null : CadMaterialLibrary.For(document.Document).Resolve(selected);
        check.Ok("cad glass transmission", resolved is { Transmission: > 0.5f }, resolved?.Transmission.ToString() ?? "none");
    }

    private static void CheckStudioCapture(
        CadDocumentSession document,
        string root,
        SmokeCheck check)
    {
        var cpuPath = Path.Combine(root, "cpu.png");
        try
        {
            CadStudioCapture.WritePathTraceStill(document.Document, cpuPath, vulkan: false, width: 160, height: 90, samples: 8);
            KeepCapture(cpuPath, "cpu.png");
            check.Ok("cad cpu path trace", File.Exists(cpuPath) && new FileInfo(cpuPath).Length > 32, cpuPath);
        }
        catch (Exception ex)
        {
            check.Ok("cad cpu path trace", false, ex.Message);
        }

        var vulkanPath = Path.Combine(root, "vulkan.png");
        try
        {
            CadStudioCapture.WritePathTraceStill(document.Document, vulkanPath, vulkan: true, width: 160, height: 90, samples: 8);
            KeepCapture(vulkanPath, "vulkan.png");
            check.Ok("cad vulkan path trace", File.Exists(vulkanPath) && new FileInfo(vulkanPath).Length > 32, vulkanPath);
        }
        catch (Exception ex)
        {
            check.Ok("cad vulkan path trace", false, ex.Message);
        }

        var raylibPath = Path.Combine(root, "raylib.png");
        CheckRaylibCapture(check, "cad raylib still", () =>
        {
            CadStudioCapture.WriteRaylibStill(document.Document, raylibPath, width: 320, height: 180);
            KeepCapture(raylibPath, "raylib.png");
            return File.Exists(raylibPath) && new FileInfo(raylibPath).Length > 32 ? raylibPath : null;
        });

        var moviePath = Path.Combine(root, "orbit.mp4");
        CheckRaylibCapture(check, "cad orbit movie", () =>
        {
            CadStudioCapture.WriteRaylibMovie(document.Document, moviePath, "orbit", width: 320, height: 180, fps: 12);
            KeepCapture(moviePath, "orbit.mp4");
            return File.Exists(moviePath) && new FileInfo(moviePath).Length > 32 ? moviePath : null;
        });

        var materials = MaterialsDocument();
        var materialsRaylib = Path.Combine(root, "materials-raylib.png");
        var materialsCpu = Path.Combine(root, "materials-cpu.png");
        CheckRaylibCapture(check, "cad materials raylib still", () =>
        {
            CadStudioCapture.WriteRaylibStill(materials, materialsRaylib, width: 960, height: 360);
            KeepCapture(materialsRaylib, "materials-raylib.png");
            return File.Exists(materialsRaylib) && new FileInfo(materialsRaylib).Length > 32 ? materialsRaylib : null;
        });

        try
        {
            CadStudioCapture.WritePathTraceStill(materials, materialsCpu, vulkan: false, width: 640, height: 360, samples: 24);
            KeepCapture(materialsCpu, "materials-cpu.png");
            check.Ok("cad materials cpu still", File.Exists(materialsCpu) && new FileInfo(materialsCpu).Length > 32, materialsCpu);
        }
        catch (Exception ex)
        {
            check.Ok("cad materials cpu still", false, ex.Message);
        }
    }

    private static void CheckRaylibCapture(SmokeCheck check, string name, Func<string?> capture)
    {
        if (!OperatingSystem.IsWindows())
        {
            check.Skip(name, "Requires WGL");
            return;
        }

        try
        {
            var path = capture();
            check.Ok(name, path is not null, path ?? "capture missing");
        }
        catch (Exception ex)
        {
            check.Ok(name, false, ex.Message);
        }
    }

    private static CadDocument MaterialsDocument()
    {
        var document = new CadDocument { Name = "materials" };
        document.Entities.Add(Box("steel", [-1.5f, 0.4f, 0f], "Steel"));
        document.Entities.Add(Box("rubber", [-0.5f, 0.4f, 0f], "Rubber"));
        document.Entities.Add(Box("oak", [0.5f, 0.4f, 0f], "Oak"));
        document.Entities.Add(Box("glass", [1.5f, 0.4f, 0f], "Glass"));
        CadMaterialLibrary.Bind(document, null);
        return document;
    }

    private static CadEntity Box(string name, float[] center, string material) => new()
    {
        Kind = "box",
        Name = name,
        Center = center,
        HalfExtents = [0.35f, 0.35f, 0.35f],
        Material = material,
    };

    private static void KeepCapture(string source, string name)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cadstudio-studio-capture");
        Directory.CreateDirectory(folder);
        File.Copy(source, Path.Combine(folder, name), overwrite: true);
    }

    private static void CheckSceneExport(
        CadSessionService cad,
        SceneSessionService scene,
        CadDocumentSession document,
        string root,
        SmokeCheck check)
    {
        var scenePath = Path.Combine(root, "smoke.nov3djson");
        var export = cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ExportScene,
            Path = scenePath,
        });
        check.Ok("cad exportscene", export.Ok, export.Message);
        check.Ok("nov3djson exists", File.Exists(scenePath));
        check.Ok("nov3djson bytes", File.Exists(scenePath) && new FileInfo(scenePath).Length > 100);
        var bridge = cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.BridgeScene });
        check.Ok("cad bridgescene", bridge.Ok, bridge.Message);
        check.Ok("scene has meshes", scene.Document.Nodes.OfType<MeshNode>().Any());
        var lights = scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.EnsureStudioLights });
        check.Ok("scene ensurestudiolights", lights.Ok, lights.Message);
        var describe = scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.DescribeScene });
        check.Ok("scene describescene", describe.Ok, describe.Message);
        var reloaded = SceneSerializer.Load(scenePath);
        check.Ok("reload scene nodes", reloaded.Nodes.Count >= 1);
        var direct = CadSceneBridge.ToSceneDocument(document.Document);
        check.Ok("bridge library meshes", direct.Nodes.OfType<MeshNode>().Any());
        check.Ok("generic ship hooks absent", cad.ExteriorHooks is null);
        check.Ok("generic ship import absent", !cad.Actions().Actions.Any(a => a.Id == "importship"));
    }

    private static void CheckShipScope(
        CadSessionService cad,
        CadDocumentSession document,
        ShipCadSession shipCadHost,
        SmokeCheck check)
    {
        var productEntityCount = document.Document.Entities.Count;
        var shipCad = shipCadHost.Service;
        var ship = new ShipDesignSession(shipCadHost.Settings.DataRoot);
        using var shipAttachment = ShipDesignChrome.Attach(shipCad, ship);
        check.Ok("ship import action scoped", shipCad.Actions().Actions.Any(a => a.Id == "importship"));
        check.Ok("ship validation action scoped", shipCad.Actions().Actions.Any(a => a.Id == "validateship"));
        check.Ok("product cad has no ship import", !cad.Actions().Actions.Any(a => a.Id == "importship"));
        check.Ok("product cad has no exterior hooks", cad.ExteriorHooks is null);

        ship.NewShip(ShipDesignSession.DefaultDefinition("Smoke CAD Ship"));
        check.Ok("ship mode creates design", ship.HasShip);
        check.Ok("ship mode seeds hull", ship.Design.Hull.Geometry.Entities.Count > 0);
        ship.SetWorkspace(ShipWorkspaceKind.Model);
        ship.Select(ship.Design.Hull.Id.AsObject());
        ship.Notify();
        check.Ok("ship mode projects model", shipCad.Document.Document.Entities.Count > 0);
        check.Ok("product cad entities unchanged", document.Document.Entities.Count == productEntityCount);

        var shipPath = Path.Combine(shipCadHost.Settings.DataRoot, "smoke.shipjson");
        ship.SaveTo(shipPath);
        check.Ok("ship mode saves shipjson", File.Exists(shipPath));
        ship.OpenFromPath(shipPath);
        check.Ok("ship mode reloads shipjson", !ship.IsDirty && ship.HasShip);

        shipAttachment.Dispose();
        check.Ok("ship hooks detach", shipCad.ExteriorHooks is null);
        check.Ok("ship actions detach", !shipCad.Actions().Actions.Any(a => a.Id == "importship"));
        check.Ok("product cad still unchanged after detach", document.Document.Entities.Count == productEntityCount);
    }

    private static void TryDelete(string root)
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch
        {
            // best effort
        }
    }

    private sealed class SmokeCheck
    {
        public int Failures { get; private set; }

        public void Ok(string name, bool ok, string detail = "")
        {
            if (ok)
            {
                Console.WriteLine($"  OK  {name}");
                return;
            }

            Failures++;
            Console.WriteLine($"  FAIL {name}{(string.IsNullOrEmpty(detail) ? "" : ": " + detail)}");
        }

        public void Skip(string name, string detail)
        {
            Console.WriteLine($"  SKIP {name}: {detail}");
        }
    }
}
