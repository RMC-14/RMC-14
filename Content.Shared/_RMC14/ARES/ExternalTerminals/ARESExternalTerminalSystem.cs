using System.Collections.Immutable;
using System.Linq;
using Content.Shared._RMC14.Access;
using Content.Shared._RMC14.ARES.Logs;
using Content.Shared._RMC14.ARES.Tabs;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.UserInterface;
using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Prototypes;
using Content.Shared.UserInterface;
using Microsoft.VisualBasic;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Shared._RMC14.ARES.ExternalTerminals;

public sealed class ARESExternalTerminalSystem : EntitySystem
{
    [Dependency] private readonly IComponentFactory _componentFactory = default!;
    [Dependency] private readonly ARESCoreSystem _core = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedIdCardSystem _idCard = default!;
    [Dependency] private readonly GunIFFSystem _iffSystem = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly RMCUserInterfaceSystem _rmcUi = default!;
    [Dependency] private readonly ISerializationManager _serialization = default!;

    private static readonly ProtoId<AccessLevelPrototype> LogAccess = "RMCAccessLogs";
    private static readonly EntProtoId<ARESLogTypeComponent> CoreLog = "ARESTabARESLogs";
    private static readonly int LogsShown = 12;

    public HashSet<EntProtoId<ARESLogTypeComponent>> LogTypes { get; private set; } = [];

    public override void Initialize()
    {
        Subs.BuiEvents<ARESExternalTerminalComponent>(ARESExternalTerminalUIKey.Key,
            subs =>
            {
                subs.Event<RMCARESExternalLogin>(OnExternalLogin);
                subs.Event<RMCARESExternalLogout>(OnExternalLogout);
                subs.Event<RMCARESExternalShowLogs>(OnExternalShowLogs);
            });

        SubscribeLocalEvent<ARESExternalTerminalComponent, BoundUIClosedEvent>(OnPortableUiClosed);
        SubscribeLocalEvent<ARESExternalTerminalComponent, BoundUserInterfaceMessageAttempt>(OnPortableMessageAttempt);
        SubscribeLocalEvent<ARESExternalTerminalComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ARESExternalTerminalComponent, BeforeActivatableUIOpenEvent>(OnBeforeActivatableUIOpen);

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        ReloadTabs();
    }

    private void OnPortableMessageAttempt(Entity<ARESExternalTerminalComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (ent.Comp.PortableLog is not { } logType)
            return;

        if (args.Target != ent.Owner ||
            args.UiKey is not ARESExternalTerminalUIKey.Key ||
            !_rmcUi.CanOpenUI((ent.Owner, null), (args.Actor, null), args.UiKey) ||
            !_hands.IsHolding(args.Actor, ent.Owner) ||
            !_interaction.InRangeAndAccessible(args.Actor, ent.Owner))
        {
            args.Cancel();
            return;
        }

        if (!_net.IsServer || args.Message is not RMCARESExternalShowLogs message)
            return;

        if (message.Type != logType ||
            message.Index < 0 ||
            message.Index > int.MaxValue / LogsShown ||
            !ent.Comp.LoggedIn ||
            !TryGetPortableCard(ent, args.Actor, logType, out var card) ||
            ent.Comp.PortableLoginCard != card)
        {
            args.Cancel();
        }
    }

    private void OnPortableUiClosed(Entity<ARESExternalTerminalComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!_net.IsServer || ent.Comp.PortableLog == null || args.UiKey is not ARESExternalTerminalUIKey.Key)
            return;

        ResetPortableSession(ent);
    }

    private bool TryGetPortableCard(Entity<ARESExternalTerminalComponent> ent,
        EntityUid actor,
        EntProtoId<ARESLogTypeComponent> logType,
        out EntityUid card)
    {
        card = default;
        if (!_idCard.TryFindIdCard(actor, out var id) ||
            !TryComp(id, out AccessComponent? access) ||
            !access.Tags.Contains(LogAccess) ||
            !_iffSystem.HasFaction(id, ent.Comp.Faction))
        {
            return false;
        }

        var permissions = logType.Get(_prototypes, _componentFactory).Permissions;
        if (permissions is { Count: > 0 } && !access.Tags.Overlaps(permissions))
            return false;

        card = id.Owner;
        return true;
    }

    private void ResetPortableSession(Entity<ARESExternalTerminalComponent> ent)
    {
        ent.Comp.PortableLoginCard = null;
        ent.Comp.LoggedIn = false;
        ent.Comp.LoggedInUser = string.Empty;
        ent.Comp.Accesses = [];
        ent.Comp.ShownLogs.Clear();
        ent.Comp.Logs.Clear();
        ent.Comp.LogsLength = 0;
        Dirty(ent);
    }

    private void OnExternalShowLogs(Entity<ARESExternalTerminalComponent> ent, ref RMCARESExternalShowLogs args)
    {
        ent.Comp.Logs.Clear();
        if (_net.IsClient)
            return;

        if (args.Type == null)
            return;

        if (!ent.Comp.ARESCore.HasValue ||
            !_core.PullARESLogs(ent.Comp.ARESCore.Value, args.Type, out var logs) || logs == null)
        {
            ent.Comp.LogsLength = 1;
            ent.Comp.Logs.Add("No logs to display");
            Dirty(ent);
            return;
        }

        ent.Comp.LogsLength = logs.Count;

        ent.Comp.Logs = logs.SkipLast(args.Index * LogsShown).TakeLast(LogsShown).Reverse().ToList();
        Dirty(ent);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (ev.WasModified<EntityPrototype>())
            ReloadTabs();
    }

    private void ReloadTabs()
    {
        LogTypes = [];

        foreach (var entity in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (entity.HasComponent<ARESLogTypeComponent>())
            {
                LogTypes.Add(entity.ID);
                continue;
            }
        }
    }

    private void OnExternalLogout(Entity<ARESExternalTerminalComponent> ent, ref RMCARESExternalLogout args)
    {
        if (ent.Comp.PortableLog != null)
        {
            ResetPortableSession(ent);
            return;
        }

        if (Prototype(ent) is not { } proto)
            return;

        proto.TryGetComponent<ARESExternalTerminalComponent>(out var comp, _componentFactory);
        var refComp = ent.Comp;
        _serialization.CopyTo(comp, ref refComp);

        Dirty(ent);
    }

    private void OnExternalLogin(Entity<ARESExternalTerminalComponent> ent, ref RMCARESExternalLogin args)
    {
        if (ent.Comp.PortableLog is { } logType)
        {
            if (!_net.IsServer || !TryGetPortableCard(ent, args.Actor, logType, out var portableCard))
                return;

            ResetPortableSession(ent);
            ent.Comp.PortableLoginCard = portableCard;
        }

        SetAres(ent);
        if (!_idCard.TryFindIdCard(args.Actor, out var idCard) || !TryComp<AccessComponent>(idCard, out var access) ||
            idCard.Comp.FullName == null || idCard.Comp._jobTitle == null || !_iffSystem.HasFaction(idCard, ent.Comp.Faction))
            return;

        _core.CreateARESLog(ent.Comp.Faction,
            CoreLog,
            $"{idCard.Comp.FullName}'s ID card was used to log into the ARES system.");

        ent.Comp.LoggedIn = true;
        ent.Comp.Accesses = ent.Comp.PortableLog != null ? [LogAccess] : access.Tags;
        ent.Comp.LoggedInUser = $"{idCard.Comp.FullName} ({idCard.Comp._jobTitle})";

        // logs are special...
        if (ent.Comp.ShowsLogs)
        {
            //This compares the stored ID card data and determines what log types you can view.
            foreach (var availableLog in LogTypes)
            {
                if (ent.Comp.PortableLog is { } selectedLog && availableLog != selectedLog)
                    continue;

                var logPermission = availableLog.Get(_prototypes, _componentFactory).Permissions;
                if (logPermission == null || logPermission.Count == 0)
                {
                    ent.Comp.ShownLogs.Add(availableLog);
                    continue;
                }

                foreach (var permission in ent.Comp.Accesses)
                {
                    if (!logPermission.Contains(permission))
                        continue;

                    ent.Comp.ShownLogs.Add(availableLog);
                    break;
                }
            }
        }

        Dirty(ent);
    }

    private void OnBeforeActivatableUIOpen(Entity<ARESExternalTerminalComponent> ent,
        ref BeforeActivatableUIOpenEvent args)
    {
        SetAres(ent);
    }

    private void OnMapInit(Entity<ARESExternalTerminalComponent> ent, ref MapInitEvent args)
    {
        SetAres(ent);
    }

    private void SetAres(Entity<ARESExternalTerminalComponent> ent)
    {
        if (ent.Comp.ARESCore == null)
        {
            _core.TryGetARES(ent.Comp.Faction, out var ares);
            if (ares != null)
            {
                ent.Comp.ARESCore = ares.Value;
                Dirty(ent);
            }
        }
    }
}
