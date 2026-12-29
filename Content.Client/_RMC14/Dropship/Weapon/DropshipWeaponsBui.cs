using System.Linq;
using System.Text;
using Content.Client._RMC14.Dropship.Weapon.FireMission;
using Content.Client._RMC14.TacticalMap;
using Content.Client._RMC14.TacticalMap.UI;
using Content.Client._RMC14.UserInterface;
using Content.Client.Eye;
using Content.Client.UserInterface.ControlExtensions;
using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.ElectronicSystem;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Utility.Systems;
using Content.Shared._RMC14.PayloadDeployment.Components;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.ParaDrop;
using Content.Shared._RMC14.TacticalMap;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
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
    private readonly ContainerSystem _container;
    private readonly SharedRMCEquipmentDeployerSystem _equipmentDeployer;
    private readonly EyeLerpingSystem _eyeLerping;
    private readonly DropshipSystem _system;
    private readonly DropshipWeaponSystem _weaponSystem;
    private readonly TacticalMapSystem _tacticalMapSystem;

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
        if (Window == null)
            return;

        if (EntMan.TryGetComponent(Owner, out DropshipTerminalWeaponsComponent? terminal))
        {
            SetScreen(true, terminal.ScreenOne);
            SetScreen(false, terminal.ScreenTwo);
        }

        RefreshButtons();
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

    private void SetScreen(bool first, Screen compScreen)
    {
        if (Window == null ||
            !EntMan.TryGetComponent(Owner, out DropshipTerminalWeaponsComponent? terminal))
        {
            return;
        }

        var screen = first ? Window.ScreenOne : Window.ScreenTwo;

        screen.ScreenGlow.Visible = compScreen.State is not (Cams or TacMap);
        screen.TargetPanel.Visible = SharedDropshipWeaponSystem.ShowsSignals(compScreen.State);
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

        string TargetAcquisition()
        {
            var weapon = EntMan.GetEntity(compScreen.Weapon);

            var mode = compScreen.Weapon != null ? "WEAPON" :
                compScreen.FireMissionId != null ? "FIREMISSION" :
                "NONE";

            var weaponText = compScreen.Weapon != null ? weapon.ToString() ?? ""
                : compScreen.FireMissionId != null ? GetFireMissionName(compScreen.FireMissionId.Value)
                : "";

            if (EntMan.TryGetComponent(weapon, out MetaDataComponent? meta))
                weaponText = meta.EntityName;

            return Loc.GetString("rmc-dropship-weapons-target-strike",
                ("mode", mode),
                ("targetMode", Loc.GetString(compScreen.QuickMode
                    ? "rmc-dropship-weapons-target-mode-quick"
                    : "rmc-dropship-weapons-target-mode-standard")),
                ("weapon", weaponText),
                ("target", terminal.Target != null ? terminal.Target.Value : "NONE"),
                ("vector", Loc.GetString("rmc-dropship-firemission-vector-" + $"{terminal.StrikeVector}")),
                ("xOffset", terminal.Offset.X),
                ("yOffset", terminal.Offset.Y));
        }

        string GetFireMissionName(int id)
        {
            foreach (var t in terminal.FireMissions)
            {
                if (t.Id == id)
                    return t.Name;
            }

            return "";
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
        var fire = ButtonAction("fire", _ => SendPredictedMessage(new DropshipTerminalWeaponsFireMsg(first)));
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

        void SetQuickTargetControls()
        {
            TryGetWeapons(first, out var one, out var two, out var three, out var four, out _, out _, out _, out _, out _);
            screen.TopRow.SetData(fire, quick);
            screen.LeftRow.SetData(one, two, three, four);
            screen.BottomRow.SetData(exit);
            screen.TargetDetails.Text = TargetAcquisition();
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
                TryGetWeapons(
                    first,
                    out var one,
                    out var two,
                    out var three,
                    out var four,
                    out var utilityOne,
                    out var utilityTwo,
                    out var utilityThree,
                    out var electronicSystemOne,
                    out var electronicSystemTwo
                );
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
                screen.TopRow.SetData(fire, quick);
                screen.LeftRow.SetData(strike, strikeVector);
                screen.TargetDetails.Text = TargetAcquisition();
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
                screen.TopRow.SetData(fire, quick);
                screen.LeftRow.SetData(cancel, weapon, firemission);
                screen.TargetDetails.Text = TargetAcquisition();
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
                screen.TopRow.SetData(fire, quick);
                TryGetWeapons(first, out var one, out var two, out var three, out var four, out _, out _, out _, out _, out _);
                screen.LeftRow.SetData(cancel, one, two, three, four);
                screen.TargetDetails.Text = TargetAcquisition();
                break;
            }
            case SelectingWeapon:
                screen.ScreenLabel.VerticalAlignment = VAlignment.Top;
                screen.ScreenLabel.Margin = new Thickness(0, 10);
                if (EntMan.TryGetEntity(compScreen.Weapon, out var selectedWeapon))
                {
                    if (_weaponSystem.TryGetWeaponAmmo(selectedWeapon.Value, out var ammo))
                    {
                        screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-weapons-weapon-selected-ammo",
                            ("weapon", selectedWeapon.Value),
                            ("ammo", ammo),
                            ("rounds", ammo.Comp.Rounds),
                            ("maxRounds", ammo.Comp.MaxRounds));
                    }
                    else
                    {
                        screen.ScreenLabel.Text = Loc.GetString("rmc-dropship-weapons-weapon-selected",
                            ("weapon", selectedWeapon.Value));
                    }
                }

                screen.TopRow.SetData(equip);
                screen.LeftRow.SetData(fire);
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
                TryGetWeapons(first, out var one, out var two, out var three, out var four, out _, out _, out _, out _, out _, weaponsOnly: true);

                var weapons = new List<WeaponDisplayInfo>();
                foreach (var button in new[] { one, two, three, four })
                {
                    if (button?.Entity is { } weaponId && GetFireMissionWeapon(mission, weaponId, out _) is { } info)
                        weapons.Add(info);
                }

                screen.FireMissionView.SetData(mission, weapons, terminal.MinTiming, terminal.MaxTiming);
                screen.ScreenLabel.Visible = false;
                screen.FireMissionView.Visible = true;
                break;
            }
            case FireMissionEdit:
            {
                TryGetWeapons(first, out var one, out var two, out var three, out var four, out _, out _, out _, out _, out _, weaponsOnly: true);
                screen.RightRow.SetData(one, two, three, four);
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

                screen.TopRow.SetData(fire);
                screen.BottomRow.SetData(exit);
                screen.TargetDetails.Text = TargetAcquisition();
                break;
            }
            case StrikeVector:
            {
                screen.BottomRow.SetData(exit);
                screen.TopRow.SetData(fire);
                AddStrikeVectorButtons(screen.LeftRow, first, cancel);
                screen.TargetDetails.Text = TargetAcquisition();
                break;
            }
            default:
                screen.BottomRow.SetData(exit);
                break;
        }

        if (screen.TargetPanel.Visible)
            SetSignals(first, screen, terminal, compScreen);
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

    private void TryGetWeapons(
        bool first,
        out DropshipWeaponsButtonData? one,
        out DropshipWeaponsButtonData? two,
        out DropshipWeaponsButtonData? three,
        out DropshipWeaponsButtonData? four,
        out DropshipWeaponsButtonData? utilityOne,
        out DropshipWeaponsButtonData? utilityTwo,
        out DropshipWeaponsButtonData? utilityThree,
        out DropshipWeaponsButtonData? electronicSystemOne,
        out DropshipWeaponsButtonData? electronicSystemTwo,
        bool weaponsOnly = false)
    {
        one = default;
        two = default;
        three = default;
        four = default;
        utilityOne = default;
        utilityTwo = default;
        utilityThree = default;
        electronicSystemOne = default;
        electronicSystemTwo = default;
        if (!_system.TryGetGridDropship(Owner, out var dropship))
            return;

        var weapons = new List<OrderedWeapon>();
        var utility = new List<DropshipWeaponsButtonData?>();
        var electronicSystem = new List<DropshipWeaponsButtonData?>();
        foreach (var pointId in dropship.Comp.AttachmentPoints)
        {
            if (!weaponsOnly &&
                EntMan.TryGetComponent(pointId, out DropshipUtilityPointComponent? utilityComp) &&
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

            if (!weaponsOnly &&
                EntMan.TryGetComponent(pointId, out DropshipElectronicSystemPointComponent? electronicSystemComp) &&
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

            if (!EntMan.TryGetComponent(pointId, out DropshipWeaponPointComponent? pointComp))
                continue;

            if (!_container.TryGetContainer(pointId, pointComp.WeaponContainerSlotId, out var container))
                continue;

            foreach (var contained in container.ContainedEntities)
            {
                EntMan.TryGetComponent(contained, out DropshipWeaponComponent? weapon);
                EntMan.TryGetComponent(contained, out RMCEquipmentDeployerComponent? deployer);

                if (weapon == null && (weaponsOnly || deployer == null))
                    continue;

                var hasLocation = _weaponSystem.TryGetWeaponLocation(contained, out var location);
                var abbreviation = string.Empty;

                if (weapon != null)
                    abbreviation = weapon.Abbreviation;
                else if (deployer != null)
                    abbreviation = deployer.DropShipWindowButtonText;

                var netEnt = EntMan.GetNetEntity(contained);
                var msg = new DropshipTerminalWeaponsChooseWeaponMsg(first, netEnt);
                var data = new DropshipWeaponsButtonData(
                    hasLocation
                        ? $"{abbreviation} {(int) location}"
                        : abbreviation,
                    _ => SendPredictedMessage(msg),
                    netEnt
                );

                var order = hasLocation ? (int)location : int.MaxValue;
                weapons.Add(new OrderedWeapon(data, order));

                if (weapons.Count >= 4)
                    break;
            }
        }

        weapons.Sort((a, b) => a.Order.CompareTo(b.Order));

        one = weapons.Count > 0 ? weapons[0].Data : null;
        two = weapons.Count > 1 ? weapons[1].Data : null;
        three = weapons.Count > 2 ? weapons[2].Data : null;
        four = weapons.Count > 3 ? weapons[3].Data : null;

        utility.TryGetValue(0, out utilityOne);
        utility.TryGetValue(1, out utilityTwo);
        utility.TryGetValue(2, out utilityThree);

        electronicSystem.TryGetValue(0, out electronicSystemOne);
        electronicSystem.TryGetValue(1, out electronicSystemTwo);
    }

    private readonly struct OrderedWeapon
    {
        public readonly DropshipWeaponsButtonData Data;
        public readonly int Order;

        public OrderedWeapon(DropshipWeaponsButtonData data, int order)
        {
            Data = data;
            Order = order;
        }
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
