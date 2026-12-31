using System.Linq;
using Content.Client._RMC14.Dropship.Weapon.FireMission;
using Content.Client._RMC14.TacticalMap;
using Content.Client._RMC14.TacticalMap.UI;
using Content.Client._RMC14.UserInterface;
using Content.Client.Eye;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.ElectronicSystem;
using Content.Shared._RMC14.Dropship.Fabricator;
using Content.Shared._RMC14.Dropship.FireMission;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Utility.Systems;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.MedevacStretcher;
using Content.Shared._RMC14.ParaDrop;
using Content.Shared._RMC14.PayloadDeployment.Components;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.Buckle.Components;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.Shared._RMC14.Dropship.Weapon.DropshipTerminalWeaponsComponent;
using static Content.Shared._RMC14.Dropship.Weapon.DropshipTerminalWeaponsScreen;
using static Robust.Client.UserInterface.Control;
using static Robust.Client.UserInterface.Controls.BaseButton;
using MedevacComponent = Content.Shared._RMC14.Dropship.Utility.Components.MedevacComponent;

namespace Content.Client._RMC14.Dropship.Weapon;

[UsedImplicitly]
public sealed partial class DropshipWeaponsBui : RMCPopOutBui<DropshipWeaponsWindow>
{
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly ContainerSystem _container;
    private readonly SharedRMCEquipmentDeployerSystem _equipmentDeployer;
    private readonly EyeLerpingSystem _eyeLerping;
    private readonly DropshipSystem _system;
    private readonly DropshipWeaponSystem _weaponSystem;
    private readonly TacticalMapSystem _tacticalMapSystem;

    private readonly Dictionary<EntProtoId<DropshipWeaponComponent>, int> _ammoCapacities = new();
    private readonly List<(DropshipWeaponPointLocation? Location, NetEntity Id)> _weaponPoints = new(4);
    private readonly List<WeaponMount> _mounts = new(4);
    private readonly List<(float Row, float Column, NetEntity Id)> _utilityPoints = new(3);
    private readonly List<NetEntity> _hoisting = new(3);
    private readonly List<NetEntity> _electronics = new(2);
    private readonly List<TargetEnt> _visibleTargets = new(TargetsPerPage);
    private bool _targetSelectionLocked;
    private EntityUid? _oldEye;
    private TacticalMapView? _embeddedTacMapScreen1;
    private TacticalMapView? _embeddedTacMapScreen2;
    private readonly List<TacticalMapViewBinder> _embeddedTacMapBinders = new();

    protected override DropshipWeaponsWindow? Window { get; set; }

    public DropshipWeaponsBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _container = EntMan.System<ContainerSystem>();
        _equipmentDeployer = EntMan.System<SharedRMCEquipmentDeployerSystem>();
        _eyeLerping = EntMan.System<EyeLerpingSystem>();
        _system = EntMan.System<DropshipSystem>();
        _weaponSystem = EntMan.System<DropshipWeaponSystem>();
        _tacticalMapSystem = EntMan.System<TacticalMapSystem>();
    }

    protected override void Open()
    {
        base.Open();
        Window = this.CreatePopOutableWindow<DropshipWeaponsWindow>();

        Window.Panel.UpdateReadouts += () => Refresh(true);

        // Cache the capacity for ammo that gets deleted when empty
        foreach (var id in EntMan.System<DropshipFabricatorSystem>().Printables)
        {
            if (!_prototypes.TryIndex(id, out var prototype) || !prototype.TryComp(out DropshipAmmoComponent? ammo, _compFactory))
                continue;

            if (_ammoCapacities.TryGetValue(ammo.Weapon, out var capacity) && capacity != ammo.MaxRounds)
                _ammoCapacities[ammo.Weapon] = 0;
            else
                _ammoCapacities[ammo.Weapon] = ammo.MaxRounds;
        }

        Window.OffsetUpButton.Text = "^";
        Window.OffsetUpButton.OnPressed += _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsAdjustOffsetMsg(Direction.North));

        Window.OffsetLeftButton.Text = "<";
        Window.OffsetLeftButton.OnPressed += _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsAdjustOffsetMsg(Direction.West));

        Window.OffsetRightButton.Text = ">";
        Window.OffsetRightButton.OnPressed += _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsAdjustOffsetMsg(Direction.East));

        Window.OffsetDownButton.Text = "v";
        Window.OffsetDownButton.OnPressed += _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsAdjustOffsetMsg(Direction.South));

        Window.ResetOffsetButton.OnPressed += _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsResetOffsetMsg());

        foreach (var screen in new[] { Window.ScreenOne, Window.ScreenTwo })
        {
            var first = screen == Window.ScreenOne;
            screen.AllSignals.OnPressed += _ => SendPredictedMessage(new DropshipTerminalWeaponsFilterMsg(first, null));
            screen.Lasers.OnPressed += _ => SendPredictedMessage(new DropshipTerminalWeaponsFilterMsg(first, DropshipTargetSource.Laser));
            screen.Flares.OnPressed += _ => SendPredictedMessage(new DropshipTerminalWeaponsFilterMsg(first, DropshipTargetSource.Flare));
            screen.Flags.OnPressed += _ => SendPredictedMessage(new DropshipTerminalWeaponsFilterMsg(first, DropshipTargetSource.Jima));
            screen.FindId.IsValid = text => text.Length <= MaxSearchLength;
            screen.FindId.OnTextChanged += args => SendPredictedMessage(new DropshipTerminalWeaponsFilterMsg(first, null, args.Text));
            screen.ClearSearch.OnPressed += _ => screen.FindId.SetText(string.Empty, true);
            screen.JumpToSignals.OnPressed += _ => SendPredictedMessage(new DropshipTerminalWeaponsSetPageMsg(first, DropshipWeaponsList.Targets, screen.SignalJumpPage));

            var library = screen.FireMissionCreate;
            library.LengthPicker.OnItemSelected += args => args.Button.SelectId(args.Id);
            library.FireMissionNameEntered += name => CreateFireMission(first, library, name);
            screen.FireMissionEdit.LengthChanged += (id, length) =>
                SendPredictedMessage(new DropshipTerminalWeaponsSetFireMissionLengthMsg(first, id, length));
            screen.FireMissionEdit.FireMissionOffsetSelected += (id, weapon, step, offset) =>
                SendPredictedMessage(new DropshipTerminalWeaponsEditFireMissionMsg(first, id, weapon, step, offset));
        }

        Refresh();
    }

    public void Refresh()
    {
        Refresh(false);
    }

    private void Refresh(bool readoutsOnly)
    {
        if (Window == null || !EntMan.TryGetComponent(Owner, out DropshipTerminalWeaponsComponent? terminal))
            return;

        var first = terminal.ScreenOne;
        var second = terminal.ScreenTwo;
        if (first.State != Cams && second.State != Cams && _oldEye is { } eye)
        {
            _eyeLerping.RemoveEye(eye);
            _oldEye = null;
        }

        var active = GetActiveMission();
        var locked = active is { CurrentPhase: FireMissionPhase.Approaching or FireMissionPhase.Firing };
        var lockChanged = _targetSelectionLocked != locked;
        _targetSelectionLocked = locked;
        Window.OffsetUpButton.Disabled = Window.OffsetDownButton.Disabled = locked;
        Window.OffsetLeftButton.Disabled = Window.OffsetRightButton.Disabled = locked;
        Window.ResetOffsetButton.Disabled = locked;

        var changed = ReadMounts(first.State, second.State);
        var hovered = Window.Panel.UserInterfaceManager.CurrentlyHovered as DropshipWeaponsButton;
        var oldToolTip = hovered?.ToolTip;

        UpdateScreen(true, Window.ScreenOne, first);
        UpdateScreen(false, Window.ScreenTwo, second);

        if (hovered != null && hovered.ToolTip != oldToolTip)
            hovered.HideTooltip();

        void UpdateScreen(bool firstScreen, DropshipWeaponsScreen screen, Screen selection)
        {
            if (!readoutsOnly || changed && NeedsWeapons(selection.State) ||
                lockChanged && (screen.TargetPanel.Visible || selection.State == Medevac))
                SetScreen(firstScreen, selection, terminal);

            if (selection.State == Equip)
                SetEquipment(firstScreen, screen, selection.Weapon, !readoutsOnly || changed);
            else if (selection.State == Medevac)
                SetMedevacStatus(screen, selection.MedevacPage, terminal);
            else if (selection.State is Spotlight or EquipmentDeployer or Launch or Paradrop)
                SetUtility(firstScreen, screen, selection, terminal);
            else if (selection.State == Cams)
                SetCamera(screen, terminal, active, readoutsOnly);
            else if (screen.TargetPanel.Visible)
                SetFireStatus(firstScreen, screen, terminal, selection, active);
        }
    }

    private bool NeedsWeapons(DropshipTerminalWeaponsScreen screen)
    {
        return screen is Equip or Target or SelectingWeapon or Strike or StrikeWeapon or StrikeFireMission or StrikeVector
            or FireMissionCreate or FireMissionView or FireMissionEdit;
    }

    private void CreateFireMission(bool first, DropshipFireMissionCreateScreen library, string name)
    {
        if (!EntMan.TryGetComponent(Owner, out DropshipTerminalWeaponsComponent? terminal))
            return;

        if (name.Length == 0 || name.Length > terminal.MaxFireMissionNameLength)
        {
            library.SetFeedback(Loc.GetString("rmc-dropship-firemission-name-length", ("max", terminal.MaxFireMissionNameLength)));
            return;
        }

        if (terminal.FireMissions.Any(m => m.Name == name))
        {
            library.SetFeedback(Loc.GetString("rmc-dropship-firemission-duplicate"));
            return;
        }

        SendPredictedMessage(new DropshipTerminalWeaponsCreateFireMissionMsg(first, name, library.LengthPicker.SelectedId));
        library.SetFeedback(null);
    }

    private static DropshipWeaponsButtonData ButtonAction(string suffix, Action<ButtonEventArgs> onPressed, NetEntity? entity = null)
    {
        return new DropshipWeaponsButtonData(Loc.GetString($"rmc-dropship-weapons-{suffix}"), onPressed, entity, ActionId: suffix);
    }

    private void SetScreen(bool first, Screen compScreen, DropshipTerminalWeaponsComponent terminal)
    {
        if (Window == null)
            return;

        var screen = first ? Window.ScreenOne : Window.ScreenTwo;

        screen.ScreenGlow.Visible = compScreen.State is not (Cams or TacMap);
        screen.SignalControls.Visible = SharedDropshipWeaponSystem.ShowsSignals(compScreen.State);
        screen.TargetPanel.Visible = screen.SignalControls.Visible || compScreen.State == SelectingWeapon;
        screen.MapPanel.Visible = compScreen.State == TacMap;
        if (!screen.MapPanel.Visible)
            (first ? _embeddedTacMapScreen1 : _embeddedTacMapScreen2)?.Orphan();

        screen.Viewport.Visible = screen.CameraHud.Visible = false;
        screen.FireMissionCreate.Visible = compScreen.State == FireMissionCreate;
        screen.FireMissionView.Visible = compScreen.State == FireMissionView;
        screen.FireMissionEdit.Visible = compScreen.State == FireMissionEdit;
        screen.PlanList.Visible = compScreen.State == StrikeFireMission;

        DropshipWeaponsButtonData Button(string suffix, DropshipTerminalWeaponsScreen change)
        {
            var msg = new DropshipTerminalWeaponsChangeScreenMsg(first, change);
            void OnPressed(ButtonEventArgs _) => SendPredictedMessage(msg);
            return ButtonAction(suffix, OnPressed);
        }

        DropshipWeaponsButtonData Cancel()
        {
            return ButtonAction("cancel", _ => SendPredictedMessage(new DropshipTerminalWeaponsCancelMsg(first)));
        }

        screen.EquipmentList.Visible = compScreen.State == Equip;
        screen.RecoveryPanel.Visible = compScreen.State is Medevac or Fulton;
        screen.DeployerStats.Visible = compScreen.State == EquipmentDeployer;
        screen.LaunchStats.Visible = compScreen.State == Launch;
        screen.ReadoutPanel.Visible = screen.EquipmentList.Visible || screen.RecoveryPanel.Visible || screen.DeployerStats.Visible || screen.LaunchStats.Visible;
        screen.ReadoutPanel.VerticalAlignment = compScreen.State == Equip ? VAlignment.Top : VAlignment.Center;
        screen.ScreenLabel.Visible = compScreen.State is Main or FireMissionDelete or Spotlight or Paradrop;

        screen.TopRow.SetData();
        screen.LeftRow.SetData();
        screen.RightRow.SetData();
        screen.BottomRow.SetData();

        if (compScreen.State != Main)
            screen.BottomRow.One.SetData(ButtonAction("exit", _ => SendPredictedMessage(new DropshipTerminalWeaponsExitMsg(first))));

        switch (compScreen.State)
        {
            case Main:
                screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-weapons-main-screen-text");
                screen.BottomRow.SetData(two: Button("maps", TacMap), three: Button("cams", Cams));
                screen.TopRow.SetData(Button("equip", Equip), Button("fire-mission", FireMissionCreate), four: Button("target", Target));
                break;
            case Target:
            case Strike:
            case StrikeWeapon:
            {
                var quick = ButtonAction("quick", _ => SendPredictedMessage(new DropshipTerminalWeaponsQuickModeMsg(first, !compScreen.QuickMode)));
                screen.TopRow.Two.SetData(quick with { Selected = compScreen.QuickMode });
                if (compScreen.QuickMode || compScreen.State == StrikeWeapon)
                {
                    DropshipWeaponsButtonData? Weapon(int index) => GetWeaponButton(first, compScreen.Weapon, index);

                    if (compScreen.QuickMode)
                        screen.LeftRow.SetData(Weapon(0), Weapon(1), Weapon(2), Weapon(3));
                    else
                        screen.LeftRow.SetData(Cancel(), Weapon(0), Weapon(1), Weapon(2), Weapon(3));
                }
                else if (compScreen.State == Strike)
                    screen.LeftRow.SetData(Cancel(), Button("weapon", StrikeWeapon), Button("fire-mission", StrikeFireMission));
                else
                    screen.LeftRow.SetData(Button("strike", Strike), Button("vector", StrikeVector));

                break;
            }
            case Cams:
            {
                var on = ButtonAction("night-vision-on", _ => SendPredictedMessage(new DropshipTerminalWeaponsNightVisionMsg(true)));
                var off = ButtonAction("night-vision-off", _ => SendPredictedMessage(new DropshipTerminalWeaponsNightVisionMsg(false)));
                screen.LeftRow.SetData(on with { Selected = terminal.NightVision }, off with { Selected = !terminal.NightVision });
                break;
            }
            case TacMap:
            {
                ref var map = ref first ? ref _embeddedTacMapScreen1 : ref _embeddedTacMapScreen2;
                map ??= CreateEmbeddedTacMap();
                if (map.Parent == null)
                    screen.MapPanel.AddChild(map);

                break;
            }
            case Medevac:
            case Fulton:
                SetUtilityTargets(first, screen, compScreen, terminal);
                screen.TopRow.SetData(Button("equip", Equip));
                break;
            case SelectingWeapon:
            case Paradrop:
            case Spotlight:
            case EquipmentDeployer:
            case Launch:
                screen.TopRow.SetData(Button("equip", Equip));
                break;
            case FireMissionCreate:
            {
                var library = screen.FireMissionCreate;
                library.LengthPicker.SetLengths(terminal.MaxTiming);
                library.SetCapacity(terminal.FireMissions.Count, terminal.MaxFireMissions);

                var page = compScreen.MissionPage;
                var start = page * MissionsPerPage;
                var lastPage = Math.Max(0, terminal.FireMissions.Count - 1) / MissionsPerPage;
                SetPageRange(library.RangeLabel, start, terminal.FireMissions.Count, MissionsPerPage);
                SetMissionRows(library.PlanRows, terminal, start, id => SendPredictedMessage(new DropshipTerminalWeaponsViewFireMissionMsg(first, id)));
                screen.TopRow.SetData(five: PageButton(first, DropshipWeaponsList.FireMissions, page, lastPage, true));
                screen.BottomRow.Five.SetData(PageButton(first, DropshipWeaponsList.FireMissions, page, lastPage, false));
                break;
            }
            case FireMissionView:
            case FireMissionEdit:
            {
                if (FindFireMission(terminal, compScreen.ViewingMissionId) is not { } mission)
                    break;

                var delete = Button("delete", FireMissionDelete) with { MissionId = mission.Id };
                var edit = compScreen.State == FireMissionEdit;
                var toggle = edit ? Button("view", FireMissionView) : Button("edit", FireMissionEdit);
                screen.TopRow.SetData(delete, Button("fire-mission", FireMissionCreate), toggle);
                if (edit)
                {
                    SetMissionEditor(first, screen, terminal, compScreen, mission);
                    break;
                }

                var weapons = new List<WeaponDisplayInfo>(_mounts.Count);
                foreach (var mount in _mounts)
                {
                    if (mount.IsWeapon && mount.Location != null)
                        weapons.Add(GetFireMissionWeapon(mission, mount));
                }

                var warning = GetPlanWarning(terminal, mission);
                screen.FireMissionView.SetData(mission, weapons, terminal.MinTiming, terminal.MaxTiming, warning);
                break;
            }
            case FireMissionDelete:
            {
                if (FindFireMission(terminal, compScreen.ViewingMissionId) is not { } mission)
                    break;

                var confirm = ButtonAction("confirm", _ => SendPredictedMessage(new DropshipTerminalWeaponsDeleteFireMissionMsg(first, mission.Id)));
                screen.TopRow.SetData(Button("cancel", FireMissionView), three: confirm with { MissionId = mission.Id });
                screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-firemission-confirm", ("name", mission.Name));
                break;
            }
            case StrikeFireMission:
            {
                var start = compScreen.StrikePage * StrikeMissionsPerPage;
                SetPageRange(screen.PlanRange, start, terminal.FireMissions.Count, StrikeMissionsPerPage);
                screen.LeftRow.One.SetData(Cancel());
                SetMissionRows(screen.PlanRows, terminal, start,
                    id => SendPredictedMessage(new DropshipTerminalWeaponsSelectFireMissionMsg(first, id)), compScreen.FireMissionId);
                break;
            }
            case StrikeVector:
                AddStrikeVectorButtons(screen.LeftRow, first, Cancel());
                break;
        }

        if (!screen.TargetPanel.Visible)
            return;

        if (screen.SignalControls.Visible)
            SetSignals(first, screen, terminal, compScreen);

        SetStrike(screen, terminal, compScreen);
    }

    private readonly record struct LoadedAmmo(EntityUid Entity, string? Type, int Rounds, int MaxRounds, int RoundsPerShot, int? FireMissionDelay);

    private readonly record struct AmmoReadout(string Type, string Rounds, string? Shots, string FullName);

    private readonly record struct WeaponMount(EntityUid Entity, NetEntity Id, string Abbreviation, DropshipWeaponPointLocation? Location,
        bool IsWeapon, int Cooldown, LoadedAmmo? Ammo, int DeployedAmmo)
    {
        public string Name => Location is { } location ? $"{Abbreviation} {(int) location}" : Abbreviation;
        public bool HasAmmo => Ammo is { RoundsPerShot: > 0 } ammo && ammo.Rounds >= ammo.RoundsPerShot;
    }

    private bool ReadMounts(DropshipTerminalWeaponsScreen first, DropshipTerminalWeaponsScreen second)
    {
        var weapons = NeedsWeapons(first) || NeedsWeapons(second);
        var equipment = first == Equip || second == Equip;
        var utilities = equipment || first == Medevac || second == Medevac;
        if (!weapons && !utilities)
            return false;

        _weaponPoints.Clear();
        _utilityPoints.Clear();
        _electronics.Clear();
        if (!_system.TryGetGridDropship(Owner, out var dropship))
        {
            var hadWeapons = _mounts.Count > 0;
            _mounts.Clear();
            return hadWeapons;
        }

        foreach (var point in dropship.Comp.AttachmentPoints)
        {
            if (utilities && EntMan.TryGetComponent(point, out DropshipUtilityPointComponent? slot))
            {
                var position = EntMan.GetComponent<TransformComponent>(point).LocalPosition;
                var id = _system.TryGetAttachmentContained(point, slot.UtilitySlotId, out var item) ? EntMan.GetNetEntity(item) : NetEntity.Invalid;
                _utilityPoints.Add((-position.Y, position.X, id));
            }

            if (equipment && EntMan.TryGetComponent(point, out DropshipElectronicSystemPointComponent? electronic) &&
                _system.TryGetAttachmentContained(point, electronic.ContainerId, out var system) &&
                EntMan.HasComponent<DropshipSpotlightComponent>(system))
                _electronics.Add(EntMan.GetNetEntity(system));

            if (weapons && EntMan.TryGetComponent(point, out DropshipWeaponPointComponent? mount) &&
                _system.TryGetAttachmentContained(point, mount.WeaponContainerSlotId, out var weapon))
                _weaponPoints.Add((mount.Location, EntMan.GetNetEntity(weapon)));
        }

        // AttachmentPoints is a HashSet so the order can differ between clients
        _utilityPoints.Sort();
        if (!weapons)
            return false;

        _weaponPoints.Sort();
        _electronics.Sort();

        var changed = false;
        var count = 0;
        foreach (var (location, id) in _weaponPoints)
        {
            var uid = EntMan.GetEntity(id);
            string abbreviation;
            var cooldown = 0;
            var deployedAmmo = 0;
            LoadedAmmo? ammo = null;
            if (EntMan.TryGetComponent(uid, out DropshipWeaponComponent? weapon))
            {
                abbreviation = weapon.Abbreviation;
                cooldown = SecondsLeft(weapon.NextFireAt);
                if (_weaponSystem.TryGetWeaponAmmo((uid, weapon), out var loaded))
                {
                    var data = loaded.Comp;
                    ammo = new LoadedAmmo(loaded.Owner, data.AmmoType, data.Rounds, data.MaxRounds, data.RoundsPerShot, data.FireMissionDelay);
                }
            }
            else if (EntMan.TryGetComponent(uid, out RMCEquipmentDeployerComponent? deployer))
            {
                abbreviation = deployer.DropShipWindowButtonText;
                if (equipment && deployer.DeployEntity is { } deployed && _equipmentDeployer.TryGetDeployedAmmo(EntMan.GetEntity(deployed), out var rounds, out _))
                    deployedAmmo = rounds.Value;
            }
            else
                continue;

            var current = new WeaponMount(uid, id, abbreviation, location, weapon != null, cooldown, ammo, deployedAmmo);
            if (count == _mounts.Count)
            {
                _mounts.Add(current);
                changed = true;
            }
            else if (_mounts[count] != current)
            {
                _mounts[count] = current;
                changed = true;
            }

            count++;
        }

        if (count < _mounts.Count)
        {
            _mounts.RemoveRange(count, _mounts.Count - count);
            changed = true;
        }

        return changed;
    }

    private DropshipWeaponsButtonData? GetWeaponButton(bool first, NetEntity? selected, int index, bool weaponsOnly = false)
    {
        if (index >= _mounts.Count)
            return null;

        var mount = _mounts[index];
        if (weaponsOnly && !mount.IsWeapon)
            return null;

        var tooltip = EntMan.GetComponent<MetaDataComponent>(mount.Entity).EntityName;
        if (!mount.IsWeapon)
        {
            var deployer = new DropshipTerminalWeaponsChooseEquipmentDeployerMsg(first, mount.Id);
            return new DropshipWeaponsButtonData(mount.Name, _ => SendPredictedMessage(deployer), mount.Id, ToolTip: tooltip);
        }

        var ammo = GetAmmoReadout(mount);
        tooltip += $"\n{ammo.FullName}\n{ammo.Rounds}";
        if (ammo.Shots != null)
            tooltip += "\n" + Loc.GetString("rmc-dropship-weapons-shots-left") + " " + ammo.Shots;

        var detail = ammo.Rounds;
        Color? detailColor = null;
        if (!mount.HasAmmo)
            detailColor = DropshipWeaponsStyle.Blocked;
        else if (mount.Cooldown > 0)
        {
            detail = Loc.GetString("rmc-dropship-weapons-seconds", ("seconds", mount.Cooldown));
            detailColor = DropshipWeaponsStyle.Warning;
        }

        var msg = new DropshipTerminalWeaponsChooseWeaponMsg(first, mount.Id);
        return new DropshipWeaponsButtonData(mount.Name, _ => SendPredictedMessage(msg), mount.Id, detail, tooltip, selected == mount.Id, DetailColor: detailColor);
    }

    private AmmoReadout GetAmmoReadout(WeaponMount mount)
    {
        if (mount.Ammo is not { } ammo)
        {
            var empty = Loc.GetString("rmc-dropship-weapons-empty");
            var weapon = EntMan.GetComponent<MetaDataComponent>(mount.Entity).EntityPrototype;
            var count = weapon != null && _ammoCapacities.TryGetValue(weapon.ID, out var capacity) && capacity > 0
                ? Loc.GetString("rmc-dropship-weapons-ammo", ("rounds", 0), ("max", capacity))
                : "-";
            return new AmmoReadout(empty, count, null, empty);
        }

        var fullName = EntMan.GetComponent<MetaDataComponent>(ammo.Entity).EntityName;
        var name = ammo.Type switch
        {
            "30mm_crate" => Loc.GetString("rmc-dropship-weapons-ammo-mp"),
            "30mm_crate_hv" => Loc.GetString("rmc-dropship-weapons-ammo-at"),
            "laser_battery" => Loc.GetString("rmc-dropship-weapons-ammo-laser"),
            _ => fullName,
        };

        var rounds = Loc.GetString("rmc-dropship-weapons-ammo", ("rounds", ammo.Rounds), ("max", ammo.MaxRounds));
        var shots = ammo.RoundsPerShot > 1 ? (ammo.Rounds / ammo.RoundsPerShot).ToString() : null;
        return new AmmoReadout(name, rounds, shots, fullName);
    }

    private TargetEnt? FindSignal(DropshipTerminalWeaponsComponent terminal, NetEntity? target)
    {
        if (target is not { } id)
            return null;

        foreach (var signal in terminal.Targets)
        {
            if (signal.Id == id)
                return signal;
        }

        foreach (var patient in terminal.Medevacs)
        {
            if (patient.Id == id)
                return patient;
        }

        return null;
    }

    private string TargetSummary(NetEntity? target, TargetEnt? signal)
    {
        if (target == null)
            return Loc.GetString("rmc-dropship-weapons-select-target");

        if (signal != null)
            return SignalCaption(signal);

        return Loc.GetString(EntMan.HasComponent<DropshipLingeringTargetComponent>(EntMan.GetEntity(target))
            ? "rmc-dropship-weapons-signal-lost"
            : "rmc-dropship-weapons-off-list");
    }

    private string SignalCaption(TargetEnt? target)
    {
        return target is { } signal
            ? Loc.GetString("rmc-dropship-weapons-signal", ("source", SourceName(signal.Source)), ("id", signal.Name))
            : "-";
    }

    private string? GetTargetStatus(TargetEnt? target, bool directFire, out Color color)
    {
        if (target?.Status == DropshipTargetStatus.CameraOnly)
        {
            color = DropshipWeaponsStyle.BodyText;
            return Loc.GetString("rmc-dropship-weapons-camera-only-target");
        }

        color = DropshipWeaponsStyle.Blocked;
        if (_weaponSystem.CasDebug)
            return null;

        return target?.Status switch
        {
            DropshipTargetStatus.OutsideArea => Loc.GetString("rmc-dropship-weapons-outside-ao"),
            DropshipTargetStatus.DirectFireBlocked when directFire => Loc.GetString("rmc-dropship-weapons-direct-blocked"),
            _ => null,
        };
    }

    private FireMissionData? FindFireMission(DropshipTerminalWeaponsComponent terminal, int? missionId)
    {
        if (missionId is not { } id)
            return null;

        foreach (var mission in terminal.FireMissions)
        {
            if (mission.Id == id)
                return mission;
        }

        return null;
    }

    private int SecondsLeft(TimeSpan? deadline)
    {
        if (deadline is not { } end || end <= _timing.CurTime)
            return 0;

        return (int) Math.Ceiling((end - _timing.CurTime).TotalSeconds);
    }

    private ActiveFireMissionComponent? GetActiveMission()
    {
        return _system.TryGetGridDropship(Owner, out var dropship) &&
               EntMan.TryGetComponent(dropship, out ActiveFireMissionComponent? active) ? active : null;
    }

    private int MissionCooldownSecondsLeft(ActiveFireMissionComponent active)
    {
        return SecondsLeft(active.StartTime + active.MissionCooldown);
    }

    private string MissionProgress(ActiveFireMissionComponent active)
    {
        var step = active.CurrentStep - 1;
        var phase = active.CurrentPhase switch
        {
            FireMissionPhase.Preparing => Loc.GetString("rmc-dropship-firemission-preparing"),
            FireMissionPhase.Firing when step > 0 => Loc.GetString("rmc-dropship-firemission-step",
                ("step", step), ("max", active.MaxSteps),
                ("position", FireMissionData.GetTileForStep(step, active.MaxSteps, active.LengthTiles)), ("length", active.LengthTiles)),
            FireMissionPhase.Cooldown => Loc.GetString("rmc-dropship-firemission-remaining", ("seconds", MissionCooldownSecondsLeft(active))),
            _ => Loc.GetString("rmc-dropship-firemission-approaching"),
        };
        return $"{active.LaunchTarget}    {Loc.GetString($"rmc-dropship-firemission-vector-{active.StrikeVector}")}    {phase}";
    }

    private void SetCamera(DropshipWeaponsScreen screen, DropshipTerminalWeaponsComponent terminal, ActiveFireMissionComponent? active, bool readoutsOnly)
    {
        if (terminal.CameraTarget is not { } target ||
            !_weaponSystem.TryGetTargetEye((Owner, terminal), target, out var eyeId) ||
            !EntMan.TryGetComponent(eyeId, out EyeComponent? eye))
        {
            if (_oldEye is { } old)
                _eyeLerping.RemoveEye(old);

            _oldEye = null;
            screen.CameraHud.Visible = false;
            screen.Viewport.Visible = false;
            screen.ScreenLabel.Visible = true;
            var status = Loc.GetString(terminal.CameraTarget != null ? "rmc-dropship-weapons-linking" : "rmc-dropship-weapons-select-target");
            if (screen.ScreenLabel.Text != status)
                screen.ScreenLabel.Text = status;

            return;
        }

        if (_oldEye is { } last && last != eyeId)
            _eyeLerping.RemoveEye(last);

        _oldEye = eyeId;
        if (!EntMan.HasComponent<LerpingEyeComponent>(eyeId))
            _eyeLerping.AddEye(eyeId);

        if (screen.Viewport.Eye != eye.Eye)
            screen.Viewport.Eye = eye.Eye;
        else if (readoutsOnly && active == null && screen.Viewport.Visible)
            return;

        screen.Viewport.Visible = true;
        screen.ScreenLabel.Visible = false;
        screen.CameraHud.Visible = true;
        var nv = terminal.NightVision ? "    " + Loc.GetString("rmc-dropship-weapons-nv") : "";
        if (active != null && active.MissionEye == target)
        {
            screen.CameraWarning.Visible = false;
            screen.CameraReadout.Text = $"{Loc.GetString("rmc-dropship-weapons-fm-short")}  {MissionProgress(active)}{nv}\n" +
                                         Loc.GetString("rmc-dropship-weapons-mission-origin", ("offset", OffsetText((Vector2i) active.Offset)));
            return;
        }

        var signal = FindSignal(terminal, EntMan.GetNetEntity(target));
        var warning = GetTargetStatus(signal, true, out var color);
        screen.CameraWarning.Text = warning;
        screen.CameraWarning.FontColorOverride = color;
        screen.CameraWarning.Visible = warning != null;
        var subject = signal == null ? Loc.GetString("rmc-dropship-weapons-signal-lost") : SignalCaption(signal);
        var readout = subject + nv;
        if (terminal.Offset != Vector2i.Zero)
            readout += "\n" + OffsetText(terminal.Offset);

        if (active is { CurrentPhase: FireMissionPhase.Preparing, WatchingTerminal: { } source } && source == Owner)
        {
            readout += "\n" + MissionProgress(active);
            if ((Vector2i) active.Offset != terminal.Offset)
                readout += "\n" + Loc.GetString("rmc-dropship-weapons-mission-origin", ("offset", OffsetText((Vector2i) active.Offset)));
        }

        screen.CameraReadout.Text = readout;
    }

    private static string OffsetText(Vector2i offset)
    {
        if (offset == Vector2i.Zero)
            return Loc.GetString("rmc-dropship-weapons-centered");

        var x = offset.X == 0 ? "" : Loc.GetString(offset.X > 0 ? "rmc-dropship-weapons-east" : "rmc-dropship-weapons-west", ("n", Math.Abs(offset.X)));
        var y = offset.Y == 0 ? "" : Loc.GetString(offset.Y > 0 ? "rmc-dropship-weapons-north" : "rmc-dropship-weapons-south", ("n", Math.Abs(offset.Y)));
        return x.Length == 0 ? y : y.Length == 0 ? x : $"{x} / {y}";
    }

    private void SetStrike(DropshipWeaponsScreen screen, DropshipTerminalWeaponsComponent terminal, Screen selection)
    {
        var hiddenTargets = terminal.HiddenTargets;
        screen.SelectedTarget.Text = SignalCaption(FindSignal(terminal, terminal.Target));
        screen.TargetHidden.Visible = terminal.Target is { } target && hiddenTargets.Contains(target);
        screen.WeaponStats.Visible = false;
        screen.MissionStats.Visible = false;
        screen.StrikeInfo.Visible = false;
        screen.FireStatus.Visible = selection.State is Target or SelectingWeapon;
        screen.LastFireStatus = null;

        if (selection.State is StrikeWeapon or StrikeFireMission)
            return;

        if (FindFireMission(terminal, selection.FireMissionId) is { } plan)
        {
            screen.StrikeInfo.Visible = true;
            screen.MissionStats.Visible = true;
            screen.StrikeType.Text = Loc.GetString("rmc-dropship-weapons-mission");
            screen.MissionName.SetMessage(plan.Name, DropshipWeaponsStyle.Green);
            screen.MissionVector.Text = Loc.GetString($"rmc-dropship-firemission-vector-{terminal.StrikeVector}");
            screen.MissionLength.Text = Loc.GetString("rmc-dropship-firemission-distance", ("count", plan.LengthTiles));
            screen.StrikeOffset.Text = OffsetText(terminal.Offset);
            var planned = plan.WeaponOffsets.Count;
            EvaluateFireMission(terminal, plan, out var mounted);
            screen.MissionShots.Text = mounted < planned
                ? Loc.GetString("rmc-dropship-firemission-mounted-shots", ("mounted", mounted), ("total", planned))
                : planned.ToString();
            screen.MissionShots.FontColorOverride = mounted == planned ? DropshipWeaponsStyle.BodyText :
                mounted == 0 ? DropshipWeaponsStyle.Blocked : DropshipWeaponsStyle.Warning;
            return;
        }

        if (selection.Weapon is not { } weaponId || _mounts.Find(m => m.Id == weaponId) is not { IsWeapon: true } mount)
            return;

        screen.StrikeInfo.Visible = true;
        screen.WeaponStats.Visible = true;
        screen.StrikeType.Text = Loc.GetString("rmc-dropship-weapons-direct");
        screen.StrikeMount.Text = mount.Name;
        screen.WeaponName.Text = EntMan.GetComponent<MetaDataComponent>(mount.Entity).EntityName;
        var ammo = GetAmmoReadout(mount);
        screen.AmmoType.Text = ammo.Type;
        screen.AmmoType.FontColorOverride = mount.Ammo == null ? DropshipWeaponsStyle.Blocked : DropshipWeaponsStyle.BodyText;
        screen.AmmoType.ToolTip = ammo.Type == ammo.FullName ? null : ammo.FullName;
        screen.AmmoRounds.Text = ammo.Rounds;
        screen.ShotsLeft.Visible = screen.ShotsLabel.Visible = ammo.Shots != null;
        screen.ShotsLeft.Text = ammo.Shots;
        screen.AmmoRounds.FontColorOverride = screen.ShotsLeft.FontColorOverride = mount.HasAmmo ? DropshipWeaponsStyle.BodyText : DropshipWeaponsStyle.Blocked;
    }

    private void SetFireStatus(bool first, DropshipWeaponsScreen screen, DropshipTerminalWeaponsComponent terminal, Screen selection, ActiveFireMissionComponent? active)
    {
        if (screen.MissionStats.Visible)
        {
            var changed = active is { CurrentPhase: not FireMissionPhase.Cooldown } && (Vector2i) active.Offset != terminal.Offset;
            screen.OriginLabel.Text = Loc.GetString(changed ? "rmc-dropship-weapons-next-origin" : "rmc-dropship-weapons-origin");
        }

        screen.ActiveRun.Visible = !screen.PlanList.Visible && active is { CurrentPhase: not FireMissionPhase.Cooldown };
        if (screen.ActiveRun.Visible && active != null)
            screen.ActiveRun.Text = $"{MissionProgress(active)}    {active.MissionName}";

        var key = selection.State == SelectingWeapon ? screen.LeftRow.One : screen.TopRow.One;
        var status = GetFireStatus(terminal, selection, active, out var toolTip);
        toolTip ??= status.Reason;
        if (screen.LastFireStatus == status && key.ToolTip == toolTip)
            return;

        screen.LastFireStatus = status;
        var (reason, color) = status;
        screen.FireStatus.SetMessage(reason ?? Loc.GetString("rmc-dropship-weapons-ready"), color);
        key.SetData(new DropshipWeaponsButtonData(Loc.GetString("rmc-dropship-weapons-fire"),
            _ => SendPredictedMessage(new DropshipTerminalWeaponsFireMsg(first)), ToolTip: toolTip, Disabled: reason != null));
    }

    private (string? Reason, Color Color) GetFireStatus(DropshipTerminalWeaponsComponent terminal, Screen selection, ActiveFireMissionComponent? active, out string? toolTip)
    {
        toolTip = null;
        if (selection.State == StrikeWeapon)
            return (Loc.GetString("rmc-dropship-weapons-choose-mount"), DropshipWeaponsStyle.BodyText);

        if (selection.State == StrikeFireMission)
            return (Loc.GetString("rmc-dropship-weapons-select-plan"), DropshipWeaponsStyle.BodyText);

        var blocked = DropshipWeaponsStyle.Blocked;
        var warning = DropshipWeaponsStyle.Warning;
        if (FindSignal(terminal, terminal.Target) is not { } target)
            return (TargetSummary(terminal.Target, null), terminal.Target == null ? DropshipWeaponsStyle.BodyText : blocked);

        var mission = FindFireMission(terminal, selection.FireMissionId);
        if (GetTargetStatus(target, mission == null, out var color) is { } targetStatus)
            return (targetStatus, color);

        if (!_system.TryGetGridDropship(Owner, out var dropship))
            return (Loc.GetString("rmc-dropship-weapons-mount-missing"), blocked);

        if (mission is { } plan)
        {
            if (active != null)
            {
                var message = active.CurrentPhase == FireMissionPhase.Cooldown
                    ? Loc.GetString("rmc-dropship-firemission-remaining", ("seconds", MissionCooldownSecondsLeft(active)))
                    : Loc.GetString("rmc-dropship-firemission-cooldown");
                return (message, warning);
            }

            if (_weaponSystem.GetFlightRestriction(dropship, false, out toolTip, terminal.MinFireMissionTravelTime) is { } restriction)
                return (restriction, warning);

            if (EvaluateFireMission(terminal, plan, out var mounted, true) is { } error)
                return (error, blocked);

            if (mounted == 0 && plan.WeaponOffsets.Count > 0)
                return (Loc.GetString("rmc-dropship-firemission-missing-mounts"), blocked);

            return (null, DropshipWeaponsStyle.Green);
        }

        if (selection.Weapon is not { } weaponId)
            return (Loc.GetString(selection.QuickMode ? "rmc-dropship-weapons-choose-mount" : "rmc-dropship-weapons-select-strike"), DropshipWeaponsStyle.BodyText);

        if (_mounts.Find(m => m.Id == weaponId) is not { IsWeapon: true } mount ||
            !EntMan.TryGetComponent(mount.Entity, out DropshipWeaponComponent? weapon))
            return (Loc.GetString("rmc-dropship-weapons-mount-missing"), blocked);

        if (!_weaponSystem.CasDebug && weapon.Skills != null && PlayerManager.LocalEntity is { } actor &&
            !EntMan.System<SkillsSystem>().HasSkills(actor, weapon.Skills))
            return (Loc.GetString("rmc-dropship-weapons-fire-not-skilled"), blocked);

        if (mount.Cooldown > 0)
            return (Loc.GetString("rmc-dropship-weapons-cooling", ("seconds", mount.Cooldown)), warning);

        if (_weaponSystem.GetFlightRestriction(dropship, weapon.FireInTransport, out toolTip) is { } flight)
            return (flight, warning);

        if (_targetSelectionLocked)
            return (Loc.GetString("rmc-dropship-firemission-cooldown"), warning);

        if (!mount.HasAmmo)
            return (GetAmmoShortage(mount), blocked);

        return (null, DropshipWeaponsStyle.Green);
    }

    private string GetAmmoShortage(WeaponMount mount)
    {
        var message = mount.Ammo is { Rounds: > 0 } ? "rmc-dropship-weapons-ammo-short" : "rmc-dropship-weapons-ammo-empty";
        return Loc.GetString(message, ("mount", mount.Name));
    }

    private void SetMissionRows(DropshipFireMissionList rows, DropshipTerminalWeaponsComponent terminal, int start, Action<int> onPressed, int? selectedId = null)
    {
        var plans = terminal.FireMissions;
        for (var slot = 0; slot < rows.PageSize; slot++)
        {
            var index = start + slot;
            if (index >= plans.Count)
            {
                rows.SetEntry(slot, null);
                continue;
            }

            var plan = plans[index];
            var key = Loc.GetString("rmc-dropship-weapons-fm-key", ("id", index + 1));
            var warning = GetPlanWarning(terminal, plan);
            var length = Loc.GetString("rmc-dropship-firemission-distance", ("count", plan.LengthTiles));
            var count = Loc.GetString("rmc-dropship-firemission-list-shots", ("count", plan.WeaponOffsets.Count));
            var button = new DropshipWeaponsButtonData(key, _ => onPressed(plan.Id), Selected: selectedId == plan.Id, MissionId: plan.Id);
            rows.SetEntry(slot, button, plan.Name, length, count, warning);
        }
    }

    private void SetMissionEditor(bool first, DropshipWeaponsScreen screen, DropshipTerminalWeaponsComponent terminal, Screen selection, FireMissionData mission)
    {
        DropshipWeaponsButtonData? Weapon(int index) => GetWeaponButton(first, selection.EditorWeapon, index, true);
        screen.RightRow.SetData(Weapon(0), Weapon(1), Weapon(2), Weapon(3));

        var editor = screen.FireMissionEdit;
        editor.SetMission(mission, terminal.MaxTiming);
        var mount = _mounts.Find(m => m.Id == selection.EditorWeapon);
        var locationOffsets = terminal.AllowedOffsets;
        if (!mount.IsWeapon || mount.Location is not { } location || !locationOffsets.TryGetValue(location, out var allowedOffsets))
        {
            editor.ShowWeaponPrompt(_mounts.Exists(m => m.IsWeapon));
            return;
        }

        var weapon = GetFireMissionWeapon(mission, mount);
        var error = GetWeaponPlanError(terminal, mission, mount, location, out _);
        editor.SetWeapon(mount.Id, weapon, terminal.MinTiming, terminal.MaxTiming, allowedOffsets, error);
    }

    private WeaponDisplayInfo GetFireMissionWeapon(FireMissionData mission, WeaponMount mount)
    {
        var info = new WeaponDisplayInfo
        {
            Name = mount.Name,
            Ammo = mount.Ammo?.Rounds ?? 0,
            MaxAmmo = mount.Ammo?.MaxRounds ?? 0,
            FireDelay = mount.Ammo?.FireMissionDelay,
        };

        foreach (var shot in mission.WeaponOffsets)
        {
            if (shot.WeaponId == mount.Id)
                info.Offsets.Add(shot);
        }

        info.AmmoConsumption = info.Offsets.Count * (mount.Ammo?.RoundsPerShot ?? 0);
        return info;
    }

    private (string Text, Color Color)? GetPlanWarning(DropshipTerminalWeaponsComponent terminal, FireMissionData mission)
    {
        if (EvaluateFireMission(terminal, mission, out var mounted) is { } error)
            return (error, DropshipWeaponsStyle.Blocked);

        if (mounted < mission.WeaponOffsets.Count)
            return (Loc.GetString("rmc-dropship-firemission-mount-missing"), mounted == 0 ? DropshipWeaponsStyle.Blocked : DropshipWeaponsStyle.Warning);

        return null;
    }

    private string? EvaluateFireMission(DropshipTerminalWeaponsComponent terminal, FireMissionData mission, out int mountedShots, bool includeHardpoint = false)
    {
        mountedShots = 0;
        string? error = null;

        foreach (var mount in _mounts)
        {
            if (!mount.IsWeapon || mount.Location is not { } location)
                continue;

            var stepError = GetWeaponPlanError(terminal, mission, mount, location, out var shots);
            mountedShots += shots;
            error ??= stepError;
            if (shots == 0 || error != null)
                continue;

            if (mount.Ammo is not { } ammo || ammo.Rounds < shots * ammo.RoundsPerShot)
                error = includeHardpoint ? GetAmmoShortage(mount) : Loc.GetString("rmc-dropship-firemission-ammo-short");
            else if (ammo.FireMissionDelay == null)
            {
                error = includeHardpoint
                    ? Loc.GetString("rmc-dropship-weapons-ammo-incompatible", ("mount", mount.Name))
                    : Loc.GetString("rmc-dropship-firemission-ammo-incompatible");
            }
        }

        return error;
    }

    private string? GetWeaponPlanError(DropshipTerminalWeaponsComponent terminal, FireMissionData mission, WeaponMount mount,
        DropshipWeaponPointLocation location, out int shots)
    {
        shots = 0;
        int? previousStep = null;
        string? error = null;
        foreach (var shot in mission.WeaponOffsets)
        {
            if (shot.WeaponId != mount.Id)
                continue;

            shots++;
            error ??= _weaponSystem.GetFireMissionStepError(terminal, location, shot, previousStep, mount.Ammo?.FireMissionDelay);
            previousStep = shot.Step;
        }

        return error;
    }

    private void SetEquipment(bool first, DropshipWeaponsScreen screen, NetEntity? selected, bool updateWeapons)
    {
        SetEquipmentKey(first, screen.LeftRow.Three, _utilityPoints.ElementAtOrDefault(0).Id);
        SetEquipmentKey(first, screen.LeftRow.Four, _utilityPoints.ElementAtOrDefault(1).Id);
        SetEquipmentKey(first, screen.LeftRow.Five, _utilityPoints.ElementAtOrDefault(2).Id);
        SetEquipmentKey(first, screen.RightRow.Three, _electronics.ElementAtOrDefault(0));
        SetEquipmentKey(first, screen.RightRow.Four, _electronics.ElementAtOrDefault(1));
        if (!updateWeapons)
            return;

        screen.LeftRow.One.SetData(GetWeaponButton(first, selected, 0));
        screen.LeftRow.Two.SetData(GetWeaponButton(first, selected, 1));
        screen.RightRow.One.SetData(GetWeaponButton(first, selected, 2));
        screen.RightRow.Two.SetData(GetWeaponButton(first, selected, 3));

        screen.ReadoutTitle.Text = Loc.GetString("rmc-dropship-weapons-equipment");
        var list = screen.EquipmentList;
        while (list.ChildCount < _mounts.Count)
        {
            list.AddChild(new DropshipEquipmentEntry());
        }

        for (var i = 0; i < list.ChildCount; i++)
        {
            var row = (DropshipEquipmentEntry) list.GetChild(i);
            row.Visible = i < _mounts.Count;
            if (!row.Visible)
                continue;

            var mount = _mounts[i];
            row.Hardpoint.Text = mount.Name;
            row.EquipmentName.Text = EntMan.GetComponent<MetaDataComponent>(mount.Entity).EntityName;
            if (mount.IsWeapon)
            {
                var ammo = GetAmmoReadout(mount);
                row.AmmoType.Text = ammo.Type;
                row.Rounds.Text = ammo.Rounds;
                row.Rounds.FontColorOverride = mount.HasAmmo ? DropshipWeaponsStyle.BodyText : DropshipWeaponsStyle.Blocked;
                continue;
            }

            var rounds = mount.DeployedAmmo;
            row.AmmoType.Text = null;
            row.Rounds.Text = Loc.GetString("rmc-dropship-weapons-round-count", ("rounds", rounds));
            row.Rounds.FontColorOverride = rounds > 0 ? DropshipWeaponsStyle.BodyText : DropshipWeaponsStyle.Blocked;
        }
    }

    private void SetEquipmentKey(bool first, DropshipWeaponsButton key, NetEntity id)
    {
        if (!id.Valid)
        {
            if (key.BoundEntity != null)
                key.SetData(null);

            return;
        }

        if (key.BoundEntity == id)
            return;

        var item = EntMan.GetEntity(id);
        if (EntMan.HasComponent<MedevacComponent>(item))
            key.SetData(ButtonAction("medevac", _ => SendPredictedMessage(new DropshipTerminalWeaponsChooseMedevacMsg(first)), id));
        else if (EntMan.HasComponent<RMCFultonComponent>(item))
            key.SetData(ButtonAction("fulton", _ => SendPredictedMessage(new DropshipTerminalWeaponsChooseFultonMsg(first)), id));
        else if (EntMan.HasComponent<RMCParaDropComponent>(item))
            key.SetData(ButtonAction("paradrop", _ => SendPredictedMessage(new DropshipTerminalWeaponsChooseParaDropMsg(first)), id));
        else if (EntMan.HasComponent<RMCOrbitalDeployerComponent>(item))
            key.SetData(ButtonAction("launch-bay", _ => SendPredictedMessage(new DropshipTerminalWeaponsChooseLaunchBayMsg(first, id)), id));
        else if (EntMan.HasComponent<DropshipSpotlightComponent>(item))
            key.SetData(ButtonAction("spotlight", _ => SendPredictedMessage(new DropshipTerminalWeaponsChooseSpotlightMsg(first, id)), id));
        else if (EntMan.TryGetComponent(item, out RMCEquipmentDeployerComponent? deployer))
        {
            key.SetData(new DropshipWeaponsButtonData(deployer.DropShipWindowButtonText,
                _ => SendPredictedMessage(new DropshipTerminalWeaponsChooseEquipmentDeployerMsg(first, id)), id));
        }
        else
            key.SetData(null);
    }

    private void SetUtilityTargets(bool first, DropshipWeaponsScreen screen, Screen selection, DropshipTerminalWeaponsComponent terminal)
    {
        var medevac = selection.State == Medevac;
        var targets = medevac ? terminal.Medevacs : terminal.Fultons;
        var page = medevac ? selection.MedevacPage : selection.FultonPage;
        var start = page * TargetsPerPage;
        var selected = terminal.Target;
        screen.ReadoutTitle.Text = Loc.GetString(medevac ? "rmc-dropship-medevac-system-screen-text" : "rmc-dropship-fulton-system-screen-text");
        screen.RecoveryGrid.Visible = targets.Count > 0;
        screen.RecoveryPrompt.Visible = !medevac && targets.Count > 0;
        screen.HoistStatus.Visible = medevac;

        screen.RecoveryRange.Visible = targets.Count == 0 || targets.Count > TargetsPerPage;
        if (screen.RecoveryRange.Visible)
            screen.RecoveryRange.Text = targets.Count == 0 ? Loc.GetString("rmc-dropship-weapons-none") : PageRange(start, targets.Count, TargetsPerPage);

        DropshipWeaponsButtonData? Entry(int slot)
        {
            var index = start + slot;
            if (index >= targets.Count)
            {
                screen.SetRecoveryTarget(slot);
                return null;
            }

            var entry = targets[index];
            var number = (index + 1).ToString();
            var active = medevac && selected == entry.Id;
            screen.SetRecoveryTarget(slot, number, entry.Name, active);
            return new DropshipWeaponsButtonData(number, _ =>
            {
                if (medevac)
                    SendPredictedMessage(new DropshipTerminalWeaponsMedevacSelectMsg(entry.Id));
                else
                    SendPredictedMessage(new DropshipTerminalWeaponsFultonSelectMsg(entry.Id));
            }, entry.Id, ToolTip: entry.Name, Selected: active, Disabled: medevac && _targetSelectionLocked);
        }

        screen.LeftRow.SetData(Entry(0), Entry(1), Entry(2), Entry(3), Entry(4));

        var list = medevac ? DropshipWeaponsList.Medevac : DropshipWeaponsList.Fulton;
        var lastPage = Math.Max(0, targets.Count - 1) / TargetsPerPage;
        screen.RightRow.SetData(PageButton(first, list, page, lastPage, true), five: PageButton(first, list, page, lastPage, false));
    }

    private void SetMedevacStatus(DropshipWeaponsScreen screen, int page, DropshipTerminalWeaponsComponent terminal)
    {
        _hoisting.Clear();
        var ready = false;
        var modules = screen.HoistModules;
        while (modules.ChildCount < _utilityPoints.Count)
        {
            modules.AddChild(new DropshipMedevacEntry(modules.ChildCount + 1));
        }

        for (var i = 0; i < modules.ChildCount; i++)
        {
            var row = (DropshipMedevacEntry) modules.GetChild(i);
            if (!_utilityPoints.TryGetValue(i, out var point) ||
                !EntMan.TryGetEntity(point.Id, out var item) ||
                !EntMan.TryGetComponent(item, out MedevacComponent? medevac) ||
                !EntMan.TryGetComponent(item, out DropshipUtilityComponent? utility))
            {
                row.Visible = false;
                continue;
            }

            row.Visible = true;
            var seconds = SecondsLeft(utility.NextActivateAt);
            row.SetStatus(medevac.Target != null, seconds);
            if (medevac.Target is { } target)
                _hoisting.Add(target);
            else if (seconds == 0)
                ready = true;
        }

        var stretchers = terminal.Medevacs;
        var start = page * TargetsPerPage;
        for (var slot = 0; slot < TargetsPerPage && start + slot < stretchers.Count; slot++)
        {
            screen.SetHoisting(slot, _hoisting.Contains(stretchers[start + slot].Id));
        }

        screen.HoistWarning.Visible = ready && !_weaponSystem.CasDebug && terminal.Target is { } selected && !_hoisting.Contains(selected) &&
            _system.TryGetGridDropship(Owner, out var dropship) && !_system.IsInFlight(dropship.AsNullable()) &&
            EntMan.TryGetEntity(selected, out var stretcher) && EntMan.HasComponent<MedevacStretcherComponent>(stretcher) &&
            EntMan.TryGetComponent(stretcher, out StrapComponent? strap) && strap.BuckledEntities.Count > 0;
    }

    private void SetUtility(bool first, DropshipWeaponsScreen screen, Screen selection, DropshipTerminalWeaponsComponent terminal)
    {
        var system = EntityUid.Invalid;
        var point = EntityUid.Invalid;
        if (selection.State != Paradrop && !_weaponSystem.TryGetMountedSystem(Owner, selection.System, out system, out point))
        {
            screen.ReadoutPanel.Visible = false;
            screen.ScreenLabel.Visible = true;
            screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-weapons-system-missing");
            screen.LeftRow.SetData();
            return;
        }

        var key = screen.LeftRow.One;
        screen.ScreenLabel.Visible = selection.State is Spotlight or Paradrop;
        screen.ReadoutPanel.Visible = !screen.ScreenLabel.Visible;
        switch (selection.State)
        {
            case Paradrop:
            {
                string? targetId = null;
                if (_system.TryGetGridDropship(Owner, out var dropship) &&
                    EntMan.TryGetComponent(dropship, out ActiveParaDropComponent? activeParaDrop) &&
                    activeParaDrop.DropTarget is { } locked)
                {
                    targetId = FindSignal(terminal, EntMan.GetNetEntity(locked))?.Name ?? Loc.GetString("rmc-dropship-weapons-off-list");
                }

                var status = targetId == null
                    ? Loc.GetString("rmc-dropship-paradrop-target-screen-target-none")
                    : Loc.GetString("rmc-dropship-paradrop-target-screen-target-targeting", ("dropTarget", targetId));
                var title = Loc.GetString("rmc-dropship-paradrop-target-screen-text", ("hasTarget", status));
                var signal = FindSignal(terminal, terminal.Target);
                var target = Loc.GetString("rmc-dropship-weapons-target-summary", ("signal", TargetSummary(terminal.Target, signal)));
                screen.ScreenLabel.Text = $"{title}\n\n{target}";

                var select = targetId == null;
                var action = select ? "lock" : "clear";
                if (key.BoundAction != action)
                    key.SetData(ButtonAction(action, _ => SendPredictedMessage(new DropShipTerminalWeaponsParaDropTargetSelectMsg(select))));

                break;
            }
            case Spotlight:
            {
                if (!EntMan.TryGetComponent(system, out DropshipSpotlightComponent? spotlight))
                {
                    screen.LeftRow.SetData();
                    break;
                }

                screen.ScreenLabel.Text = EntMan.GetComponent<MetaDataComponent>(system).EntityName;

                var enable = !spotlight.Enabled;
                var action = enable ? "enable" : "disable";
                if (key.BoundAction != action)
                    key.SetData(ButtonAction(action, _ => SendPredictedMessage(new DropShipTerminalWeaponsSpotlightToggleMsg(first, enable))));

                break;
            }
            case EquipmentDeployer:
            {
                if (!EntMan.TryGetComponent(system, out RMCEquipmentDeployerComponent? equipmentDeployer))
                {
                    screen.LeftRow.SetData();
                    break;
                }

                screen.ReadoutTitle.Text = EntMan.GetComponent<MetaDataComponent>(system).EntityName.ToUpperInvariant();
                var condition = "rmc-dropship-equipment-destroyed";
                string? ammo = null;
                if (EntMan.GetEntity(equipmentDeployer.DeployEntity) is { } deployed && !EntMan.Deleted(deployed))
                {
                    condition = _equipmentDeployer.TryGetDeployedDamage(deployed, out _)
                        ? "rmc-dropship-equipment-damaged"
                        : "rmc-dropship-equipment-operational";

                    if (_equipmentDeployer.TryGetDeployedAmmo(deployed, out var rounds, out var capacity))
                        ammo = Loc.GetString("rmc-dropship-equipment-ammo-count", ("current", rounds.Value), ("max", capacity.Value));
                }

                screen.DeployerCondition.Text = Loc.GetString(condition);
                screen.DeployerAmmoLabel.Visible = screen.DeployerAmmo.Visible = ammo != null;
                screen.DeployerAmmo.Text = ammo;
                screen.DeployerStatus.Text = Loc.GetString(equipmentDeployer.IsDeployed ? "rmc-dropship-equipment-deployed" : "rmc-dropship-equipment-undeployed");
                screen.DeployerAutoDeploy.Text = Loc.GetString(equipmentDeployer.AutoDeploy ? "rmc-dropship-equipment-enabled" : "rmc-dropship-equipment-disabled");

                var deploy = !equipmentDeployer.IsDeployed;
                var action = deploy ? "deploy" : "retract";
                if (key.BoundAction != action)
                    key.SetData(ButtonAction(action, _ => SendPredictedMessage(new DropShipTerminalWeaponsEquipmentDeployToggleMsg(first, deploy))));

                var autoDeploy = !equipmentDeployer.AutoDeploy;
                var autoAction = autoDeploy ? "auto-deploy" : "disable";
                if (screen.LeftRow.Two.BoundAction != autoAction)
                {
                    screen.LeftRow.Two.SetData(ButtonAction(autoAction,
                        _ => SendPredictedMessage(new DropShipTerminalWeaponsEquipmentAutoDeployToggleMsg(first, autoDeploy))));
                }

                break;
            }
            case Launch:
            {
                var signal = FindSignal(terminal, terminal.Target);
                screen.ReadoutTitle.Text = Loc.GetString("rmc-dropship-launch-bay-screen-text");
                screen.LaunchTarget.Text = TargetSummary(terminal.Target, signal);

                string? loaded = null;
                string? ammo = null;
                if (EntMan.TryGetComponent(system, out RMCOrbitalDeployerComponent? deployer) &&
                    _container.TryGetContainer(point, deployer.DeployableContainerSlotId, out var container))
                {
                    var disabled = signal is null or { Source: DropshipTargetSource.Medevac };
                    if (key.BoundAction != "launch" || key.BoundEntity != signal?.Id || key.Disabled != disabled)
                    {
                        var launch = ButtonAction("launch", _ => SendPredictedMessage(new DropShipTerminalWeaponsLaunchOrdnanceMsg(first)), signal?.Id);
                        key.SetData(launch with { Disabled = disabled });
                    }

                    if (container.ContainedEntities is [var payload, ..] && EntMan.TryGetComponent(payload, out RMCOrbitalDeployableComponent? deployable))
                    {
                        loaded = EntMan.GetComponent<MetaDataComponent>(payload).EntityName;
                        ammo = Loc.GetString("rmc-dropship-equipment-ammo-count", ("current", deployable.RemainingDeployCount), ("max", deployable.MaxDeployCount));
                    }
                }
                else
                    screen.LeftRow.SetData();

                screen.LaunchLoadLabel.Visible = screen.LaunchLoad.Visible = loaded != null;
                screen.LaunchAmmoLabel.Visible = screen.LaunchAmmo.Visible = ammo != null;
                screen.LaunchLoad.Text = loaded;
                screen.LaunchAmmo.Text = ammo;
                break;
            }
        }
    }

    private string SourceName(DropshipTargetSource source)
    {
        return Loc.GetString(source switch
        {
            DropshipTargetSource.Laser => "rmc-dropship-weapons-laser",
            DropshipTargetSource.Flare => "rmc-dropship-weapons-flare",
            DropshipTargetSource.Jima => "rmc-dropship-weapons-jima",
            DropshipTargetSource.Medevac => "rmc-dropship-weapons-medevac",
            DropshipTargetSource.Fulton => "rmc-dropship-weapons-fulton",
            _ => "rmc-dropship-weapons-other",
        });
    }

    private void SetFilterButton(Button button, string name, int count, bool selected)
    {
        var text = $"{name}  {count}";
        if (button.Text != text)
            button.Text = text;

        DropshipWeaponsStyle.UpdateScreenButton(button, selected);
    }

    private static string PageRange(int start, int count, int capacity)
    {
        return Loc.GetString("rmc-dropship-weapons-range", ("start", start + 1), ("end", Math.Min(start + capacity, count)), ("count", count));
    }

    private void SetPageRange(Label label, int start, int count, int capacity, bool signals = false)
    {
        label.Visible = count == 0 || count > capacity;
        if (count == 0)
            label.Text = Loc.GetString(signals ? "rmc-dropship-weapons-no-matches" : "rmc-dropship-weapons-none");
        else if (label.Visible)
        {
            var prefix = Loc.GetString(signals ? "rmc-dropship-weapons-target-short" : "rmc-dropship-weapons-fm-short");
            label.Text = $"{prefix}  {PageRange(start, count, capacity)}";
        }
    }

    private DropshipWeaponsButtonData? PageButton(bool first, DropshipWeaponsList list, int page, int lastPage, bool previous, string? detail = null)
    {
        if (previous ? page <= 0 : page >= lastPage)
            return null;

        var text = Loc.GetString(previous ? "rmc-dropship-weapons-previous" : "rmc-dropship-weapons-next");
        var next = previous ? page - 1 : page + 1;
        return new DropshipWeaponsButtonData(text, _ => SendPredictedMessage(new DropshipTerminalWeaponsSetPageMsg(first, list, next)), Detail: detail);
    }

    private void SetSignals(bool first, DropshipWeaponsScreen screen, DropshipTerminalWeaponsComponent terminal, Screen selection)
    {
        screen.TargetTitle.Text = Loc.GetString(selection.State switch
        {
            Strike => "rmc-dropship-weapons-choose-strike",
            StrikeWeapon => "rmc-dropship-weapons-choose-mount",
            StrikeFireMission => "rmc-dropship-weapons-choose-plan",
            StrikeVector => "rmc-dropship-weapons-choose-vector",
            _ => "rmc-dropship-weapons-acquisition",
        });

        screen.FindId.Text = selection.Search ?? string.Empty;
        screen.ClearSearch.Disabled = selection.Search == null;
        DropshipWeaponsStyle.UpdateScreenButton(screen.ClearSearch);

        var search = SharedDropshipWeaponSystem.NormalizeSearch(selection.Search);
        var showHidden = selection.ShowHidden && search == null;
        var showSources = search == null && !selection.ShowHidden;
        var page = selection.Search == null ? selection.TargetPage : selection.SearchPage;
        var start = page * TargetsPerPage;
        var lasers = 0;
        var flares = 0;
        var flags = 0;
        var count = 0;
        var hiddenTargets = terminal.HiddenTargets;
        var unreadTargets = terminal.UnreadTargets;
        var unreadCount = 0;
        int? firstUnreadPage = null;
        NetEntity? selected = null;
        _visibleTargets.Clear();
        foreach (var target in terminal.Targets)
        {
            if (target.Id == terminal.Target)
                selected = target.Id;

            var hidden = hiddenTargets.Contains(target.Id);
            if (!hidden)
            {
                switch (target.Source)
                {
                    case DropshipTargetSource.Laser:
                        lasers++;
                        break;
                    case DropshipTargetSource.Flare:
                        flares++;
                        break;
                    case DropshipTargetSource.Jima:
                        flags++;
                        break;
                }
            }

            if (!SharedDropshipWeaponSystem.MatchesTarget(target, selection, search, hidden))
                continue;

            if (count >= start && _visibleTargets.Count < TargetsPerPage)
                _visibleTargets.Add(target);
            else if (unreadTargets.Contains(target.Id))
            {
                firstUnreadPage ??= count / TargetsPerPage;
                unreadCount++;
            }

            count++;
        }

        var visible = terminal.Targets.Count - hiddenTargets.Count;
        SetFilterButton(screen.AllSignals, Loc.GetString("rmc-dropship-weapons-all"), visible, showSources && selection.Filter == null);
        SetFilterButton(screen.Lasers, SourceName(DropshipTargetSource.Laser), lasers, showSources && selection.Filter == DropshipTargetSource.Laser);
        SetFilterButton(screen.Flares, SourceName(DropshipTargetSource.Flare), flares, showSources && selection.Filter == DropshipTargetSource.Flare);
        SetFilterButton(screen.Flags, SourceName(DropshipTargetSource.Jima), flags, showSources && selection.Filter == DropshipTargetSource.Jima);

        if (showHidden)
        {
            var title = Loc.GetString("rmc-dropship-weapons-hidden-signals");
            screen.TargetRange.Visible = true;
            screen.TargetRange.Text = count > TargetsPerPage ? $"{title}  {PageRange(start, count, TargetsPerPage)}" : title;
        }
        else
            SetPageRange(screen.TargetRange, start, count, TargetsPerPage, true);

        var lastTargetPage = Math.Max(0, count - 1) / TargetsPerPage;
        screen.SignalJumpPage = firstUnreadPage ?? lastTargetPage;
        screen.JumpToSignals.Visible = page != screen.SignalJumpPage;
        screen.JumpToSignals.Text = unreadCount > 0
            ? Loc.GetString("rmc-dropship-weapons-new", ("count", unreadCount))
            : Loc.GetString("rmc-dropship-weapons-latest");

        if (selected is { } id)
        {
            var hide = !hiddenTargets.Contains(id);
            var button = ButtonAction(hide ? "hide" : "restore", _ => SendPredictedMessage(new DropshipTerminalWeaponsHideTargetMsg(id, hide)), id);
            screen.BottomRow.Three.SetData(button with { Disabled = _targetSelectionLocked });
        }

        var hiddenButton = ButtonAction("hidden", _ => SendPredictedMessage(new DropshipTerminalWeaponsFilterMsg(first, selection.Filter, showHidden: !showHidden)));
        var hasHidden = hiddenTargets.Count > 0;
        screen.BottomRow.Four.SetData(hiddenButton with
        {
            Detail = hiddenTargets.Count.ToString(),
            DetailColor = hasHidden ? null : DropshipWeaponsStyle.KeyDisabledText,
            Disabled = !hasHidden,
            Selected = showHidden,
        });

        var direct = selection.State == StrikeWeapon || selection.State != StrikeFireMission && selection.FireMissionId == null;
        DropshipWeaponsButtonData? TargetButton(int index)
        {
            if (!_visibleTargets.TryGetValue(index, out var entry))
                return null;

            var status = GetTargetStatus(entry, direct, out var color);
            var tip = status;
            var hidden = hiddenTargets.Contains(entry.Id);
            if (hidden && search != null)
            {
                var hiddenLabel = Loc.GetString("rmc-dropship-weapons-hidden");
                tip = status == null ? hiddenLabel : $"{status}\n{hiddenLabel}";
            }

            return new DropshipWeaponsButtonData(entry.Name, _ => SendPredictedMessage(new DropshipTerminalWeaponsTargetsSelectMsg(entry.Id)),
                entry.Id, SourceName(entry.Source), tip, terminal.Target == entry.Id, _targetSelectionLocked,
                DetailColor: status != null ? color : null,
                OnRightClick: () => SendPredictedMessage(new DropshipTerminalWeaponsHideTargetMsg(entry.Id, !hidden)));
        }

        screen.RightRow.SetData(TargetButton(0), TargetButton(1), TargetButton(2), TargetButton(3), TargetButton(4));
        var pickingMission = selection.State == StrikeFireMission;
        var labelArrows = pickingMission && count > TargetsPerPage && terminal.FireMissions.Count > StrikeMissionsPerPage;
        var targetLabel = labelArrows ? Loc.GetString("rmc-dropship-weapons-target-short") : null;
        screen.TopRow.Five.SetData(PageButton(first, DropshipWeaponsList.Targets, page, lastTargetPage, true, targetLabel));
        screen.BottomRow.Five.SetData(PageButton(first, DropshipWeaponsList.Targets, page, lastTargetPage, false, targetLabel));
        if (!pickingMission)
            return;

        var lastPage = Math.Max(0, terminal.FireMissions.Count - 1) / StrikeMissionsPerPage;
        var missionLabel = labelArrows ? Loc.GetString("rmc-dropship-weapons-fm-short") : null;
        screen.TopRow.Two.SetData(PageButton(first, DropshipWeaponsList.StrikeMissions, selection.StrikePage, lastPage, true, missionLabel));
        screen.BottomRow.Two.SetData(PageButton(first, DropshipWeaponsList.StrikeMissions, selection.StrikePage, lastPage, false, missionLabel));
    }

    private TacticalMapView CreateEmbeddedTacMap()
    {
        var view = new TacticalMapView();
        view.Configure(false, false, _tacticalMapSystem.LineLimit, _tacticalMapSystem.LabelMaxLength);

        var binder = new TacticalMapViewBinder(view, Owner, null);
        _embeddedTacMapBinders.Add(binder);
        binder.Refresh(true);
        return view;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var binder in _embeddedTacMapBinders)
            {
                binder.Dispose();
            }

            _embeddedTacMapBinders.Clear();

            _embeddedTacMapScreen1?.Dispose();
            _embeddedTacMapScreen1 = null;

            _embeddedTacMapScreen2?.Dispose();
            _embeddedTacMapScreen2 = null;

            if (_oldEye != null)
                _eyeLerping.RemoveEye(_oldEye.Value);
        }

        base.Dispose(disposing);
    }

    private void AddStrikeVectorButtons(DropshipWeaponsButtonRow row, bool first, DropshipWeaponsButtonData cancel)
    {
        var north = new DropshipWeaponsButtonData(Loc.GetString("rmc-dropship-firemission-vector-North"),
            _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsSelectStrikeVectorMsg(first, Direction.North)));

        var east = new DropshipWeaponsButtonData(Loc.GetString("rmc-dropship-firemission-vector-East"),
            _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsSelectStrikeVectorMsg(first, Direction.East)));

        var south = new DropshipWeaponsButtonData(Loc.GetString("rmc-dropship-firemission-vector-South"),
            _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsSelectStrikeVectorMsg(first, Direction.South)));

        var west = new DropshipWeaponsButtonData(Loc.GetString("rmc-dropship-firemission-vector-West"),
            _ =>
            SendPredictedMessage(new DropshipTerminalWeaponsSelectStrikeVectorMsg(first, Direction.West)));

        row.SetData(cancel, north, east, south, west);
    }
}
