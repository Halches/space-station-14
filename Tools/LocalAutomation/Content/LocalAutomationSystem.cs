using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Numerics;
using Content.Shared.Mind.Components;
using Content.Shared.Roles.Jobs;
using Robust.Shared;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.LocalAutomation;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.ViewVariables;
using Robust.Shared.Upload;
#if SS14_AUTOMATION_CLIENT
using Robust.Client.GameObjects;
using Robust.Client.Graphics.Clyde;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Network;
#endif
#if !SS14_AUTOMATION_CLIENT
using Content.Server.GameTicking;
#endif

namespace Content.LocalAutomation;

public sealed partial class LocalAutomationSystem : EntitySystem
{
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private ILogManager _logs = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IViewVariablesManager _variables = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private IGamePrototypeLoadManager _prototypeLoader = default!;
    private AutomationPipe? _pipe;
    private int _port;

#if SS14_AUTOMATION_CLIENT
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private InputSystem _gameInput = default!;
    private const string Role = "client";
#else
    [Dependency] private IConfigurationManager _config = default!;
    private const string Role = "server";
#endif

    public override void Initialize()
    {
        _port = AutomationPipe.ConfiguredPort;
        if (_port == 0)
            return;

#if !SS14_AUTOMATION_CLIENT
        if (_config.GetCVar(CVars.NetBindTo) != "127.0.0.1" || _config.GetCVar(CVars.NetPort) != _port)
            return;
#endif
        _pipe = new AutomationPipe(_port, _console.IsServer, _tasks, _logs, Execute);
    }

    public override void Shutdown()
    {
        _pipe?.Dispose();
        base.Shutdown();
    }

#if SS14_AUTOMATION_CLIENT
    private bool IsLocalTestServer => _net.ServerChannel?.RemoteEndPoint is { } endpoint &&
        IPAddress.IsLoopback(endpoint.Address) && endpoint.Port == _port;
#endif

    private object? Execute(AutomationRequest request)
    {
        var operation = request.RequiredString("op");
        if (operation == "status")
        {
            return new
            {
                protocol = 1,
                apiVersion = 2,
                role = Role,
                port = _port,
                tick = _timing.CurTick.ToString(),
#if SS14_AUTOMATION_CLIENT
                state = _states.CurrentState.GetType().Name,
                localServer = IsLocalTestServer,
                player = NetId(_players.LocalEntity),
#endif
                players = _players.Sessions.Select(s => new
                {
                    name = s.Name,
                    status = s.Status.ToString(),
                    entity = NetId(s.AttachedEntity),
                }).ToArray(),
            };
        }

#if SS14_AUTOMATION_CLIENT
        if (!IsLocalTestServer)
            throw new InvalidOperationException("The client must be connected to the local test server.");
#endif
        return operation switch
        {
            "capabilities" => new
            {
                protocol = 1, apiVersion = 2, role = Role,
                operations = new[] { "status", "capabilities", "commands", "console", "entity", "entities", "nearby", "read", "list", "write", "invoke", "prototypes",
#if SS14_AUTOMATION_CLIENT
                    "bindings", "input", "key", "pointer", "scroll", "text", "ui", "click", "focus", "setText", "loadPrototypes"
#else
                    "join", "spawn", "delete", "teleport", "loadPrototypes"
#endif
                },
            },
            "commands" => _console.AvailableCommands.Values.OrderBy(c => c.Command, StringComparer.Ordinal)
                .Select(c => new { name = c.Command, c.Description, c.Help }).ToArray(),
            "console" => RunConsole(request.RequiredString("command")),
            "loadPrototypes" => LoadPrototypes(request.RequiredString("yaml")),
            "entity" => Describe(ResolveEntity(request)),
            "nearby" => Nearby(request),
            "entities" => FindEntities(request),
            "prototypes" => FindPrototypes(request),
            "read" => _variables.ReadPathSerialized(RequirePath(request)),
            "list" => _variables.ListPath(request.RequiredString("path"), new VVListPathOptions()).Take(ReadLimit(request, 100, 2000)).ToArray(),
            "write" => WriteVariable(request),
            "invoke" => _variables.InvokePath(RequirePath(request), request.String("arguments") ?? "")?.ToString(),
#if SS14_AUTOMATION_CLIENT
            "bindings" => _input.AllBindings.Select(b => new
            {
                function = b.Function.FunctionName,
                key = b.BaseKey.ToString(),
                binding = b.GetKeyString(),
            }).ToArray(),
            "input" => SendGameInput(request),
            "key" => SendKey(request),
            "pointer" => MovePointer(request),
            "scroll" => Scroll(request),
            "text" => EnterText(request),
            "ui" => ReadUi(request),
            "click" => Click(request),
            "focus" => FocusControl(request),
            "setText" => SetControlText(request),
#else
            "join" => JoinPlayer(request),
            "spawn" => Describe(Spawn(request.RequiredString("prototype"), Transform(ResolveEntity(request)).Coordinates)),
            "delete" => Delete(request),
            "teleport" => Teleport(request),
#endif
            _ => throw new ArgumentException($"Unknown {Role} operation '{operation}'."),
        };
    }

    private string RequirePath(AutomationRequest request)
    {
        var path = request.RequiredString("path");
        if (_variables.ResolvePath(path) == null)
            throw new ArgumentException($"View Variables path '{path}' is unavailable.");
        return path;
    }

    private object WriteVariable(AutomationRequest request)
    {
        var path = RequirePath(request);
        _variables.WritePath(path, request.RequiredString("value"));
        return new { path, value = _variables.ReadPathSerialized(path) };
    }

    private object FindPrototypes(AutomationRequest request)
    {
        var filter = request.String("filter") ?? "";
        return _prototypes.EnumeratePrototypes(request.String("kind") ?? "entity")
            .Where(p => p.ID.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.ID, StringComparer.Ordinal).Take(ReadLimit(request, 100, 2000))
            .Select(p => new { id = p.ID, type = p.GetType().Name }).ToArray();
    }

    private object FindEntities(AutomationRequest request)
    {
        var filter = request.String("filter") ?? "";
        var component = request.String("component");
        var map = request.String("map");
        var result = new List<object>();
        var limit = ReadLimit(request, 100, 2000);
        var query = EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (map != null && xform.MapID.ToString() != map)
                continue;
            if (!meta.EntityName.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                meta.EntityPrototype?.ID.Contains(filter, StringComparison.OrdinalIgnoreCase) != true)
                continue;
            if (component != null && !AllComps(uid).Any(c => c.GetType().Name.Equals(component, StringComparison.OrdinalIgnoreCase)))
                continue;
            result.Add(Describe(uid));
            if (result.Count >= limit)
                break;
        }
        return result;
    }

#if !SS14_AUTOMATION_CLIENT
    private object JoinPlayer(AutomationRequest request)
    {
        var name = request.String("username") ?? "LocalAutomation";
        var session = _players.Sessions.SingleOrDefault(s => s.Name == name || s.Name == $"localhost@{name}")
            ?? throw new ArgumentException($"Player '{name}' is not connected.");
        return new { ready = EntityManager.System<ServerGameTicker>().LocalAutomationJoin(session), entity = NetId(session.AttachedEntity) };
    }

    private object Delete(AutomationRequest request)
    {
        var uid = ResolveEntity(request);
        var id = NetId(uid);
        QueueDel(uid);
        return new { entity = id, queued = true };
    }

    private object Teleport(AutomationRequest request)
    {
        var uid = ResolveEntity(request);
        var targetId = request.RequiredString("target");
        if (!NetEntity.TryParse(targetId, out var net) || !TryGetEntity(net, out var target) || !Exists(target.Value))
            throw new ArgumentException($"Target '{targetId}' is unavailable.");
        _transform.SetCoordinates(uid, Transform(target.Value).Coordinates);
        return Describe(uid);
    }
#endif

    private object RunConsole(string command)
    {
        _console.ExecuteCommand(command);
        return new { dispatched = true };
    }

    private object LoadPrototypes(string yaml)
    {
        // Same networked loader as loadprototype; restricted to this local test session.
        // Acceptance is checked by querying actual prototypes and both peers' logs.
        _prototypeLoader.SendGamePrototype(yaml);
        return new { dispatched = true };
    }

    private EntityUid ResolveEntity(AutomationRequest request)
    {
        if (request.String("entity") is not { } id)
        {
            if (_players.LocalEntity is { } player)
                return player;

            throw new ArgumentException("Supply a network entity ID in 'entity'.");
        }

        if (NetEntity.TryParse(id, out var net) && TryGetEntity(net, out var entity) && Exists(entity.Value))
            return entity.Value;

        throw new ArgumentException($"Network entity '{id}' is unavailable on the {Role}.");
    }

    private string? NetId(EntityUid? uid) => TryGetNetEntity(uid, out var net) ? net.ToString() : null;

    private object Describe(EntityUid uid)
    {
        var meta = MetaData(uid);
        var xform = Transform(uid);
        var world = _transform.GetWorldPosition(xform);
        var contents = new Dictionary<string, string?[]>();
        if (TryComp<ContainerManagerComponent>(uid, out var manager))
        {
            foreach (var container in _containers.GetAllContainers(uid, manager))
                contents.Add(container.ID, container.ContainedEntities.Select(item => NetId(item)).ToArray());
        }

        return new
        {
            entity = NetId(uid),
            uid = uid.ToString(),
            name = meta.EntityName,
            prototype = meta.EntityPrototype?.ID,
            job = TryComp<MindContainerComponent>(uid, out var mind) && _jobs.MindTryGetJob(mind.Mind, out var job) ? job.ID : null,
            map = xform.MapID.ToString(),
            parent = NetId(xform.ParentUid),
            grid = NetId(xform.GridUid),
            localX = xform.LocalPosition.X,
            localY = xform.LocalPosition.Y,
            x = world.X,
            y = world.Y,
            components = AllComps(uid).Select(c => c.GetType().Name).Order().ToArray(),
            containers = contents,
        };
    }

    private object Nearby(AutomationRequest request)
    {
        var origin = ResolveEntity(request);
        var radius = request.Number("radius", 5f);
        if (!float.IsFinite(radius) || radius is <= 0 or > 128)
            throw new ArgumentException("Radius must be between 0 and 128 tiles.");

        var filter = request.String("filter");
        var limit = ReadLimit(request, 40, 300);
        var center = _transform.GetWorldPosition(origin);
        return _lookup.GetEntitiesInRange(origin, radius)
            .Select(uid => (Uid: uid, Meta: MetaData(uid), Position: _transform.GetWorldPosition(uid)))
            .Where(e => string.IsNullOrEmpty(filter) || e.Meta.EntityName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || e.Meta.EntityPrototype?.ID.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)
            .Select(e => new
            {
                entity = NetId(e.Uid),
                name = e.Meta.EntityName,
                prototype = e.Meta.EntityPrototype?.ID,
                x = e.Position.X,
                y = e.Position.Y,
                distance = Vector2.Distance(center, e.Position),
            })
            .OrderBy(e => e.distance).ThenBy(e => e.entity, StringComparer.Ordinal)
            .Take(limit).ToArray();
    }

    private static int ReadLimit(AutomationRequest request, int defaultLimit, int max) =>
        Math.Clamp(request.Integer("limit", defaultLimit), 1, max);

#if SS14_AUTOMATION_CLIENT
    private object SendGameInput(AutomationRequest request)
    {
        if (_players.LocalSession is not { AttachedEntity: { } player } session)
            throw new InvalidOperationException("The client has no controlled entity.");

        var name = request.RequiredString("function");
        if (!_input.NetworkBindMap.FunctionExists(name))
            throw new ArgumentException($"Unknown game input function '{name}'.");

        var function = new BoundKeyFunction(name);
        var target = request.String("entity") != null ? ResolveEntity(request) : EntityUid.Invalid;
        var coordinates = target.IsValid() ? Transform(target).Coordinates :
            request.Has("x") || request.Has("y") ? new EntityCoordinates(Transform(player).ParentUid, ReadPoint(request)) :
            Transform(player).Coordinates;
        var state = ReadAction(request);
        if (state != "up")
            Send(BoundKeyState.Down);
        if (state != "down")
            Send(BoundKeyState.Up);
        return new { function = name, action = state, entity = NetId(target) };

        void Send(BoundKeyState keyState)
        {
            var message = new ClientFullInputCmdMessage(_timing.CurTick, _timing.TickFraction,
                _input.NetworkBindMap.KeyFunctionID(function), coordinates, _input.MouseScreenPosition, keyState, target);
            _gameInput.HandleInputCommand(session, function, message);
        }
    }

    private object SendKey(AutomationRequest request)
    {
        var name = request.RequiredString("key");
        if (!Enum.TryParse<Keyboard.Key>(name, true, out var key) || !Enum.IsDefined(key) || key == Keyboard.Key.Unknown)
            throw new ArgumentException($"Unknown key '{name}'.");

        var action = ReadAction(request);
        PressKey(key, action);
        return new { key = key.ToString(), action };
    }

    private void PressKey(Keyboard.Key key, string action)
    {
        if (action != "up")
            _input.KeyDown(KeyArgs());
        if (action != "down")
            _input.KeyUp(KeyArgs());

        KeyEventArgs KeyArgs() => new(key, false, _input.IsKeyDown(Keyboard.Key.Alt),
            _input.IsKeyDown(Keyboard.Key.Control), _input.IsKeyDown(Keyboard.Key.Shift),
            _input.IsKeyDown(Keyboard.Key.LSystem) || _input.IsKeyDown(Keyboard.Key.RSystem), 0);
    }

    private static string ReadAction(AutomationRequest request)
    {
        var action = request.String("action") ?? "tap";
        return action is "down" or "up" or "tap" ? action : throw new ArgumentException("Use down, up or tap.");
    }

    private static object MovePointer(AutomationRequest request)
    {
        var point = ReadPoint(request);
        LocalAutomationInput.Move(point);
        return new { x = point.X, y = point.Y };
    }

    private static object Scroll(AutomationRequest request)
    {
        LocalAutomationInput.Scroll(ReadPoint(request));
        return new { dispatched = true };
    }

    private static object EnterText(AutomationRequest request)
    {
        LocalAutomationInput.Text(request.RequiredString("text"));
        return new { dispatched = true };
    }

    private static Vector2 ReadPoint(AutomationRequest request)
    {
        var point = new Vector2(request.Number("x"), request.Number("y"));
        return float.IsFinite(point.X) && float.IsFinite(point.Y) ? point : throw new ArgumentException("Invalid coordinates.");
    }

    private object ReadUi(AutomationRequest request)
    {
        var filter = request.String("filter");
        return VisibleControls(_ui.RootControl, "root")
            .Select(entry =>
            {
                var (control, id) = entry;
                return new
                {
                    id,
                    type = control.GetType().Name,
                    name = control.Name,
                    text = control switch { Button b => b.Text, Label l => l.Text, LineEdit e => e.Text, _ => null },
                    tooltip = control.ToolTip,
                    x = control.GlobalPixelPosition.X,
                    y = control.GlobalPixelPosition.Y,
                    width = control.PixelWidth,
                    height = control.PixelHeight,
                    disabled = control is BaseButton { Disabled: true },
                    focused = control == _ui.KeyboardFocused,
                };
            })
            .Where(c => string.IsNullOrEmpty(filter) || c.type.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || c.name?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true
                || c.text?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true
                || c.tooltip?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)
            .Take(ReadLimit(request, 400, 4000)).ToArray();
    }

    private Control FindControl(AutomationRequest request)
    {
        var id = request.RequiredString("id");
        return VisibleControls(_ui.RootControl, "root").FirstOrDefault(entry => entry.Id == id).Control
            ?? throw new ArgumentException($"Control '{id}' is unavailable.");
    }

    private object FocusControl(AutomationRequest request)
    {
        var control = FindControl(request);
        control.GrabKeyboardFocus();
        return new { focused = control == _ui.KeyboardFocused };
    }

    private object SetControlText(AutomationRequest request)
    {
        if (FindControl(request) is not LineEdit edit || !edit.Editable)
            throw new ArgumentException("Control must be an editable LineEdit.");
        edit.SetText(request.String("text") ?? "", invokeEvent: true);
        return new { text = edit.Text };
    }

    private object Click(AutomationRequest request)
    {
        var id = request.RequiredString("id");
        var (control, _) = VisibleControls(_ui.RootControl, "root").FirstOrDefault(entry => entry.Id == id);
        if (control == null || control.PixelWidth <= 0 || control.PixelHeight <= 0 || control is BaseButton { Disabled: true })
            throw new ArgumentException($"Control '{id}' is unavailable.");

        var center = (Vector2)control.GlobalPixelPosition + (Vector2)control.PixelSize / 2;
        LocalAutomationInput.Move(center);
        var hit = _ui.MouseGetControl(_input.MouseScreenPosition);
        while (hit != null && hit != control)
            hit = hit.Parent;
        if (hit == null)
            throw new InvalidOperationException($"Control '{id}' cannot be reached at its center.");

        PressKey(Keyboard.Key.MouseLeft, "tap");
        return new { id, x = center.X, y = center.Y };
    }

    private static IEnumerable<(Control Control, string Id)> VisibleControls(Control control, string id)
    {
        if (!control.VisibleInTree)
            yield break;

        yield return (control, id);
        var index = 0;
        foreach (var child in control.Children)
        {
            foreach (var entry in VisibleControls(child, $"{id}/{index}"))
                yield return entry;
            index++;
        }
    }
#endif
}
