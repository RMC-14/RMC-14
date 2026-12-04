using System.Linq;
using Content.Client._RMC14.UserInterface;
using Content.Client.Message;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Maths;
using Content.Shared._RMC14.Overwatch;
using Content.Shared._RMC14.SupplyDrop;
using Content.Shared.Mobs;
using Content.Shared.Roles;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Control;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._RMC14.Overwatch;

[UsedImplicitly]
public sealed class OverwatchConsoleBui : RMCPopOutBui<OverwatchConsoleWindow>
{
    [Dependency] private readonly ILocalizationManager _localization = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private const string GreenColor = "#229132";
    private const string RedColor = "#A42625";
    private const string YellowColor = "#CED22B";
    private const float SavedLocationRowHeight = 35;

    protected override OverwatchConsoleWindow? Window { get; set; }

    private readonly OverwatchConsoleSystem _overwatchConsole;
    private readonly SquadSystem _squad;

    private readonly Dictionary<NetEntity, OverwatchSquadView> _squadViews = new();
    private readonly Dictionary<NetEntity, PanelContainer> _squads = new();
    private readonly Dictionary<NetEntity, Dictionary<NetEntity, OverwatchRow>> _rows = new();
    private readonly Dictionary<NetEntity, List<OverwatchListEntry>> _entries = new();
    private readonly Dictionary<BoxContainer, SavedLocationTableState> _savedLocationTables = new();
    private OverwatchTextInputWindow? _messageWindow;
    private bool _messagePending;
    private SquadObjectivesWindow? _objectivesWindow;

    public OverwatchConsoleBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _overwatchConsole = EntMan.System<OverwatchConsoleSystem>();
        _squad = EntMan.System<SquadSystem>();
    }

    protected override void Open()
    {
        base.Open();
        if (Window != null)
            return;

        Window = this.CreatePopOutableWindow<OverwatchConsoleWindow>();
        Window.OverwatchHeader.SetMarkupPermissive($"[color=#88C7FA]{Loc.GetString("rmc-overwatch-console-disabled-select-squad")}[/color]");

        Refresh();
        UpdateView();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is OverwatchConsoleBuiState s)
            RefreshState(s);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is not OverwatchConsoleSendMessageResultBuiMsg result)
            return;

        _messagePending = false;
        if (_messageWindow is not { Disposed: false } window)
            return;

        window.OkButton.Disabled = false;
        window.CancelButton.Disabled = false;
        if (result.Sent)
            window.Close();
    }

    private void RefreshState(OverwatchConsoleBuiState s)
    {
        if (Window == null ||
            !EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? console))
        {
            return;
        }

        RefreshAntiAirHeader(s);

        var squads = s.Squads.ToList();
        squads.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        foreach (var (id, panel) in _squads)
        {
            if (squads.All(oldSquad => oldSquad.Id != id))
                panel.Orphan();
        }

        foreach (var squad in squads)
        {
            if (_squads.ContainsKey(squad.Id))
                continue;

            var squadButton = new Button
            {
                Text = squad.Name.ToUpper(),
                ModulateSelfOverride = squad.Color,
                StyleClasses = { "OpenBoth" },
            };

            squadButton.OnPressed += _ => SendPredictedMessage(new OverwatchConsoleSelectSquadBuiMsg(squad.Id));

            var panel = CreatePanel();
            panel.AddChild(squadButton);
            Window.SquadsContainer.AddChild(panel);

            _squads[squad.Id] = panel;
        }

        var roleSorting = new Dictionary<ProtoId<JobPrototype>, int>();
        var activeSquad = GetActiveSquad();
        var margin = new Thickness(2);
        foreach (var squad in squads)
        {
            s.Marines.TryGetValue(squad.Id, out var squadMarines);
            var marines = squadMarines?.ToList() ?? new List<OverwatchMarine>();
            var entries = marines.Select(static marine => new OverwatchListEntry(marine)).ToList();
            if (s.Cameras.TryGetValue(squad.Id, out var cameras))
            {
                foreach (var camera in cameras)
                    entries.Add(new OverwatchListEntry(camera));
            }

            _entries[squad.Id] = entries;
            entries.Sort((a, b) =>
            {
                int Sorting(OverwatchListEntry entry)
                {
                    if (entry.Marine is not { } marine)
                        return int.MaxValue;

                    if (squad.Leader == marine.Id)
                        return int.MinValue;

                    if (marine.Role is not { } role)
                        return 0;

                    if (roleSorting.TryGetValue(role, out var sort))
                        return sort;

                    if (!_prototypes.TryIndex(role, out var roleProto) ||
                        roleProto.OverwatchSortPriority is not { } prio)
                    {
                        return 0;
                    }

                    roleSorting[role] = prio;
                    return prio;
                }

                return Sorting(a).CompareTo(Sorting(b));
            });

            if (_squadViews.TryGetValue(squad.Id, out var monitor))
            {
                monitor.RolesContainer.DisposeAllChildren();
            }
            else
            {
                monitor = new OverwatchSquadView();
                monitor.Visible = squad.Id == activeSquad;
                monitor.TacticalMapButton.OnPressed += _ => SendPredictedMessage(new OverwatchViewTacticalMapBuiMsg());
                monitor.OperatorButton.OnPressed += _ => SendPredictedMessage(new OverwatchConsoleTakeOperatorBuiMsg());
                monitor.SearchBar.OnTextChanged += _ =>
                {
                    if (_entries.TryGetValue(squad.Id, out var currentEntries))
                    {
                        monitor.UpdateResults(
                            console.Location,
                            console.ShowDead,
                            console.ShowHidden,
                            currentEntries,
                            console);
                    }
                };

                monitor.ShowLocationButton.Label.ModulateSelfOverride = Color.Black;
                monitor.ShowLocationButton.OnPressed += _ =>
                {
                    var location = console.Location == null
                        ? OverwatchLocation.Min
                        : console.Location + 1;

                    if (location > OverwatchLocation.Max)
                        location = null;

                    SendPredictedMessage(new OverwatchConsoleSetLocationBuiMsg(location));
                };

                monitor.ShowDeadButton.Label.ModulateSelfOverride = Color.Black;
                monitor.ShowDeadButton.OnPressed += _ =>
                    SendPredictedMessage(new OverwatchConsoleShowDeadBuiMsg(!console.ShowDead));

                monitor.ShowHiddenButton.Label.ModulateSelfOverride = Color.Black;
                monitor.ShowHiddenButton.OnPressed += _ =>
                    SendPredictedMessage(new OverwatchConsoleShowHiddenBuiMsg(!console.ShowHidden));

                monitor.TransferMarineButton.Label.ModulateSelfOverride = Color.Black;
                monitor.TransferMarineButton.OnPressed += _ => SendPredictedMessage(new OverwatchConsoleTransferMarineBuiMsg());

                if (EntMan.TryGetComponent(Owner, out SupplyDropComputerComponent? supplyDrop))
                {
                    monitor.Longitude.Value = supplyDrop.Coordinates.X;
                    monitor.Latitude.Value = supplyDrop.Coordinates.Y;
                }

                monitor.Longitude.OnValueChanged +=
                    args => SendPredictedMessage(new OverwatchConsoleSupplyDropLongitudeBuiMsg((int)args.Value));
                monitor.Latitude.OnValueChanged +=
                    args => SendPredictedMessage(new OverwatchConsoleSupplyDropLatitudeBuiMsg((int)args.Value));
                monitor.LaunchButton.OnPressed +=
                    _ => SendPredictedMessage(new OverwatchConsoleSupplyDropLaunchBuiMsg());
                monitor.SaveButton.OnPressed +=
                    _ =>
                    {
                        var longitude = (int)monitor.Longitude.Value;
                        var latitude = (int)monitor.Latitude.Value;
                        var msg = new OverwatchConsoleSupplyDropSaveBuiMsg(longitude, latitude);
                        SendMessage(msg);
                    };

                monitor.OrbitalLongitude.Value = console.OrbitalCoordinates.X;
                monitor.OrbitalLatitude.Value = console.OrbitalCoordinates.Y;
                monitor.OrbitalLongitude.OnValueChanged +=
                    args => SendPredictedMessage(new OverwatchConsoleOrbitalLongitudeBuiMsg((int)args.Value));
                monitor.OrbitalLatitude.OnValueChanged +=
                    args => SendPredictedMessage(new OverwatchConsoleOrbitalLatitudeBuiMsg((int)args.Value));
                monitor.OrbitalFireButton.OnPressed +=
                    _ => SendPredictedMessage(new OverwatchConsoleOrbitalLaunchBuiMsg());
                monitor.OrbitalSaveButton.OnPressed +=
                    _ =>
                    {
                        var longitude = (int)monitor.OrbitalLongitude.Value;
                        var latitude = (int)monitor.OrbitalLatitude.Value;
                        var msg = new OverwatchConsoleOrbitalSaveBuiMsg(longitude, latitude);
                        SendMessage(msg);
                    };

                monitor.OffsetUpButton.Text = "^";
                monitor.OffsetUpButton.OnPressed += _ =>
                {
                    _overwatchConsole.RequestCameraOffset(OverwatchDirection.North);
                };

                monitor.OffsetLeftButton.Text = "<";
                monitor.OffsetLeftButton.OnPressed += _ =>
                {
                    _overwatchConsole.RequestCameraOffset(OverwatchDirection.West);
                };

                monitor.OffsetRightButton.Text = ">";
                monitor.OffsetRightButton.OnPressed += _ =>
                {
                    _overwatchConsole.RequestCameraOffset(OverwatchDirection.East);
                };

                monitor.OffsetDownButton.Text = "v";
                monitor.OffsetDownButton.OnPressed += _ =>
                {
                    _overwatchConsole.RequestCameraOffset(OverwatchDirection.South);
                };

                monitor.ResetOffsetButton.OnPressed += _ =>
                {
                    _overwatchConsole.RequestCameraOffset(OverwatchDirection.Reset);
                };

                monitor.MessageSquadButton.OnPressed += _ =>
                {
                    if (_messagePending || _messageWindow is { Disposed: false, IsOpen: true })
                        return;

                    var window = new OverwatchTextInputWindow();
                    _messageWindow = window;

                    void SendSquadMessage()
                    {
                        if (_messagePending)
                            return;

                        _messagePending = true;
                        window.OkButton.Disabled = true;
                        window.CancelButton.Disabled = true;
                        SendPredictedMessage(new OverwatchConsoleSendMessageBuiMsg(window.MessageBox.Text));
                    }

                    window.MessageBox.OnTextEntered += _ => SendSquadMessage();
                    window.OkButton.OnPressed += _ => SendSquadMessage();
                    window.CancelButton.OnPressed += _ => window.Close();
                    window.OnClose += () =>
                    {
                        if (_messageWindow == window)
                            _messageWindow = null;
                    };
                    window.OpenCentered();
                };

                monitor.MessageLeaderButton.OnPressed += _ =>
                    OpenMessageInput(message => new OverwatchConsoleSendLeaderMessageBuiMsg(message));

                monitor.SquadObjectivesButton.OnPressed += _ =>
                {
                    if (!EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? overwatch) ||
                        overwatch.Squad == null)
                    {
                        return;
                    }

                    // Check if window is already open
                    if (_objectivesWindow != null && !_objectivesWindow.Disposed && _objectivesWindow.IsOpen)
                    {
                        return;
                    }

                    var objectives = GetObjectives(overwatch.Squad.Value);

                    var window = new SquadObjectivesWindow();
                    _objectivesWindow = window;
                    window.OnClose += () => _objectivesWindow = null;
                    window.OpenCentered();

                    // Set current objectives in the window
                    foreach (SquadObjectiveType objectiveType in Enum.GetValues<SquadObjectiveType>())
                    {
                        var currentObjective = objectives.GetValueOrDefault(objectiveType, string.Empty);
                        window.SetObjective(objectiveType, currentObjective);

                        // Set button actions
                        window.SetUpdateButtonAction(objectiveType, () =>
                        {
                            var objective = window.GetObjective(objectiveType);
                            // Don't send empty or whitespace-only objectives
                            if (string.IsNullOrWhiteSpace(objective))
                                return;
                            SendPredictedMessage(new OverwatchConsoleSetSquadObjectiveBuiMsg(objectiveType, objective));
                        });

                        window.SetCancelButtonAction(objectiveType, () =>
                        {
                            SendPredictedMessage(new OverwatchConsoleClearSquadObjectiveBuiMsg(objectiveType));
                            window.SetObjective(objectiveType, string.Empty);
                            window.UpdateButtonsState(objectiveType, string.Empty);
                        });

                        // Update button states based on current objective
                        window.UpdateButtonsState(objectiveType, currentObjective);
                    }
                };

                var canSupplyDrop = EntMan.HasComponent<SupplyDropComputerComponent>(Owner) && squad.CanSupplyDrop;
                TabContainer.SetTabVisible(monitor.SupplyDrop, canSupplyDrop);

                if (EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? overwatch))
                {
                    TabContainer.SetTabVisible(monitor.OrbitalBombardment, overwatch.CanOrbitalBombardment);
                    monitor.MessageSquadButton.Visible = overwatch.CanMessageSquad;
                    monitor.MessageLeaderButton.Visible = overwatch.CanMessageSquad;
                }
                else
                {
                    TabContainer.SetTabVisible(monitor.OrbitalBombardment, false);
                    monitor.MessageSquadButton.Visible = false;
                    monitor.MessageLeaderButton.Visible = false;
                }

                _squadViews[squad.Id] = monitor;
                Window.SquadViewContainer.AddChild(monitor);
            }

            monitor.OverwatchLabel.Text = Loc.GetString("rmc-overwatch-console-dashboard", ("squadName", squad.Name));

            monitor.OnStop += () => SendPredictedMessage(new OverwatchConsoleStopOverwatchBuiMsg());

            var allAlive = 0;
            var roles = new Dictionary<ProtoId<JobPrototype>, (HashSet<OverwatchMarine> Deployed, HashSet<OverwatchMarine> Alive, HashSet<OverwatchMarine> All)>();
            foreach (var role in _squad.SquadRolePrototypes)
            {
                roles[role.ID] = (new HashSet<OverwatchMarine>(), new HashSet<OverwatchMarine>(), new HashSet<OverwatchMarine>());
            }

            foreach (var marine in marines)
            {
                if (marine.Role is not { } roleId)
                    continue;

                var role = roles.GetOrNew(roleId, out var present);
                if (!present)
                {
                    role.Deployed = new HashSet<OverwatchMarine>();
                    role.Alive = new HashSet<OverwatchMarine>();
                    role.All = new HashSet<OverwatchMarine>();
                }

                if (marine.State == MobState.Alive)
                {
                    role.Alive.Add(marine);
                    allAlive++;
                }

                if (marine.Deployed)
                    role.Deployed.Add(marine);

                role.All.Add(marine);
                roles[roleId] = role;
            }

            var entryIds = entries.Select(entry => entry.Id).ToHashSet();
            var squadRows = _rows.GetOrNew(squad.Id);
            foreach (var (id, row) in squadRows.ToArray())
            {
                if (entryIds.Contains(id))
                    continue;

                row.Name.Panel.Orphan();
                row.Role.Panel.Orphan();
                row.State.Panel.Orphan();
                row.Location.Panel.Orphan();
                row.Distance.Panel.Orphan();
                row.Buttons.Container.Orphan();

                squadRows.Remove(id);
            }

            foreach (var entry in entries)
            {
                var id = entry.Id;
                var roleName = Loc.GetString("rmc-overwatch-tripod-camera-role");
                ProtoId<JobPrototype>? roleId = null;
                string name;
                if (entry.Marine is { } marine)
                {
                    roleName = Loc.GetString("rmc-overwatch-console-role-none");
                    roleId = marine.Role;
                    if (marine.RoleOverride is { } roleOverride && _localization.TryGetString(roleOverride, out var localizedName))
                        roleName = localizedName;
                    else if (_prototypes.TryIndex(marine.Role, out var job))
                        roleName = job.LocalizedName;

                    var rankName = marine.Rank is { } rankId && _prototypes.TryIndex(rankId, out var rank)
                        ? rank.Prefix
                        : null;
                    name = rankName != null ? $"{rankName} {marine.Name}" : marine.Name;
                }
                else if (entry.Camera is { } camera)
                {
                    name = camera.Name;
                }
                else
                {
                    continue;
                }

                if (!squadRows.TryGetValue(id, out var row))
                {
                    var watchButton = new Button
                    {
                        StyleClasses = { "OpenBoth" },
                        Margin = new Thickness(2, 0),
                    };

                    watchButton.OnPressed += _ => SendPredictedMessage(new OverwatchConsoleWatchBuiMsg(id));

                    var watchLabel = new RichTextLabel();
                    watchButton.AddChild(watchLabel);

                    var namePanel = CreatePanel(50);
                    watchButton.Margin = margin;
                    namePanel.AddChild(watchButton);
                    monitor.Names.AddChild(namePanel);

                    var rolePanel = CreatePanel(50);
                    var roleLabel = new Label
                    {
                        Text = roleName,
                        Margin = margin,
                    };
                    rolePanel.AddChild(roleLabel);
                    monitor.Roles.AddChild(rolePanel);

                    var state = new RichTextLabel { Margin = margin };
                    var statePanel = CreatePanel(50);
                    statePanel.AddChild(state);
                    monitor.States.AddChild(statePanel);

                    var location = CreatePanel(50);
                    var locationLabel = new RichTextLabel()
                    {
                        Margin = margin,
                        MaxWidth = 250,
                    };
                    location.AddChild(locationLabel);
                    monitor.Locations.AddChild(location);

                    var distancePanel = CreatePanel(50);
                    var distanceLabel = new Label { Margin = margin };
                    distancePanel.AddChild(distanceLabel);
                    monitor.Distances.AddChild(distancePanel);

                    var hideButton = new Button
                    {
                        MaxWidth = 25,
                        MaxHeight = 25,
                        VerticalAlignment = VAlignment.Top,
                        StyleClasses = { "OpenBoth" },
                        Text = "-",
                        ModulateSelfOverride = Color.FromHex("#BB1F1D"),
                        ToolTip = Loc.GetString("rmc-overwatch-console-hide-marine"),
                    };

                    var promoteButton = new Button
                    {
                        MaxWidth = 25,
                        MaxHeight = 25,
                        VerticalAlignment = VAlignment.Top,
                        StyleClasses = { "OpenBoth" },
                        Text = "^",
                        ModulateSelfOverride = Color.FromHex(GreenColor),
                        ToolTip = Loc.GetString("rmc-overwatch-console-promote-squad-leader"),
                    };

                    if (!entry.IsCamera)
                    {
                        hideButton.OnPressed += _ =>
                        {
                            var hidden = !_overwatchConsole.IsHidden((Owner, console), id);
                            SendPredictedMessage(new OverwatchConsoleHideBuiMsg(id, hidden));
                        };

                        promoteButton.OnPressed += _ =>
                            SendPredictedMessage(new OverwatchConsolePromoteLeaderBuiMsg(id, squad.LeaderIcon));
                    }

                    var hide = CreatePanel(50);
                    hideButton.Margin = margin;
                    hide.AddChild(hideButton);
                    var buttonsContainer = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
                    buttonsContainer.AddChild(hide);

                    var promote = CreatePanel(50);
                    promoteButton.Margin = margin;
                    promote.AddChild(promoteButton);
                    buttonsContainer.AddChild(promote);

                    monitor.Buttons.AddChild(buttonsContainer);

                    row = new OverwatchRow(
                        roleId,
                        (namePanel, watchButton, watchLabel),
                        (rolePanel, roleLabel),
                        (statePanel, state),
                        (location, locationLabel),
                        (distancePanel, distanceLabel),
                        (buttonsContainer, hideButton, promoteButton)
                    );
                    squadRows[id] = row;

                    if (roleId != null &&
                        squadRows.TryFirstOrNull(r => r.Key != id && r.Value.RoleId == roleId, out var first))
                    {
                        var position = first.Value.Value.Name.Panel.GetPositionInParent() + 1;
                        row.SetPosition(position);
                    }
                }

                var hasCamera = entry.IsCamera ||
                                entry.Marine is { Camera: var cameraId } && cameraId != default;
                if (!hasCamera)
                {
                    row.Name.Label.SetMarkupPermissive($"[color={YellowColor}]{name} {Loc.GetString("rmc-overwatch-console-no-camera")}[/color]");
                    row.Name.Button.Text = null;
                    row.Name.Button.Disabled = true;
                }
                else
                {
                    row.Name.Label.Text = null;
                    row.Name.Button.Text = name;
                    row.Name.Button.Disabled = false;
                }

                row.Role.Label.Text = roleName;

                var (mobState, color) = entry.Marine?.State switch
                {
                    MobState.Critical => (Loc.GetString("rmc-overwatch-console-state-unconscious"), YellowColor),
                    MobState.Dead => (Loc.GetString("rmc-overwatch-console-state-dead"), RedColor),
                    null => (Loc.GetString("rmc-overwatch-tripod-camera-active"), GreenColor),
                    _ => (Loc.GetString("rmc-overwatch-console-state-conscious"), GreenColor),
                };

                if (entry.Marine is { SSD: true, State: not MobState.Dead })
                    mobState = $"{mobState} {Loc.GetString("rmc-overwatch-console-ssd")}";

                row.State.Label.SetMarkupPermissive($"[color={color}]{mobState}[/color]");
                var areaName = entry.Marine?.AreaName ?? entry.Camera?.AreaName ?? string.Empty;
                row.Location.Label.Text = $"[color=white]{areaName}[/color]";

                var distanceStr = Loc.GetString("rmc-overwatch-console-na");
                if (entry.Marine is { LeaderDistance: { } distance } &&
                    !distance.IsLengthZero())
                {
                    distanceStr = $"{distance.Length():F0} ({distance.GetDir().GetShorthand()})";
                }

                row.Distance.Label.Text = distanceStr;

                if (!entry.IsCamera &&
                    _overwatchConsole.IsHidden((Owner, console), id) &&
                    id != squad.Leader)
                {
                    row.Buttons.Hide.Text = "+";
                    row.Buttons.Hide.ModulateSelfOverride = Color.FromHex("#248E34");
                    row.Buttons.Hide.ToolTip = Loc.GetString("rmc-overwatch-console-show-marine");
                }
                else
                {
                    row.Buttons.Hide.Text = "-";
                    row.Buttons.Hide.ModulateSelfOverride = Color.FromHex("#BB1F1D");
                    row.Buttons.Hide.ToolTip = Loc.GetString("rmc-overwatch-console-hide-marine");
                }

                var showActions = !entry.IsCamera && squad.Leader != id;
                row.Buttons.Hide.Visible = showActions;
                row.Buttons.Promote.Visible = showActions;
            }

            if (squad.Leader is { } leaderId && squadRows.TryGetValue(leaderId, out var leaderRow))
                leaderRow.SetPosition(0);

            var rolesList = new List<(string Role, HashSet<OverwatchMarine> Deployed, HashSet<OverwatchMarine> Alive, HashSet<OverwatchMarine> All, bool DisplayName, int Priority)>();
            foreach (var (id, (deployed, alive, all)) in roles)
            {
                if (_prototypes.TryIndex(id, out var role) && role.OverwatchSortPriority is { } priority)
                    rolesList.Add((role.ID, deployed, alive, all, role.OverwatchShowName, priority));
            }

            rolesList.Sort((a, b) => a.Priority.CompareTo(b.Priority));

            var i = 0;
            BoxContainer? currentRowContainer = null;

            foreach (var (roleId, deployed, alive, all, displayName, _) in rolesList)
            {
                if (!_prototypes.TryIndex(roleId, out JobPrototype? role))
                    continue;

                if (i % 2 == 0)
                {
                    currentRowContainer = new BoxContainer
                    {
                        Orientation = LayoutOrientation.Horizontal,
                        HorizontalExpand = true,
                        SeparationOverride = 5
                    };
                    monitor.RolesContainer.AddChild(currentRowContainer);
                }

                string roleDeployed;
                string roleAlive;
                if (displayName)
                {
                    if (_squad.IsSquadLeader(roleId) &&
                        squad.Leader != null &&
                        marines.TryFirstOrNull(m => m.Id == squad.Leader.Value, out var leader))
                    {
                        roleDeployed = leader.Value.Name;
                        roleAlive = leader.Value.State == MobState.Dead
                            ? $"[bold][color={RedColor}]{Loc.GetString("rmc-overwatch-console-dead")}[/color][/bold]"
                            : $"[bold][color={GreenColor}]{Loc.GetString("rmc-overwatch-console-alive")}[/color][/bold]";
                    }
                    else if (all.TryFirstOrNull(out var first))
                    {
                        roleDeployed = first.Value.Name;
                        roleAlive = first.Value.State == MobState.Dead
                            ? $"[bold][color={RedColor}]{Loc.GetString("rmc-overwatch-console-dead")}[/color][/bold]"
                            : $"[bold][color={GreenColor}]{Loc.GetString("rmc-overwatch-console-alive")}[/color][/bold]";
                    }
                    else
                    {
                        roleDeployed = $"[bold][color={RedColor}]{Loc.GetString("rmc-overwatch-console-none")}[/color][/bold]";
                        roleAlive = $"[bold][color={RedColor}]{Loc.GetString("rmc-overwatch-console-na")}[/color][/bold]";
                    }
                }
                else
                {
                    roleDeployed = $"[bold]{deployed.Count} {Loc.GetString("rmc-overwatch-console-deployed")}[/bold]";

                    var aliveColor = alive.Count > 0 ? GreenColor : RedColor;
                    roleAlive = $"[bold][color={aliveColor}]{alive.Count} {Loc.GetString("rmc-overwatch-console-alive")}[/color][/bold]";
                }

                var deployedLabel = new RichTextLabel();
                deployedLabel.SetMarkupPermissive(roleDeployed);

                var aliveLabel = new RichTextLabel();
                aliveLabel.SetMarkupPermissive(roleAlive);

                var roleNamePanel = CreatePanel(thickness: new Thickness(0, 0, 0, 1));
                var roleNameLabel = new RichTextLabel
                {
                    Margin = new Thickness(0, 3, 0, 3)
                };
                var overwatchRoleName = role.LocalizedName;
                if (role.OverwatchRoleName is { } roleName &&
                    _localization.TryGetString(roleName, out var localizedRoleName))
                {
                    overwatchRoleName = localizedRoleName;
                }

                roleNameLabel.SetMarkupPermissive($"[bold]{overwatchRoleName}[/bold]");

                roleNamePanel.AddChild(new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    Children =
                    {
                        new Control { HorizontalExpand = true },
                        roleNameLabel,
                        new Control { HorizontalExpand = true },
                    },
                    Margin = margin,
                });

                var panel = CreatePanel();
                panel.HorizontalExpand = true;
                panel.AddChild(new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    HorizontalExpand = true,
                    Children =
                    {
                        roleNamePanel,
                        new BoxContainer
                        {
                            Orientation = LayoutOrientation.Horizontal,
                            Children =
                            {
                                new Control { HorizontalExpand = true },
                                deployedLabel,
                                new Control { HorizontalExpand = true },
                            },
                        },
                        new BoxContainer
                        {
                            Orientation = LayoutOrientation.Horizontal,
                            Children =
                            {
                                new Control { HorizontalExpand = true },
                                aliveLabel,
                                new Control { HorizontalExpand = true },
                            },
                        },
                    },
                });
                i++;
                currentRowContainer?.AddChild(panel);
            }

            var totalAliveColor = allAlive > 0 ? GreenColor : RedColor;
            var totalAlive = $"[bold][color={totalAliveColor}]{allAlive} {Loc.GetString("rmc-overwatch-console-alive")}[/color][/bold]";
            var totalAliveLabel = new RichTextLabel();
            totalAliveLabel.SetMarkupPermissive(totalAlive);

            var totalPanel = CreatePanel();
            totalPanel.HorizontalExpand = true;
            var totalLivingPanel = CreatePanel(thickness: new Thickness(0, 0, 0, 1));

            var totalLivingLabel = new RichTextLabel();
            totalLivingLabel.SetMarkupPermissive($"[bold]{Loc.GetString("rmc-overwatch-console-total-living")}[/bold]");

            totalLivingPanel.AddChild(new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                Children =
                {
                    new Control { HorizontalExpand = true },
                    totalLivingLabel,
                    new Control { HorizontalExpand = true },
                },
                Margin = margin,
            });

            var totalCountLabel = new RichTextLabel();
            totalCountLabel.SetMarkupPermissive($"[bold]{marines.Count} {Loc.GetString("rmc-overwatch-console-total")}[/bold]");

            totalPanel.AddChild(new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                HorizontalExpand = true,
                Children =
                {
                    totalLivingPanel,
                    new BoxContainer
                    {
                        Orientation = LayoutOrientation.Horizontal,
                        Children =
                        {
                            new Control { HorizontalExpand = true },
                            totalCountLabel,
                            new Control { HorizontalExpand = true },
                        },
                    },
                    new BoxContainer
                    {
                        Orientation = LayoutOrientation.Horizontal,
                        Children =
                        {
                            new Control { HorizontalExpand = true },
                            totalAliveLabel,
                            new Control { HorizontalExpand = true },
                        },
                    },
                },
            });

            monitor.RolesContainer.AddChild(totalPanel);
            monitor.UpdateResults(console.Location, console.ShowDead, console.ShowHidden, entries, console);
        }

        UpdateView();
        UpdateObjectivesWindow();
    }

    private void RefreshAntiAirHeader(OverwatchConsoleBuiState s)
    {
        if (Window == null)
            return;

        var selectSquad = Loc.GetString("rmc-overwatch-console-disabled-select-squad");
        if (!s.AntiAir.HasConsole)
        {
            Window.OverwatchHeader.SetMarkupPermissive($"[color=#88C7FA]{selectSquad}[/color]");
            return;
        }

        var status = s.AntiAir.Disabled
            ? Loc.GetString("rmc-anti-air-status-disabled")
            : Loc.GetString("rmc-anti-air-status-operational");

        var zone = s.AntiAir.ProtectedZone ?? Loc.GetString("rmc-anti-air-zone-none");
        var engagement = !s.AntiAir.Disabled && s.AntiAir.ProtectedZone != null
            ? Loc.GetString("rmc-anti-air-status-engaged")
            : Loc.GetString("rmc-anti-air-status-disengaged");

        var antiAir = Loc.GetString("rmc-overwatch-anti-air-status",
            ("status", status),
            ("zone", zone),
            ("engagement", engagement));

        Window.OverwatchHeader.SetMarkupPermissive($"[color=#88C7FA]{selectSquad}[/color]\n[color=#CED22B]{antiAir}[/color]");
    }

    private void UpdateObjectivesWindow()
    {
        if (_objectivesWindow == null || _objectivesWindow.Disposed || !_objectivesWindow.IsOpen)
            return;

        if (!EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? overwatch) ||
            overwatch.Squad == null)
        {
            return;
        }

        var objectives = GetObjectives(overwatch.Squad.Value);

        foreach (SquadObjectiveType objectiveType in Enum.GetValues<SquadObjectiveType>())
        {
            var currentObjective = objectives.GetValueOrDefault(objectiveType, string.Empty);
            _objectivesWindow.UpdateObjectiveIfUnchanged(objectiveType, currentObjective);
        }
    }

    private void UpdateView()
    {
        if (Window == null ||
            !EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? console))
        {
            return;
        }

        var supplyDrop = EntMan.GetComponentOrNull<SupplyDropComputerComponent>(Owner);
        var activeSquad = GetActiveSquad();
        if (activeSquad == null)
        {
            Window.OverwatchViewContainer.Visible = true;
            Window.SquadViewContainer.Visible = false;
            Window.Wrapper.VerticalAlignment = VAlignment.Top;
        }
        else
        {
            Window.OverwatchViewContainer.Visible = false;
            Window.SquadViewContainer.Visible = true;
            Window.Wrapper.VerticalAlignment = VAlignment.Stretch;
        }

        var consoleOperator = GetOperator();
        foreach (var (id, squad) in _squadViews)
        {
            squad.Visible = id == activeSquad;
            squad.OperatorButton.Text = consoleOperator == null
                ? string.Empty
                : Loc.GetString("rmc-overwatch-console-operator", ("operator", consoleOperator));

            squad.ShowLocationButton.Text = console.Location switch
            {
                OverwatchLocation.Planet => Loc.GetString("rmc-overwatch-console-shown-planetside"),
                OverwatchLocation.Ship => Loc.GetString("rmc-overwatch-console-shown-shipside"),
                _ => Loc.GetString("rmc-overwatch-console-shown-all"),
            };

            squad.ShowDeadButton.Text = console.ShowDead
                ? Loc.GetString("rmc-overwatch-console-hide-dead")
                : Loc.GetString("rmc-overwatch-console-show-dead");

            squad.ShowHiddenButton.Text = console.ShowHidden
                ? Loc.GetString("rmc-overwatch-console-hide-hidden")
                : Loc.GetString("rmc-overwatch-console-show-hidden");

            var margin = new Thickness(2);
            if (supplyDrop != null)
            {
                squad.HasCrate = supplyDrop.HasCrate;
                squad.NextLaunchAt = supplyDrop.NextLaunchAt;
            }

            UpdateSavedLocationTable(
                console.SavedSupplyDropLocations,
                margin,
                squad.Longitudes,
                squad.Latitudes,
                squad.Comments,
                squad.Loads,
                location =>
                {
                    squad.Longitude.Value = location.Longitude;
                    squad.Latitude.Value = location.Latitude;

                    SendPredictedMessage(new OverwatchConsoleSupplyDropLongitudeBuiMsg(location.Longitude));
                    SendPredictedMessage(new OverwatchConsoleSupplyDropLatitudeBuiMsg(location.Latitude));
                },
                (index, comment) =>
                    SendPredictedMessage(new OverwatchConsoleSupplyDropCommentBuiMsg(index, comment))
            );

            UpdateSavedLocationTable(
                console.SavedOrbitalLocations,
                margin,
                squad.OrbitalLongitudes,
                squad.OrbitalLatitudes,
                squad.OrbitalComments,
                squad.OrbitalLoads,
                location =>
                {
                    squad.OrbitalLongitude.Value = location.Longitude;
                    squad.OrbitalLatitude.Value = location.Latitude;

                    SendPredictedMessage(new OverwatchConsoleOrbitalLongitudeBuiMsg(location.Longitude));
                    SendPredictedMessage(new OverwatchConsoleOrbitalLatitudeBuiMsg(location.Latitude));
                },
                (index, comment) =>
                    SendPredictedMessage(new OverwatchConsoleOrbitalCommentBuiMsg(index, comment))
            );

            squad.HasOrbital = console.HasOrbital;
            squad.OrbitalSafetyEngaged = console.OrbitalSafetyEngaged;
            squad.NextOrbitalAt = console.NextOrbitalLaunch;
        }
    }

    private void UpdateSavedLocationTable(
        OverwatchSavedLocation?[] locations,
        Thickness margin,
        BoxContainer longitudes,
        BoxContainer latitudes,
        BoxContainer comments,
        BoxContainer loads,
        Action<OverwatchSavedLocation> onSelect,
        Action<int, string> onComment)
    {
        if (!_savedLocationTables.TryGetValue(comments, out var table) ||
            !SavedLocationCoordinatesMatch(table.Locations, locations))
        {
            ResetSavedLocationColumns(longitudes, latitudes, comments, loads, margin);
            var commentEdits = PopulateSavedLocationRows(
                locations,
                margin,
                longitudes,
                latitudes,
                comments,
                loads,
                onSelect,
                onComment);

            _savedLocationTables[comments] = new SavedLocationTableState(locations.ToArray(), commentEdits);
            return;
        }

        for (var i = 0; i < locations.Length; i++)
        {
            if (locations[i] is not { } location ||
                !table.Comments.TryGetValue(i, out var commentEdit) ||
                commentEdit.Control.HasKeyboardFocus())
            {
                continue;
            }

            commentEdit.Control.Text = location.Comment;
            commentEdit.LastSubmitted = location.Comment;
        }

        table.Locations = locations.ToArray();
    }

    private static bool SavedLocationCoordinatesMatch(
        OverwatchSavedLocation?[] previous,
        OverwatchSavedLocation?[] current)
    {
        if (previous.Length != current.Length)
            return false;

        for (var i = 0; i < previous.Length; i++)
        {
            if (previous[i] is not { } previousLocation)
            {
                if (current[i] != null)
                    return false;

                continue;
            }

            if (current[i] is not { } currentLocation ||
                previousLocation.Longitude != currentLocation.Longitude ||
                previousLocation.Latitude != currentLocation.Latitude)
            {
                return false;
            }
        }

        return true;
    }

    private void ResetSavedLocationColumns(
        BoxContainer longitudes,
        BoxContainer latitudes,
        BoxContainer comments,
        BoxContainer loads,
        Thickness margin)
    {
        longitudes.DisposeAllChildren();

        var panel = CreatePanel(SavedLocationRowHeight);
        panel.AddChild(new Label
        {
            Text = Loc.GetString("rmc-overwatch-console-longitude-short"),
            Margin = margin,
        });
        longitudes.AddChild(panel);

        latitudes.DisposeAllChildren();
        panel = CreatePanel(SavedLocationRowHeight);
        panel.AddChild(new Label
        {
            Text = Loc.GetString("rmc-overwatch-console-latitude-short"),
            Margin = margin,
        });
        latitudes.AddChild(panel);

        comments.DisposeAllChildren();
        panel = CreatePanel(SavedLocationRowHeight);
        panel.AddChild(new Label
        {
            Text = Loc.GetString("rmc-overwatch-console-comment"),
            Margin = margin,
        });
        comments.AddChild(panel);

        loads.DisposeAllChildren();
        panel = CreatePanel(SavedLocationRowHeight);
        panel.AddChild(new Label
        {
            Text = " ",
            Margin = margin,
        });

        loads.AddChild(panel);
    }

    private Dictionary<int, SavedLocationCommentEdit> PopulateSavedLocationRows(
        OverwatchSavedLocation?[] locations,
        Thickness margin,
        BoxContainer longitudes,
        BoxContainer latitudes,
        BoxContainer comments,
        BoxContainer loads,
        Action<OverwatchSavedLocation> onSelect,
        Action<int, string> onComment)
    {
        var commentEdits = new Dictionary<int, SavedLocationCommentEdit>();
        for (var i = 0; i < locations.Length; i++)
        {
            if (locations[i] is not { } location)
                continue;

            var panel = CreatePanel(SavedLocationRowHeight);
            panel.AddChild(new Label
            {
                Text = $"{location.Longitude}",
                Margin = margin,
            });
            longitudes.AddChild(panel);

            panel = CreatePanel(SavedLocationRowHeight);
            panel.AddChild(new Label
            {
                Text = $"{location.Latitude}",
                Margin = margin,
            });
            latitudes.AddChild(panel);

            var index = i;
            var comment = new LineEdit
            {
                Text = location.Comment,
                PlaceHolder = Loc.GetString("rmc-overwatch-console-comment-placeholder"),
                ToolTip = Loc.GetString("rmc-overwatch-console-comment-autosave"),
                IsValid = text => text.Length <= 50,
            };
            var commentEdit = new SavedLocationCommentEdit(comment, location.Comment);
            commentEdits[index] = commentEdit;
            comment.OnTextEntered += args =>
                SubmitSavedLocationComment(index, args.Text, commentEdit, onComment);
            comment.OnFocusExit += args =>
                SubmitSavedLocationComment(index, args.Text, commentEdit, onComment);

            panel = CreatePanel(SavedLocationRowHeight);
            panel.AddChild(comment);
            comments.AddChild(panel);

            panel = CreatePanel(SavedLocationRowHeight);
            var loadButton = new Button
            {
                MinWidth = 55,
                MaxHeight = 25,
                VerticalAlignment = VAlignment.Center,
                StyleClasses = { "OpenBoth" },
                Text = Loc.GetString("rmc-overwatch-console-load"),
                ModulateSelfOverride = Color.FromHex("#D3B400"),
                ToolTip = Loc.GetString("rmc-overwatch-console-load-coordinates"),
            };
            loadButton.OnPressed += _ => onSelect(location);

            panel.AddChild(loadButton);
            loads.AddChild(panel);
        }

        return commentEdits;
    }

    private PanelContainer CreatePanel(float minHeight = 0, Thickness? thickness = null)
    {
        thickness ??= new Thickness(1);
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BorderColor = Color.FromHex("#88C7FA"),
                BorderThickness = thickness.Value,
            },
        };

        if (minHeight > 0)
            panel.MinHeight = minHeight;

        return panel;
    }

    private NetEntity? GetActiveSquad()
    {
        return EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? overwatch)
            ? overwatch.Squad
            : null;
    }

    private string? GetOperator()
    {
        return EntMan.TryGetComponent(Owner, out OverwatchConsoleComponent? overwatch)
            ? overwatch.Operator
            : null;
    }

    private static void SubmitSavedLocationComment(
        int index,
        string comment,
        SavedLocationCommentEdit commentEdit,
        Action<int, string> onComment)
    {
        if (comment.Length > 50)
            comment = comment[..50];

        commentEdit.Control.Text = comment;
        if (commentEdit.LastSubmitted == comment)
            return;

        commentEdit.LastSubmitted = comment;
        onComment(index, comment);
    }

    private void OpenMessageInput(Func<string, BoundUserInterfaceMessage> messageFactory)
    {
        var window = new OverwatchTextInputWindow();

        void SendMessage()
        {
            SendPredictedMessage(messageFactory(window.MessageBox.Text));
            window.Close();
        }

        window.MessageBox.OnTextEntered += _ => SendMessage();
        window.OkButton.OnPressed += _ => SendMessage();
        window.CancelButton.OnPressed += _ => window.Close();
        window.OpenCentered();
    }

    public void Refresh()
    {
        if (State is OverwatchConsoleBuiState s)
            RefreshState(s);
    }

    private sealed class SavedLocationTableState(
        OverwatchSavedLocation?[] locations,
        Dictionary<int, SavedLocationCommentEdit> comments)
    {
        public OverwatchSavedLocation?[] Locations = locations;
        public readonly Dictionary<int, SavedLocationCommentEdit> Comments = comments;
    }

    private sealed class SavedLocationCommentEdit(LineEdit control, string lastSubmitted)
    {
        public readonly LineEdit Control = control;
        public string LastSubmitted = lastSubmitted;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _messageWindow?.Close();
            _messageWindow = null;
            _messagePending = false;
        }

        base.Dispose(disposing);
    }

    private Dictionary<SquadObjectiveType, string> GetObjectives(NetEntity squad)
    {
        if (State is not OverwatchConsoleBuiState s)
            return new Dictionary<SquadObjectiveType, string>();

        var squadData = s.Squads.FirstOrDefault(data => data.Id == squad);
        return squadData.Id == default
            ? new Dictionary<SquadObjectiveType, string>()
            : new Dictionary<SquadObjectiveType, string>(squadData.Objectives);
    }

    private readonly record struct OverwatchRow(
        ProtoId<JobPrototype>? RoleId,
        (PanelContainer Panel, Button Button, RichTextLabel Label) Name,
        (PanelContainer Panel, Label Label) Role,
        (PanelContainer Panel, RichTextLabel Label) State,
        (PanelContainer Panel, RichTextLabel Label) Location,
        (PanelContainer Panel, Label Label) Distance,
        (BoxContainer Container, Button Hide, Button Promote) Buttons)
    {
        public void SetPosition(int position)
        {
            Name.Panel.SetPositionInParent(position);
            Role.Panel.SetPositionInParent(position);
            State.Panel.SetPositionInParent(position);
            Location.Panel.SetPositionInParent(position);
            Distance.Panel.SetPositionInParent(position);
            Buttons.Container.SetPositionInParent(position);
        }
    }
}
