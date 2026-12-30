using System.Linq;
using System.Text;
using Content.Client._RMC14.Dropship.Weapon.FireMission;
using Content.Client._RMC14.TacticalMap;
using Content.Client._RMC14.TacticalMap.UI;
using Content.Client._RMC14.UserInterface;
using Content.Client.Eye;
using Content.Client.UserInterface.ControlExtensions;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.ElectronicSystem;
using Content.Shared._RMC14.Dropship.Fabricator;
using Content.Shared._RMC14.Dropship.FireMission;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Utility.Systems;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.ParaDrop;
using Content.Shared._RMC14.PayloadDeployment.Components;
using Content.Shared._RMC14.TacticalMap;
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
public sealed class DropshipWeaponsBui : RMCPopOutBui<DropshipWeaponsWindow>
{
    [Dependency] private readonly IComponentFactory _compFactory = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private readonly ContainerSystem _container;
    private readonly SharedRMCEquipmentDeployerSystem _equipmentDeployer;
    private readonly EyeLerpingSystem _eyeLerping;
    private readonly DropshipSystem _system;
    private readonly DropshipWeaponSystem _weaponSystem;
    private readonly TacticalMapSystem _tacticalMapSystem;

    private readonly Dictionary<EntProtoId<DropshipWeaponComponent>, int> _ammoCapacities = new();
    private readonly List<(DropshipWeaponPointLocation? Location, NetEntity Id)> _weaponPoints = new(4);
    private readonly List<WeaponMount> _mounts = new(4);
    private readonly List<TargetEnt> _visibleTargets = new(TargetsPerPage);
    private EntityUid? _oldEye;
    private TacticalMapView? _embeddedTacMapScreen1;
    private TacticalMapView? _embeddedTacMapScreen2;
    private readonly List<TacticalMapViewBinder> _embeddedTacMapBinders = new();

    protected override DropshipWeaponsWindow? Window { get; set; }

    public DropshipWeaponsBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _container = EntMan.System<ContainerSystem>();
        _eyeLerping = EntMan.System<EyeLerpingSystem>();
        _system = EntMan.System<DropshipSystem>();
        _weaponSystem = EntMan.System<DropshipWeaponSystem>();
        _tacticalMapSystem = EntMan.System<TacticalMapSystem>();
        _equipmentDeployer = EntMan.System<SharedRMCEquipmentDeployerSystem>();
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

            screen.FireMissionCreate.LengthPicker.OnItemSelected += args => args.Button.SelectId(args.Id);
            screen.FireMissionCreate.FireMissionNameEntered += name =>
                SendPredictedMessage(new DropshipTerminalWeaponsCreateFireMissionMsg(first, name, screen.FireMissionCreate.LengthPicker.SelectedId));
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
        var changed = (NeedsWeapons(first.State) || NeedsWeapons(second.State)) && ReadWeaponMounts();
        var hovered = Window.Panel.UserInterfaceManager.CurrentlyHovered as DropshipWeaponsButton;
        var oldToolTip = hovered?.ToolTip;

        UpdateScreen(true, Window.ScreenOne, first);
        UpdateScreen(false, Window.ScreenTwo, second);

        if (hovered != null && hovered.ToolTip != oldToolTip)
            hovered.HideTooltip();

        if (!readoutsOnly)
            RefreshButtons();

        void UpdateScreen(bool firstScreen, DropshipWeaponsScreen screen, Screen selection)
        {
            if (!readoutsOnly || changed && NeedsWeapons(selection.State))
                SetScreen(firstScreen, selection, terminal);
            else if (screen.TargetPanel.Visible)
                SetFireStatus(firstScreen, screen, terminal, selection);
        }
    }

    private bool NeedsWeapons(DropshipTerminalWeaponsScreen screen)
    {
        return screen is Equip or Target or SelectingWeapon or Strike or StrikeWeapon or StrikeFireMission or StrikeVector
            or FireMissionCreate or FireMissionView or FireMissionEdit;
    }

    private void RefreshButtons()
    {
        if (Window == null)
            return;

        foreach (var offsetButton in Window.Panel.GetControlOfType<DropshipFireMissionOffsetButton>())
        {
            offsetButton.Refresh();
        }
    }

    private void SetScreen(bool first, Screen compScreen, DropshipTerminalWeaponsComponent terminal)
    {
        if (Window == null)
            return;

        var screen = first ? Window.ScreenOne : Window.ScreenTwo;

        screen.ScreenGlow.Visible = compScreen.State is not (Cams or TacMap);
        screen.SignalControls.Visible = SharedDropshipWeaponSystem.ShowsSignals(compScreen.State);
        screen.TargetPanel.Visible = screen.SignalControls.Visible || compScreen.State == SelectingWeapon;
        screen.Viewport.RemoveAllChildren();
        screen.Viewport.Visible = false;
        screen.FireMissionCreate.Visible = false;
        screen.FireMissionView.Visible = false;
        screen.FireMissionEdit.Visible = false;

        static DropshipWeaponsButtonData ButtonAction(string suffix, Action<ButtonEventArgs> onPressed)
        {
            return new DropshipWeaponsButtonData(Loc.GetString($"rmc-dropship-weapons-{suffix}"), onPressed);
        }

        DropshipWeaponsButtonData Button(string suffix, DropshipTerminalWeaponsScreen change)
        {
            var msg = new DropshipTerminalWeaponsChangeScreenMsg(first, change);
            void OnPressed(ButtonEventArgs _) => SendPredictedMessage(msg);
            return ButtonAction(suffix, OnPressed);
        }

        void AddButtons(
            Func<NetEntity, BoundUserInterfaceMessage> selectMsg,
            DropshipWeaponsList list,
            DropshipWeaponsButtonRow row,
            List<TargetEnt> targets,
            int page,
            out DropshipWeaponsButtonData? previous,
            out DropshipWeaponsButtonData? next)
        {
            previous = default;
            next = default;

            var firstTarget = page * TargetsPerPage;

            DropshipWeaponsButtonData? GetTargetData(int index)
            {
                if (!targets.TryGetValue(index, out var target))
                    return null;

                var msg = selectMsg(target.Id);
                return new DropshipWeaponsButtonData(target.Name, _ => SendPredictedMessage(msg), target.Id, Selected: terminal.Target == target.Id);
            }

            if (firstTarget > 0)
                previous = ButtonAction("previous", _ => SendPredictedMessage(new DropshipTerminalWeaponsSetPageMsg(first, list, page - 1)));

            if (firstTarget + 4 < targets.Count - 1)
                next = ButtonAction("next", _ => SendPredictedMessage(new DropshipTerminalWeaponsSetPageMsg(first, list, page + 1)));

            var one = GetTargetData(firstTarget);
            var two = GetTargetData(firstTarget + 1);
            var three = GetTargetData(firstTarget + 2);
            var four = GetTargetData(firstTarget + 3);
            var five = GetTargetData(firstTarget + 4);
            row.SetData(one, two, three, four, five);
        }

        var equip = Button("equip", Equip);
        var exit = ButtonAction("exit", _ => SendPredictedMessage(new DropshipTerminalWeaponsExitMsg(first)));
        var target = Button("target", Target);
        var cams = Button("cams", Cams);
        var tacMap = Button("maps", TacMap);
        var strike = Button("strike", Strike);
        var quick = ButtonAction("quick",
            _ => SendPredictedMessage(new DropshipTerminalWeaponsQuickModeMsg(first, !compScreen.QuickMode))) with { Selected = compScreen.QuickMode };
        var nightVisionOn = ButtonAction("night-vision-on",
            _ => SendPredictedMessage(new DropshipTerminalWeaponsNightVisionMsg(true))) with { Selected = terminal.NightVision };
        var nightVisionOff = ButtonAction("night-vision-off",
            _ => SendPredictedMessage(new DropshipTerminalWeaponsNightVisionMsg(false))) with { Selected = !terminal.NightVision };
        var cancel = ButtonAction("cancel", _ => SendPredictedMessage(new DropshipTerminalWeaponsCancelMsg(first)));
        var weapon = Button("weapon", StrikeWeapon);
        var paraDropTarget = ButtonAction("lock",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsParaDropTargetSelectMsg(true)));
        var paraDropUnTarget = ButtonAction("clear",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsParaDropTargetSelectMsg(false)));
        var spotlightToggleOn = ButtonAction("enable",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsSpotlightToggleMsg(first, true)));
        var spotlightToggleOff = ButtonAction("disable",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsSpotlightToggleMsg(first, false)));
        var equipmentDeploy = ButtonAction("deploy",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsEquipmentDeployToggleMsg(first, true)));
        var equipmentRetract = ButtonAction("retract",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsEquipmentDeployToggleMsg(first, false)));
        var equipmentAutoDeployOn = ButtonAction("auto-deploy",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsEquipmentAutoDeployToggleMsg(first, true)));
        var equipmentAutoDeployOff = ButtonAction("auto-deploy",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsEquipmentAutoDeployToggleMsg(first, false)));
        var launch = ButtonAction("fire",
            _ => SendPredictedMessage(new DropShipTerminalWeaponsLaunchOrdnanceMsg(first)));
        var firemissionCreate = Button("fire-mission", FireMissionCreate);
        var firemissionView = Button("view", FireMissionView);
        var firemissionEdit = Button("edit", FireMissionEdit);
        DropshipWeaponsButtonData? firemissionDelete = compScreen.ViewingMissionId is { } missionId
            ? ButtonAction("delete", _ => SendPredictedMessage(new DropshipTerminalWeaponsDeleteFireMissionMsg(first, missionId)))
            : null;
        var firemission = Button("fire-mission", StrikeFireMission);
        var strikeVector = Button("vector", StrikeVector);

        DropshipWeaponsButtonData? Weapon(int index) => GetWeaponButton(first, compScreen.Weapon, index);

        void SetQuickTargetControls()
        {
            screen.TopRow.SetData(two: quick);
            screen.LeftRow.SetData(Weapon(0), Weapon(1), Weapon(2), Weapon(3));
            screen.BottomRow.SetData(exit);
        }

        screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-weapons-main-screen-text");
        screen.ScreenLabel.VerticalAlignment = VAlignment.Stretch;
        screen.ScreenLabel.Margin = new Thickness();
        screen.ScreenLabel.Visible = !screen.TargetPanel.Visible;

        ClearNames(screen);
        switch (compScreen.State)
        {
            case Main:
                screen.BottomRow.SetData(two: tacMap, three: cams);
                screen.TopRow.SetData(equip,firemissionCreate, four: target);
                break;
            case Equip:
            {
                screen.BottomRow.SetData(exit);
                var one = Weapon(0);
                var two = Weapon(1);
                var three = Weapon(2);
                var four = Weapon(3);
                GetUtilityButtons(first, out var utilityOne, out var utilityTwo, out var utilityThree, out var electronicSystemOne, out var electronicSystemTwo);
                screen.LeftRow.SetData(one, two, utilityOne, utilityTwo, utilityThree);
                screen.RightRow.SetData(three, four, electronicSystemOne, electronicSystemTwo);

                var text = new StringBuilder();
                void AddWeaponEntry(DropshipWeaponsButtonData? data)
                {
                    if (data?.Entity is not { } netWeapon ||
                        !EntMan.TryGetEntity(netWeapon, out var weaponEnt))
                    {
                        return;
                    }

                    var rounds = _weaponSystem.GetWeaponRounds(weaponEnt.Value);
                    if (EntMan.TryGetComponent(weaponEnt.Value, out RMCEquipmentDeployerComponent? deployer) &&
                        deployer.DeployEntity != null &&
                        _equipmentDeployer.TryGetDeployedAmmo(EntMan.GetEntity(deployer.DeployEntity.Value), out var deployAmmo, out _))
                    {
                        rounds = deployAmmo.Value;
                    }

                    text.AppendLine(Loc.GetString("rmc-dropship-weapons-equip-weapon-ammo",
                        ("weapon", weaponEnt),
                        ("rounds", rounds)));
                    text.AppendLine();
                }

                AddWeaponEntry(one);
                AddWeaponEntry(two);
                AddWeaponEntry(three);
                AddWeaponEntry(four);

                screen.ScreenLabel.Text = text.ToString();
                screen.ScreenLabel.VerticalAlignment = VAlignment.Top;
                screen.ScreenLabel.Margin = new Thickness(10);
                break;
            }
            case Target:
            {
                if (compScreen.QuickMode)
                {
                    SetQuickTargetControls();
                    break;
                }

                screen.BottomRow.SetData(exit);
                screen.TopRow.SetData(two: quick);
                screen.LeftRow.SetData(strike, strikeVector);
                break;
            }
            case Strike:
            {
                if (compScreen.QuickMode)
                {
                    SetQuickTargetControls();
                    break;
                }

                screen.BottomRow.SetData(exit);
                screen.TopRow.SetData(two: quick);
                screen.LeftRow.SetData(cancel, weapon, firemission);
                break;
            }
            case StrikeWeapon:
            {
                if (compScreen.QuickMode)
                {
                    SetQuickTargetControls();
                    break;
                }

                screen.BottomRow.SetData(exit);
                screen.TopRow.SetData(two: quick);
                screen.LeftRow.SetData(cancel, Weapon(0), Weapon(1), Weapon(2), Weapon(3));
                break;
            }
            case SelectingWeapon:
                screen.TopRow.SetData(equip);
                screen.BottomRow.SetData(exit);
                break;
            case Cams:
                screen.LeftRow.SetData(nightVisionOn, nightVisionOff);
                screen.ScreenLabel.Visible = false;

                if (_oldEye != null && _oldEye != terminal.CameraTarget)
                    _eyeLerping.RemoveEye(_oldEye.Value);

                _oldEye = terminal.CameraTarget;
                if (terminal.CameraTarget != null &&
                    _weaponSystem.TryGetTargetEye((Owner, terminal), terminal.CameraTarget.Value, out var eyeId))
                {
                    if (!EntMan.HasComponent<LerpingEyeComponent>(eyeId))
                        _eyeLerping.AddEye(eyeId);

                    if (EntMan.TryGetComponent(eyeId, out EyeComponent? eye))
                    {
                        screen.Viewport.Eye = eye.Eye;
                        screen.Viewport.Visible = true;
                    }
                }

                screen.BottomRow.SetData(exit);
                break;
            case TacMap:
                screen.ScreenLabel.Visible = false;

                var currentTacMap = first ? _embeddedTacMapScreen1 : _embeddedTacMapScreen2;

                if (currentTacMap == null)
                {
                    currentTacMap = CreateEmbeddedTacMap();

                    if (first)
                        _embeddedTacMapScreen1 = currentTacMap;
                    else
                        _embeddedTacMapScreen2 = currentTacMap;
                }

                screen.Viewport.AddChild(currentTacMap);
                screen.Viewport.Visible = true;
                screen.BottomRow.SetData(exit);
                break;
            case Medevac:
            {
                AddButtons(
                    id => new DropshipTerminalWeaponsMedevacSelectMsg(id),
                    DropshipWeaponsList.Medevac,
                    screen.LeftRow,
                    terminal.Medevacs,
                    compScreen.MedevacPage,
                    out var previous,
                    out var next
                );
                screen.TopRow.SetData(equip);
                screen.BottomRow.SetData(exit);
                screen.RightRow.SetData(one: previous, five: next);
                screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-medevac-system-screen-text");
                break;
            }
            case Fulton:
            {
                AddButtons(
                    id => new DropshipTerminalWeaponsFultonSelectMsg(id),
                    DropshipWeaponsList.Fulton,
                    screen.LeftRow,
                    terminal.Fultons,
                    compScreen.FultonPage,
                    out var previous,
                    out var next
                );
                screen.TopRow.SetData(equip);
                screen.BottomRow.SetData(exit);
                screen.RightRow.SetData(one: previous, five: next);
                screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-fulton-system-screen-text");
                break;
            }
            case Paradrop:
            {
                string? targetId = null;
                if (terminal.Target != null &&
                     _system.TryGetGridDropship(Owner, out var dropship) &&
                     EntMan.TryGetComponent(dropship, out ActiveParaDropComponent? activeParaDrop) &&
                    _weaponSystem.TryGetNetEntity(activeParaDrop.DropTarget, out var netTarget)
                    )
                {
                    foreach (var potentialTarget in terminal.Targets)
                    {
                        if (potentialTarget.Id != netTarget)
                            continue;

                        targetId = potentialTarget.Name;
                        break;
                    }
                }

                screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-paradrop-target-screen-text",
                    ("hasTarget", targetId == null
                    ? Loc.GetString("rmc-dropship-paradrop-target-screen-target-none")
                    : Loc.GetString("rmc-dropship-paradrop-target-screen-target-targeting",("dropTarget", targetId))));
                screen.BottomRow.SetData(exit);
                screen.LeftRow.SetData(targetId == null ? paraDropTarget : paraDropUnTarget);
                screen.TopRow.SetData(equip);
                break;
            }
            case Spotlight:
            {
                screen.TopRow.SetData(equip);
                screen.BottomRow.SetData(exit);
                if (!EntMan.TryGetComponent(EntMan.GetEntity(compScreen.System), out DropshipSpotlightComponent? spotlight))
                    break;

                screen.LeftRow.SetData(!spotlight.Enabled ? spotlightToggleOn : spotlightToggleOff);
                break;
            }
            case EquipmentDeployer:
            {
                var equipmentPoint = EntMan.GetEntity(compScreen.System);
                screen.TopRow.SetData(equip);
                screen.BottomRow.SetData(exit);

                if (equipmentPoint == null)
                    break;

                if (!_equipmentDeployer.TryGetContainer(equipmentPoint.Value, out var equipmentContainer))
                    break;

                EntityUid? deployerEntity = null;
                if (equipmentContainer.Count > 0)
                    deployerEntity = equipmentContainer.ContainedEntities[0];

                if (EntMan.TryGetComponent(deployerEntity, out RMCEquipmentDeployerComponent? equipmentDeployer) &&
                    EntMan.TryGetComponent(deployerEntity, out MetaDataComponent? metaData))
                {
                    var ammoText = "";
                    var healthText = "";
                    var deployedEntity = EntMan.GetEntity(equipmentDeployer.DeployEntity);

                    if (deployedEntity != null && !EntMan.Deleted(deployedEntity))
                    {
                        if (_equipmentDeployer.TryGetDeployedAmmo(deployedEntity.Value, out var ammoCount, out var ammoCapacity))
                        {
                            ammoText = Loc.GetString("rmc-dropship-equipment-deployer-ammo", ("ammoCount", ammoCount), ("totalAmmoCount", ammoCapacity)) + "\n";
                        }

                        var damaged = _equipmentDeployer.TryGetDeployedDamage(deployedEntity.Value, out _);

                        healthText = Loc.GetString("rmc-dropship-equipment-deployer-health",
                            ("status", damaged
                                ? Loc.GetString("rmc-dropship-equipment-damaged")
                                : Loc.GetString("rmc-dropship-equipment-operational"))) + "\n";
                    }
                    else
                    {
                        healthText = Loc.GetString("rmc-dropship-equipment-deployer-health", ("status", Loc.GetString("rmc-dropship-equipment-destroyed"))) + "\n";
                    }

                    screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-equipment-deployer-text", ("deployName", metaData.EntityName)) + "\n" +
                                              healthText +
                                              ammoText +
                                              Loc.GetString("rmc-dropship-equipment-deployer-status",
                                                  ("deployed", equipmentDeployer.IsDeployed
                                                      ? Loc.GetString("rmc-dropship-equipment-deployed")
                                                      : Loc.GetString("rmc-dropship-equipment-undeployed"))) + "\n" +
                                              Loc.GetString("rmc-dropship-equipment-deployer-auto-deploy",
                                                  ("autoDeploy", equipmentDeployer.AutoDeploy
                                                      ? Loc.GetString("rmc-dropship-equipment-enabled")
                                                      : Loc.GetString("rmc-dropship-equipment-disabled")));

                    screen.LeftRow.SetData(one: !equipmentDeployer.IsDeployed ? equipmentDeploy : equipmentRetract,
                        two: !equipmentDeployer.AutoDeploy ? equipmentAutoDeployOn : equipmentAutoDeployOff);
                }
                break;
            }
            case Launch:
            {
                screen.TopRow.SetData(equip);
                screen.LeftRow.SetData(launch);
                screen.BottomRow.SetData(exit);

                var selectedSystem = EntMan.GetEntity(compScreen.System);
                if (selectedSystem == null)
                    break;

                var point = _container.TryGetContainingContainer(selectedSystem.Value, out var pointCointainer);
                if (!EntMan.TryGetComponent(selectedSystem, out RMCOrbitalDeployerComponent? deployer) ||
                    pointCointainer == null ||
                    !_container.TryGetContainer(pointCointainer.Owner, deployer.DeployableContainerSlotId, out var deployedContainer))
                    break;

                var deployedEntity = deployedContainer.ContainedEntities.Count > 0 ? deployedContainer.ContainedEntities[0] : default;
                screen.ScreenLabel.Text = deployedEntity == default || !EntMan.TryGetComponent(deployedEntity, out RMCOrbitalDeployableComponent? deployable)
                    ? Loc.GetString("rmc-dropship-launch-bay-screen-text")
                    : Loc.GetString("rmc-dropship-launch-bay-screen-text-loaded", ("loaded", deployedEntity), ("current", deployable.RemainingDeployCount), ("max", deployable.MaxDeployCount));
                break;
            }
            case FireMissionCreate:
            {
                var currentPage = compScreen.MissionPage;
                var previousButton = currentPage > 0
                    ? ButtonAction("previous", _ => SendPredictedMessage(new DropshipTerminalWeaponsSetPageMsg(first, DropshipWeaponsList.FireMissions, currentPage - 1)))
                    : (DropshipWeaponsButtonData?) null;
                var nextButton = terminal.FireMissions.Count > MissionsPerPage * (currentPage + 1)
                    ? ButtonAction("next", _ => SendPredictedMessage(new DropshipTerminalWeaponsSetPageMsg(first, DropshipWeaponsList.FireMissions, currentPage + 1)))
                    : (DropshipWeaponsButtonData?) null;

                AddPagedButtons(
                    terminal.FireMissions,
                    (mission, index) => new DropshipWeaponsButtonData(
                        $"FM {index}",
                        _ => SendPredictedMessage(new DropshipTerminalWeaponsViewFireMissionMsg(first, mission.Id)),
                        MissionId: mission.Id
                    ),
                    new[] { screen.LeftRow, screen.RightRow },
                    buttonsPerRow: MissionsPerPage / 2,
                    currentPage
                );

                screen.TopRow.SetData(five: previousButton);
                screen.BottomRow.SetData(exit, five: nextButton);
                screen.ScreenLabel.Visible = false;
                screen.FireMissionCreate.LengthPicker.SetLengths(terminal.MaxTiming);
                screen.FireMissionCreate.RefreshFireMissions(terminal.FireMissions, terminal.MaxFireMissions, currentPage);
                screen.FireMissionCreate.Visible = true;
                break;
            }
            case FireMissionView:
            {
                screen.TopRow.SetData(firemissionDelete, firemissionCreate, firemissionEdit);
                screen.BottomRow.SetData(exit);

                if (compScreen.ViewingMissionId is not { } selectedId)
                    break;

                var mission = terminal.FireMissions.FirstOrDefault(fm => fm.Id == selectedId);
                var weapons = new List<WeaponDisplayInfo>(_mounts.Count);
                foreach (var mount in _mounts)
                {
                    if (mount.IsWeapon && GetFireMissionWeapon(mission, mount.Id, out _) is { } info)
                        weapons.Add(info);
                }

                screen.FireMissionView.SetData(mission, weapons, terminal.MinTiming, terminal.MaxTiming);
                screen.ScreenLabel.Visible = false;
                screen.FireMissionView.Visible = true;
                break;
            }
            case FireMissionEdit:
            {
                DropshipWeaponsButtonData? EditorWeapon(int index) => GetWeaponButton(first, compScreen.EditorWeapon, index, weaponsOnly: true);
                screen.RightRow.SetData(EditorWeapon(0), EditorWeapon(1), EditorWeapon(2), EditorWeapon(3));
                screen.TopRow.SetData(firemissionDelete, firemissionCreate, firemissionView);
                screen.BottomRow.SetData(exit);
                if (compScreen.ViewingMissionId is not { } selectedId)
                    break;

                var mission = terminal.FireMissions.FirstOrDefault(fm => fm.Id == selectedId);
                screen.ScreenLabel.Visible = false;
                screen.FireMissionEdit.Visible = true;
                screen.FireMissionEdit.SetMission(mission, terminal.MaxTiming);

                var locationOffsets = terminal.AllowedOffsets;
                if (compScreen.EditorWeapon is { } weaponId &&
                    GetFireMissionWeapon(mission, weaponId, out var location) is { } info &&
                    locationOffsets.TryGetValue(location, out var allowedOffsets))
                    screen.FireMissionEdit.SetWeapon(weaponId, info, terminal.MinTiming, terminal.MaxTiming, allowedOffsets);

                break;
            }
            case StrikeFireMission:
            {
                var currentPage = compScreen.StrikePage;
                var fixedButtons = new List<DropshipWeaponsButtonData> { cancel };

                AddPagedButtons(
                    terminal.FireMissions,
                    (mission, index) => new DropshipWeaponsButtonData(
                        $"FM {index}",
                        _ => SendPredictedMessage(new DropshipTerminalWeaponsSelectFireMissionMsg(first, mission.Id)),
                        MissionId: mission.Id
                    ),
                    new[] { screen.LeftRow },
                    buttonsPerRow: StrikeMissionsPerPage + fixedButtons.Count,
                    currentPage,
                    fixedButtons
                );

                screen.BottomRow.SetData(exit);
                break;
            }
            case StrikeVector:
            {
                screen.BottomRow.SetData(exit);
                AddStrikeVectorButtons(screen.LeftRow, first, cancel);
                break;
            }
            default:
                screen.BottomRow.SetData(exit);
                break;
        }

        if (!screen.TargetPanel.Visible)
            return;

        if (screen.SignalControls.Visible)
            SetSignals(first, screen, terminal, compScreen);

        SetStrike(screen, terminal, compScreen);
        SetFireStatus(first, screen, terminal, compScreen);
    }

    private readonly record struct LoadedAmmo(EntityUid Entity, string? Type, int Rounds, int MaxRounds, int RoundsPerShot, int? FireMissionDelay);

    private readonly record struct AmmoReadout(string Type, string Rounds, string? Shots, string FullName);

    private readonly record struct WeaponMount(EntityUid Entity, NetEntity Id, string Abbreviation, DropshipWeaponPointLocation? Location,
        bool IsWeapon, int Cooldown, LoadedAmmo? Ammo)
    {
        public string Name => Location is { } location ? $"{Abbreviation} {(int) location}" : Abbreviation;
        public bool HasAmmo => Ammo is { RoundsPerShot: > 0 } ammo && ammo.Rounds >= ammo.RoundsPerShot;
    }

    private bool ReadWeaponMounts()
    {
        _weaponPoints.Clear();
        if (!_system.TryGetGridDropship(Owner, out var dropship))
        {
            var hadWeapons = _mounts.Count > 0;
            _mounts.Clear();
            return hadWeapons;
        }

        foreach (var point in dropship.Comp.AttachmentPoints)
        {
            if (EntMan.TryGetComponent(point, out DropshipWeaponPointComponent? mount) &&
                _system.TryGetAttachmentContained(point, mount.WeaponContainerSlotId, out var weapon))
                _weaponPoints.Add((mount.Location, EntMan.GetNetEntity(weapon)));
        }

        // AttachmentPoints is a HashSet so the order can differ between clients
        _weaponPoints.Sort();

        var changed = false;
        var count = 0;
        foreach (var (location, id) in _weaponPoints)
        {
            var uid = EntMan.GetEntity(id);
            string abbreviation;
            var cooldown = 0;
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
                abbreviation = deployer.DropShipWindowButtonText;
            else
                continue;

            var current = new WeaponMount(uid, id, abbreviation, location, weapon != null, cooldown, ammo);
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
            var deployer = new DropshipTerminalWeaponsChooseWeaponMsg(first, mount.Id);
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

    private int MissionCooldownSecondsLeft(ActiveFireMissionComponent? active)
    {
        return active == null ? 0 : SecondsLeft(active.StartTime + active.MissionCooldown);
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
        screen.SelectedTarget.Text = SignalCaption(FindSignal(terminal, terminal.Target));
        screen.WeaponStats.Visible = false;
        screen.MissionStats.Visible = false;
        screen.StrikeInfo.Visible = false;
        screen.FireStatus.Visible = selection.State is Target or SelectingWeapon;
        screen.LastFireStatus = null;

        if (FindFireMission(terminal, selection.FireMissionId) is { } plan)
        {
            screen.StrikeInfo.Visible = true;
            screen.MissionStats.Visible = true;
            screen.StrikeType.Text = Loc.GetString("rmc-dropship-weapons-mission");
            screen.MissionName.SetMessage(plan.Name, DropshipWeaponsStyle.Green);
            screen.MissionVector.Text = Loc.GetString($"rmc-dropship-firemission-vector-{terminal.StrikeVector}");
            screen.MissionLength.Text = Loc.GetString("rmc-dropship-firemission-distance", ("count", plan.LengthTiles));
            screen.OriginLabel.Text = Loc.GetString("rmc-dropship-weapons-origin");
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

    private void SetFireStatus(bool first, DropshipWeaponsScreen screen, DropshipTerminalWeaponsComponent terminal, Screen selection)
    {
        var key = selection.State == SelectingWeapon ? screen.LeftRow.One : screen.TopRow.One;
        var status = GetFireStatus(terminal, selection, out var toolTip);
        toolTip ??= status.Reason;
        if (screen.LastFireStatus == status && key.ToolTip == toolTip)
            return;

        screen.LastFireStatus = status;
        var (reason, color) = status;
        screen.FireStatus.SetMessage(reason ?? Loc.GetString("rmc-dropship-weapons-ready"), color);
        key.SetData(new DropshipWeaponsButtonData(Loc.GetString("rmc-dropship-weapons-fire"),
            _ => SendPredictedMessage(new DropshipTerminalWeaponsFireMsg(first)), ToolTip: toolTip, Disabled: reason != null));
    }

    private (string? Reason, Color Color) GetFireStatus(DropshipTerminalWeaponsComponent terminal, Screen selection, out string? toolTip)
    {
        toolTip = null;

        var blocked = DropshipWeaponsStyle.Blocked;
        var warning = DropshipWeaponsStyle.Warning;
        if (FindSignal(terminal, terminal.Target) is not { } target)
            return (TargetSummary(terminal.Target, null), terminal.Target == null ? DropshipWeaponsStyle.BodyText : blocked);

        var mission = FindFireMission(terminal, selection.FireMissionId);
        if (GetTargetStatus(target, mission == null, out var color) is { } targetStatus)
            return (targetStatus, color);

        if (!_system.TryGetGridDropship(Owner, out var dropship))
            return (Loc.GetString("rmc-dropship-weapons-mount-missing"), blocked);

        EntMan.TryGetComponent(dropship, out ActiveFireMissionComponent? active);
        if (mission is { } plan)
        {
            if (active != null)
                return (Loc.GetString("rmc-dropship-firemission-remaining", ("seconds", MissionCooldownSecondsLeft(active))), warning);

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

        if (active is { CurrentPhase: FireMissionPhase.Approaching or FireMissionPhase.Firing })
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
        var filter = search == null ? selection.Filter : null;
        var page = selection.Search == null ? selection.TargetPage : selection.SearchPage;
        var start = page * TargetsPerPage;
        var lasers = 0;
        var flares = 0;
        var flags = 0;
        var count = 0;
        var unreadTargets = terminal.UnreadTargets;
        var unreadCount = 0;
        int? firstUnreadPage = null;
        _visibleTargets.Clear();
        foreach (var target in terminal.Targets)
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

            if (!SharedDropshipWeaponSystem.MatchesTarget(target, filter, search))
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

        SetFilterButton(screen.AllSignals, Loc.GetString("rmc-dropship-weapons-all"), terminal.Targets.Count, filter == null);
        SetFilterButton(screen.Lasers, SourceName(DropshipTargetSource.Laser), lasers, filter == DropshipTargetSource.Laser);
        SetFilterButton(screen.Flares, SourceName(DropshipTargetSource.Flare), flares, filter == DropshipTargetSource.Flare);
        SetFilterButton(screen.Flags, SourceName(DropshipTargetSource.Jima), flags, filter == DropshipTargetSource.Jima);
        SetPageRange(screen.TargetRange, start, count, TargetsPerPage, true);

        var lastTargetPage = Math.Max(0, count - 1) / TargetsPerPage;
        screen.SignalJumpPage = firstUnreadPage ?? lastTargetPage;
        screen.JumpToSignals.Visible = page != screen.SignalJumpPage;
        screen.JumpToSignals.Text = unreadCount > 0
            ? Loc.GetString("rmc-dropship-weapons-new", ("count", unreadCount))
            : Loc.GetString("rmc-dropship-weapons-latest");

        var direct = selection.State == StrikeWeapon || selection.State != StrikeFireMission && selection.FireMissionId == null;
        DropshipWeaponsButtonData? TargetButton(int index)
        {
            if (!_visibleTargets.TryGetValue(index, out var entry))
                return null;

            var tip = GetTargetStatus(entry, direct, out var color);
            return new DropshipWeaponsButtonData(entry.Name, _ => SendPredictedMessage(new DropshipTerminalWeaponsTargetsSelectMsg(entry.Id)),
                entry.Id, SourceName(entry.Source), tip, terminal.Target == entry.Id, DetailColor: tip != null ? color : null);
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

    private void ClearNames(DropshipWeaponsScreen screen)
    {
        screen.TopRow.SetData();
        screen.LeftRow.SetData();
        screen.RightRow.SetData();
        screen.BottomRow.SetData();
    }

    private WeaponDisplayInfo? GetFireMissionWeapon(FireMissionData mission, NetEntity id, out DropshipWeaponPointLocation location)
    {
        var weapon = EntMan.GetEntity(id);
        if (!_weaponSystem.TryGetWeaponLocation(weapon, out location) ||
            !EntMan.TryGetComponent(weapon, out DropshipWeaponComponent? component))
            return null;

        var info = new WeaponDisplayInfo
        {
            Name = $"{component.Abbreviation} {(int) location}",
            Offsets = mission.WeaponOffsets.FindAll(o => o.WeaponId == id),
        };

        if (_weaponSystem.TryGetWeaponAmmo((weapon, component), out var ammo))
        {
            info.MaxAmmo = ammo.Comp.MaxRounds;
            info.Ammo = ammo.Comp.Rounds;
            info.AmmoConsumption = ammo.Comp.RoundsPerShot * info.Offsets.Count;
            info.FireDelay = ammo.Comp.FireMissionDelay;
        }

        return info;
    }

    private void GetUtilityButtons(bool first, out DropshipWeaponsButtonData? utilityOne, out DropshipWeaponsButtonData? utilityTwo,
        out DropshipWeaponsButtonData? utilityThree, out DropshipWeaponsButtonData? electronicSystemOne, out DropshipWeaponsButtonData? electronicSystemTwo)
    {
        utilityOne = default;
        utilityTwo = default;
        utilityThree = default;
        electronicSystemOne = default;
        electronicSystemTwo = default;
        if (!_system.TryGetGridDropship(Owner, out var dropship))
            return;

        var utility = new List<DropshipWeaponsButtonData?>();
        var electronicSystem = new List<DropshipWeaponsButtonData?>();
        foreach (var pointId in dropship.Comp.AttachmentPoints)
        {
            if (EntMan.TryGetComponent(pointId, out DropshipUtilityPointComponent? utilityComp) &&
                _container.TryGetContainer(pointId, utilityComp.UtilitySlotId, out var utilityContainer) &&
                utilityContainer.ContainedEntities.Count > 0)
            {
                string text;
                BoundUserInterfaceMessage msg;
                var utilityMount = utilityContainer.ContainedEntities[0];
                if (EntMan.HasComponent<MedevacComponent>(utilityMount))
                {
                    text = "Medevac";
                    msg = new DropshipTerminalWeaponsChooseMedevacMsg(first);
                }
                else if (EntMan.HasComponent<RMCFultonComponent>(utilityMount))
                {
                    text = "Fulton";
                    msg = new DropshipTerminalWeaponsChooseFultonMsg(first);
                }
                else if (EntMan.HasComponent<RMCParaDropComponent>(utilityMount))
                {
                    text = "PDS";
                    msg = new DropshipTerminalWeaponsChooseParaDropMsg(first);
                }
                else if (EntMan.HasComponent<RMCOrbitalDeployerComponent>(utilityMount))
                {
                    text = "LCH";
                    msg = new DropshipTerminalWeaponsChooseLaunchBayMsg(first, EntMan.GetNetEntity(utilityMount));
                }
                else if (EntMan.TryGetComponent(utilityMount, out RMCEquipmentDeployerComponent? deployer))
                {
                    text = deployer.DropShipWindowButtonText;
                    msg = new DropshipTerminalWeaponsChooseEquipmentDeployerMsg(first, EntMan.GetNetEntity(pointId));
                }
                else
                {
                    continue;
                }

                var netEnt = EntMan.GetNetEntity(utilityMount);
                var data = new DropshipWeaponsButtonData(
                    text,
                    _ => SendPredictedMessage(msg),
                    netEnt
                );
                utility.Add(data);
            }

            if (EntMan.TryGetComponent(pointId, out DropshipElectronicSystemPointComponent? electronicSystemComp) &&
                _container.TryGetContainer(pointId, electronicSystemComp.ContainerId, out var electronicSystemContainer) &&
                electronicSystemContainer.ContainedEntities.Count > 0)
            {
                string text;
                BoundUserInterfaceMessage msg;
                var electronicSystemMount = electronicSystemContainer.ContainedEntities[0];
                if (EntMan.HasComponent<DropshipSpotlightComponent>(electronicSystemMount))
                {
                    text = "Spotlight";
                    msg = new DropshipTerminalWeaponsChooseSpotlightMsg(first, EntMan.GetNetEntity(electronicSystemMount));
                }
                else
                {
                    continue;
                }

                var netEnt = EntMan.GetNetEntity(electronicSystemMount);
                var data = new DropshipWeaponsButtonData(
                    text,
                    _ => SendPredictedMessage(msg),
                    netEnt
                );
                electronicSystem.Add(data);
            }
        }

        utility.TryGetValue(0, out utilityOne);
        utility.TryGetValue(1, out utilityTwo);
        utility.TryGetValue(2, out utilityThree);

        electronicSystem.TryGetValue(0, out electronicSystemOne);
        electronicSystem.TryGetValue(1, out electronicSystemTwo);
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

    private void AddPagedButtons<T>(
        List<T> items,
        Func<T, int, DropshipWeaponsButtonData> makeButton,
        DropshipWeaponsButtonRow[] rows,
        int buttonsPerRow,
        int currentPage,
        List<DropshipWeaponsButtonData>? fixedButtons = null)
    {
        fixedButtons ??= new List<DropshipWeaponsButtonData>();

        var slotsFirstRow = buttonsPerRow - fixedButtons.Count;
        var slotsOtherRows = buttonsPerRow * (rows.Length - 1);
        var totalSlotsPerPage = Math.Max(slotsFirstRow, 0) + slotsOtherRows;

        var totalPages = Math.Max(1, (items.Count + totalSlotsPerPage - 1) / totalSlotsPerPage);
        var clampedPage = Math.Clamp(currentPage, 0, totalPages - 1);

        var startIndex = clampedPage * totalSlotsPerPage;
        var currentItemIndex = startIndex;

        for (var r = 0; r < rows.Length; r++)
        {
            var rowButtons = new DropshipWeaponsButtonData?[buttonsPerRow];

            if (r == 0)
            {
                for (var i = 0; i < fixedButtons.Count && i < buttonsPerRow; i++)
                {
                    rowButtons[i] = fixedButtons[i];
                }

                var slot = fixedButtons.Count;
                while (slot < buttonsPerRow && currentItemIndex < items.Count)
                {
                    rowButtons[slot] = makeButton(items[currentItemIndex], currentItemIndex + 1);
                    slot++;
                    currentItemIndex++;
                }
            }
            else
            {
                for (var i = 0; i < buttonsPerRow && currentItemIndex < items.Count; i++)
                {
                    rowButtons[i] = makeButton(items[currentItemIndex], currentItemIndex + 1);
                    currentItemIndex++;
                }
            }

            rows[r].SetData(
                rowButtons.Length > 0 ? rowButtons[0] : null,
                rowButtons.Length > 1 ? rowButtons[1] : null,
                rowButtons.Length > 2 ? rowButtons[2] : null,
                rowButtons.Length > 3 ? rowButtons[3] : null,
                rowButtons.Length > 4 ? rowButtons[4] : null
            );
        }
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
