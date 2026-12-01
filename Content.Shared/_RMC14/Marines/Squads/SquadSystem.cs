using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Content.Shared._RMC14.Admin;
using Content.Shared._RMC14.Chat;
using Content.Shared._RMC14.Commendations;
using Content.Shared._RMC14.Recommendation;
using Content.Shared._RMC14.Cryostorage;
using Content.Shared._RMC14.Inventory;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.Orders;
using Content.Shared._RMC14.Pointing;
using Content.Shared._RMC14.Roles;
using Content.Shared._RMC14.Tracker;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Chat;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Dataset;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Storage;
using Content.Shared.GameTicking;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Marines.Squads;

public sealed class SquadSystem : EntitySystem
{
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly IComponentFactory _compFactory = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly EncryptionKeySystem _encryptionKey = default!;
    [Dependency] private readonly EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private readonly SharedIdCardSystem _id = default!;
    [Dependency] private readonly SharedCMInventorySystem _cmInventory = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedJobSystem _job = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedMarineSystem _marine = default!;
    [Dependency] private readonly SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private readonly SharedMarineOrdersSystem _marineOrders = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedAwardRecommendationSystem _awardRecommendation = default!;
    [Dependency] private readonly SharedRMCBanSystem _rmcBan = default!;
    [Dependency] private readonly SharedCMChatSystem _rmcChat = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private static readonly ProtoId<JobPrototype> SquadLeaderJob = "CMSquadLeader";
    private static readonly ProtoId<JobPrototype> IntelOfficerJob = "CMIntelOfficer";
    public static readonly EntProtoId<SquadTeamComponent> EchoSquadId = "SquadEcho";

    public ImmutableArray<EntityPrototype> SquadPrototypes { get; private set; }
    public ImmutableArray<JobPrototype> SquadRolePrototypes { get; private set; }

    private readonly HashSet<EntityUid> _membersToUpdate = new();

    private EntityQuery<RMCMapToSquadComponent> _mapToSquadQuery;
    private EntityQuery<OriginalRoleComponent> _originalRoleQuery;
    private EntityQuery<SquadArmorWearerComponent> _squadArmorWearerQuery;
    private EntityQuery<SquadMemberComponent> _squadMemberQuery;
    private EntityQuery<SquadTeamComponent> _squadTeamQuery;

    public override void Initialize()
    {
        _mapToSquadQuery = GetEntityQuery<RMCMapToSquadComponent>();
        _originalRoleQuery = GetEntityQuery<OriginalRoleComponent>();
        _squadArmorWearerQuery = GetEntityQuery<SquadArmorWearerComponent>();
        _squadMemberQuery = GetEntityQuery<SquadMemberComponent>();
        _squadTeamQuery = GetEntityQuery<SquadTeamComponent>();

        SubscribeLocalEvent<SquadArmorComponent, GetEquipmentVisualsEvent>(OnSquadArmorGetVisuals, after: [typeof(ClothingSystem)]);

        SubscribeLocalEvent<SquadMemberComponent, MapInitEvent>(OnSquadMemberMapInit);
        SubscribeLocalEvent<SquadMemberComponent, ComponentRemove>(OnSquadMemberRemove);
        SubscribeLocalEvent<SquadMemberComponent, EntityTerminatingEvent>(OnSquadMemberTerminating);
        SubscribeLocalEvent<SquadMemberComponent, MobStateChangedEvent>(OnSquadMemberMobStateChanged);
        SubscribeLocalEvent<SquadMemberComponent, PlayerAttachedEvent>(OnSquadMemberPlayerAttached);
        SubscribeLocalEvent<SquadMemberComponent, PlayerDetachedEvent>(OnSquadMemberPlayerDetached);
        SubscribeLocalEvent<SquadMemberComponent, GetMarineIconEvent>(OnSquadRoleGetIcon, after: [typeof(SharedMarineSystem)]);
        SubscribeLocalEvent<SquadMemberComponent, EnteredCryostorageEvent>(OnSquadMemberEnteredCryo);
        SubscribeLocalEvent<SquadMemberComponent, LeftCryostorageEvent>(OnSquadMemberLeftCryo);
        SubscribeLocalEvent<SquadMemberComponent, GetMarineSquadNameEvent>(OnSquadRoleGetName);

        SubscribeLocalEvent<SquadLeaderComponent, ComponentRemove>(OnSquadLeaderRemoved);
        SubscribeLocalEvent<SquadLeaderComponent, EntityTerminatingEvent>(OnSquadLeaderTerminating);
        SubscribeLocalEvent<SquadLeaderComponent, GetMarineIconEvent>(OnSquadLeaderGetMarineIcon, after: [typeof(SharedMarineSystem)]);

        SubscribeLocalEvent<SquadLeaderHeadsetComponent, EncryptionChannelsChangedEvent>(OnSquadLeaderHeadsetChannelsChanged, before: [typeof(SharedHeadsetSystem)]);
        SubscribeLocalEvent<SquadLeaderHeadsetComponent, EntityTerminatingEvent>(OnSquadLeaderHeadsetTerminating);

        SubscribeLocalEvent<AssignSquadComponent, PlayerSpawnCompleteEvent>(OnAssignSquadPlayerSpawnComplete);

        SubscribeLocalEvent<SquadMemberAddedEvent>(OnSquadMemberAdded);

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        RefreshSquadPrototypes();
    }

    private void OnSquadArmorGetVisuals(Entity<SquadArmorComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (_inventory.TryGetSlot(args.Equipee, args.Slot, out var slot) &&
            (slot.SlotFlags & ent.Comp.Slot) == 0)
        {
            return;
        }

        if (!_squadMemberQuery.TryComp(args.Equipee, out var member) ||
            !_squadArmorWearerQuery.TryComp(args.Equipee, out var wearer))
        {
            return;
        }

        if (member.BlacklistedSquadArmor.Contains(ent.Comp.Layer))
            return;

        var rsi = wearer.Leader ? ent.Comp.LeaderRsi : ent.Comp.Rsi;
        var layer = $"enum.{nameof(SquadArmorLayers)}.{ent.Comp.Layer}";
        if (args.Layers.Any(l => l.Item1 == layer))
            return;

        args.Layers.Add((layer, new PrototypeLayerData
        {
            RsiPath = rsi.RsiPath.ToString(),
            State = rsi.RsiState,
            Color = member.BackgroundColor,
            Visible = true,
        }));
    }

    private void OnSquadMemberMapInit(Entity<SquadMemberComponent> ent, ref MapInitEvent args)
    {
        _membersToUpdate.Add(ent);
    }

    private void OnSquadMemberRemove(Entity<SquadMemberComponent> ent, ref ComponentRemove args)
    {
        if (_squadTeamQuery.TryComp(ent.Comp.Squad, out var team))
            team.Members.Remove(ent);
    }

    private void OnSquadMemberTerminating(Entity<SquadMemberComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_squadTeamQuery.TryComp(ent.Comp.Squad, out var team))
            team.Members.Remove(ent);
    }

    private void OnSquadMemberMobStateChanged(Entity<SquadMemberComponent> ent, ref MobStateChangedEvent args)
    {
        if (ent.Comp.Squad is not { } squad)
            return;

        var ev = new SquadMemberUpdatedEvent(squad);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnSquadMemberPlayerAttached(Entity<SquadMemberComponent> ent, ref PlayerAttachedEvent args)
    {
        if (ent.Comp.Squad is not { } squad)
            return;

        var ev = new SquadMemberUpdatedEvent(squad);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnSquadMemberPlayerDetached(Entity<SquadMemberComponent> ent, ref PlayerDetachedEvent args)
    {
        if (ent.Comp.Squad is not { } squad)
            return;

        var ev = new SquadMemberUpdatedEvent(squad);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnSquadRoleGetIcon(Entity<SquadMemberComponent> member, ref GetMarineIconEvent args)
    {
        args.Background = member.Comp.Background;
        args.BackgroundColor = member.Comp.BackgroundColor;
    }

    private void OnSquadRoleGetName(Entity<SquadMemberComponent> member, ref GetMarineSquadNameEvent args)
    {
        if (TryGetMemberSquad(member.Owner, out var squadTeam))
            args.SquadName = Name(squadTeam);

        var jobId = _originalRoleQuery.CompOrNull(member)?.Job;

        if (_prototypes.TryIndex(jobId, out var jobProto))
        {
            args.RoleName = jobProto.LocalizedName;
        }
        else if (_mind.TryGetMind(member, out var mindId, out _) &&
                 _job.MindTryGetJobName(mindId, out var name))
        {
            args.RoleName = name;
        }
    }

    private void OnSquadMemberEnteredCryo(Entity<SquadMemberComponent> ent, ref EnteredCryostorageEvent args)
    {
        if (!_originalRoleQuery.TryComp(ent, out var role) || role.Job is not { } jobId)
            return;

        if (!_squadTeamQuery.TryComp(ent.Comp.Squad, out var squad) ||
            !squad.Roles.TryGetValue(jobId, out var roles) ||
            roles <= 0)
        {
            return;
        }

        squad.Roles[jobId] = roles - 1;
    }

    private void OnSquadMemberLeftCryo(Entity<SquadMemberComponent> ent, ref LeftCryostorageEvent args)
    {
        if (!_originalRoleQuery.TryComp(ent, out var role) || role.Job is not { } jobId)
            return;

        if (!_squadTeamQuery.TryComp(ent.Comp.Squad, out var squad) ||
            !squad.Roles.TryGetValue(jobId, out var roles))
        {
            return;
        }

        squad.Roles[jobId] = roles + 1;

        if (IsSquadLeader(jobId))
            TryRestoreOfficialSquadLeader(ent, (ent.Comp.Squad!.Value, squad), false);
    }

    private void OnSquadLeaderRemoved(Entity<SquadLeaderComponent> ent, ref ComponentRemove args)
    {
        // Disable recommendation ability when squad leader is demoted
        _awardRecommendation.SetCanRecommend(ent, false);
    }

    private void OnSquadLeaderTerminating(Entity<SquadLeaderComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Headset is { } headset)
            RemCompDeferred<SquadLeaderHeadsetComponent>(headset);
    }

    private void OnSquadLeaderGetMarineIcon(Entity<SquadLeaderComponent> ent, ref GetMarineIconEvent args)
    {
        args.Icon = ent.Comp.Icon;
    }

    private void OnSquadLeaderHeadsetChannelsChanged(Entity<SquadLeaderHeadsetComponent> ent, ref EncryptionChannelsChangedEvent args)
    {
        foreach (var channel in ent.Comp.Channels)
        {
            args.Component.Channels.Add(channel);
        }
    }

    private void OnSquadLeaderHeadsetTerminating(Entity<SquadLeaderHeadsetComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp(ent.Comp.Leader, out SquadLeaderComponent? leader))
        {
            leader.Headset = null;
            Dirty(ent.Comp.Leader, leader);
        }
    }

    private void OnSquadMemberAdded(ref SquadMemberAddedEvent ev)
    {
        if (_net.IsClient)
            return;

        // Get squad objectives
        var squadTeam = ev.Squad.Comp;
        if (squadTeam.Objectives.Count == 0)
            return;

        // Check if member has ActorComponent (player is attached)
        if (!TryComp(ev.Member, out ActorComponent? actor))
            return;

        var objectivesText = new List<string>();
        foreach (var (objectiveType, objectiveText) in squadTeam.Objectives)
        {
            if (string.IsNullOrWhiteSpace(objectiveText))
                continue;

            var objectiveName = objectiveType switch
            {
                SquadObjectiveType.Primary => Loc.GetString("rmc-overwatch-console-objective-primary"),
                SquadObjectiveType.Secondary => Loc.GetString("rmc-overwatch-console-objective-secondary"),
                _ => objectiveType.ToString()
            };

            objectivesText.Add($"{objectiveName}: {objectiveText}");
        }

        if (objectivesText.Count > 0)
        {
            var message = Loc.GetString("rmc-overwatch-console-objectives",
                ("objectives", string.Join("\n", objectivesText)));
            _rmcChat.ChatMessageToOne(message, ev.Member, ChatChannel.Radio);
        }
    }

    private void OnAssignSquadPlayerSpawnComplete(Entity<AssignSquadComponent> ent, ref PlayerSpawnCompleteEvent args)
    {
        if (ent.Comp.Squad is { } squadId)
        {
            if (TryEnsureSquad(squadId, out var squad))
            {
                AssignSquad(ent, (squad.Owner, squad.Comp), args.JobId);
                return;
            }
        }

        var query = EntityQueryEnumerator<SquadTeamComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!_entityWhitelist.IsWhitelistPass(ent.Comp.Whitelist, uid))
                continue;

            AssignSquad(ent, (uid, comp), args.JobId);
        }
    }

    private void SearchForMappedItems(Entity<SquadMemberComponent> user, EntityUid squad)
    {
        if (!_inventory.TryGetContainerSlotEnumerator(user.Owner, out var slots, SlotFlags.All))
            return;

        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } slotEntity)
                continue;

            if (_mapToSquadQuery.TryComp(slotEntity, out var mapToSquad))
            {
                MapToSquad((slotEntity, mapToSquad), user, squad);
            }
            else if (TryComp<StorageComponent>(slotEntity, out var storage))
            {
                foreach (var contained in storage.Container.ContainedEntities)
                {
                    if (!_mapToSquadQuery.TryComp(contained, out var mapToSquadStorage))
                        continue;

                    MapToSquad((contained, mapToSquadStorage), user, squad);
                }
            }
            else if (TryComp(slotEntity, out EncryptionKeyHolderComponent? holder))
            {
                _encryptionKey.UpdateChannels(slotEntity, holder);
                break;
            }
        }
    }

    private void MapToSquad(Entity<RMCMapToSquadComponent> ent, EntityUid user, EntityUid squad)
    {
        if (_net.IsClient)
            return;

        EntProtoId? item = null;

        if (CompOrNull<MetaDataComponent>(squad)?.EntityPrototype is { } squadPrototype &&
            ent.Comp.Map.TryGetValue(squadPrototype.ID, out var mapped))
        {
            item = mapped;
        }

        if (item.HasValue)
        {
            var newItem = SpawnNextToOrDrop(item, user);

            if (TryComp<ClothingComponent>(newItem, out var clothing))
            {
                if (!_cmInventory.TryEquipClothing(user, (newItem, clothing), false))
                    _hands.TryPickupAnyHand(user, newItem);
            }
        }

        QueueDel(ent);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (ev.WasModified<EntityPrototype>() || ev.WasModified<JobPrototype>())
            RefreshSquadPrototypes();
    }

    private void RefreshSquadPrototypes()
    {
        var entBuilder = ImmutableArray.CreateBuilder<EntityPrototype>();
        foreach (var entity in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (entity.HasComponent<SquadTeamComponent>())
                entBuilder.Add(entity);
        }

        entBuilder.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        SquadPrototypes = entBuilder.ToImmutable();

        var jobBuilder = ImmutableArray.CreateBuilder<JobPrototype>();
        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>())
        {
            if (job.HasSquad)
                jobBuilder.Add(job);
        }

        if (_prototypes.TryIndex(IntelOfficerJob, out var intelJob))
            jobBuilder.Add(intelJob);

        SquadRolePrototypes = jobBuilder.ToImmutable();
    }

    public bool TryGetSquad(EntProtoId prototype, out Entity<SquadTeamComponent> squad)
    {
        var squadQuery = EntityQueryEnumerator<SquadTeamComponent, MetaDataComponent>();
        while (squadQuery.MoveNext(out var uid, out var team, out var metaData))
        {
            if (metaData.EntityPrototype?.ID != prototype.Id)
                continue;

            squad = (uid, team);
            return true;
        }

        squad = default;
        return false;
    }

    public bool TryGetMemberSquad(Entity<SquadMemberComponent?> member, out Entity<SquadTeamComponent> squad)
    {
        squad = default;
        if (!Resolve(member, ref member.Comp, false))
            return false;

        if (!TryComp(member.Comp.Squad, out SquadTeamComponent? team))
            return false;

        squad = (member.Comp.Squad.Value, team);
        return true;
    }

    /// <summary>
    /// Gets the squad name for a given marine entity. Returns null if the marine is not in a squad.
    /// </summary>
    public string? GetSquadName(EntityUid marine)
    {
        if (TryGetMemberSquad((marine, null), out var squad))
            return Name(squad);

        return null;
    }

    /// <summary>
    /// Notifies systems that cache squad member presentation data after a role title or icon override changes.
    /// </summary>
    public void NotifyMemberUpdated(Entity<SquadMemberComponent?> member)
    {
        if (!Resolve(member, ref member.Comp, false) ||
            member.Comp.Squad is not { } squad)
        {
            return;
        }

        var ev = new SquadMemberUpdatedEvent(squad);
        RaiseLocalEvent(member.Owner, ref ev);
    }

    public bool HasSquad(EntProtoId id)
    {
        return TryGetSquad(id, out _);
    }

    public bool TryEnsureSquad(EntProtoId id, out Entity<SquadTeamComponent> squad)
    {
        if (!_prototypes.TryIndex(id, out var prototype) ||
            !prototype.HasComponent<SquadTeamComponent>(_compFactory))
        {
            squad = default;
            return false;
        }

        if (TryGetSquad(id, out squad))
            return true;

        var squadEnt = Spawn(id);
        if (!TryComp(squadEnt, out SquadTeamComponent? squadComp))
        {
            Log.Error($"Squad entity prototype {id} had {nameof(SquadTeamComponent)}, but none found on entity {ToPrettyString(squadEnt)}");
            return false;
        }

        squad = (squadEnt, squadComp);
        return true;
    }

    public int GetSquadMembersAlive(Entity<SquadTeamComponent> team)
    {
        var count = 0;
        var members = EntityQueryEnumerator<SquadMemberComponent>();
        while (members.MoveNext(out var uid, out var member))
        {
            if (member.Squad == team && !_mobState.IsDead(uid))
                count++;
        }

        return count;
    }

    public void AssignSquad(EntityUid marine, Entity<SquadTeamComponent?> team, ProtoId<JobPrototype>? job)
    {
        if (!Resolve(team, ref team.Comp))
            return;

        var member = EnsureComp<SquadMemberComponent>(marine);
        var oldSquadId = member.Squad;
        var role = job ?? _originalRoleQuery.CompOrNull(marine)?.Job;
        if (_squadTeamQuery.TryComp(oldSquadId, out var oldSquad))
        {
            oldSquad.Members.Remove(marine);

            if (role != null)
            {
                if (oldSquad.Roles.TryGetValue(role.Value, out var oldJobs) &&
                    oldJobs > 0)
                {
                    oldSquad.Roles[role.Value] = oldJobs - 1;
                }
            }
        }

        member.Squad = team;
        member.Background = team.Comp.Background;
        member.BackgroundColor = team.Comp.Color;
        member.AccessibleBackgroundColor = team.Comp.AccessibleColor;
        member.BlacklistedSquadArmor = team.Comp.BlacklistedSquadArmor;
        Dirty(marine, member);

        var grant = EnsureComp<SquadGrantAccessComponent>(marine);
        grant.AccessLevels = team.Comp.AccessLevels;

        if (_prototypes.TryIndex(job, out var jobProto))
        {
            grant.RoleName = $"{Name(team)} {jobProto.LocalizedName}";
        }
        else if (_mind.TryGetMind(marine, out var mindId, out _) &&
                 _job.MindTryGetJobName(mindId, out var name))
        {
            MarineSetTitle(marine, $"{Name(team)} {name}");
        }

        Dirty(marine, grant);

        team.Comp.Members.Add(marine);
        if (role != null)
        {
            team.Comp.Roles.TryGetValue(role.Value, out var roles);
            team.Comp.Roles[role.Value] = roles + 1;
        }

        var ev = new SquadMemberUpdatedEvent(team);
        RaiseLocalEvent(marine, ref ev);

        if (oldSquadId != null && oldSquad != null)
        {
            var removeEv = new SquadMemberRemovedEvent((oldSquadId.Value, oldSquad), marine);
            RaiseLocalEvent(marine, ref removeEv, true);
        }

        var addEv = new SquadMemberAddedEvent((team, team.Comp), marine);
        RaiseLocalEvent(marine, ref addEv, true);

        if (Prototype(team)?.ID is { } squadProto)
            _appearance.SetData(marine, SquadVisuals.Squad, squadProto);

        UpdateSquadTitle(marine);

        // Search for any squad-specific items to map
        SearchForMappedItems((marine, member), member.Squad.Value);

        if (role is { } squadLeaderRole && IsSquadLeader(squadLeaderRole))
            TryRestoreOfficialSquadLeader((marine, member), (team.Owner, team.Comp), oldSquadId != team.Owner);
    }

    public void RemoveSquad(EntityUid marine, ProtoId<JobPrototype>? job)
    {
        RemComp<SquadLeaderComponent>(marine);
        if (!TryComp<SquadMemberComponent>(marine, out var member))
            return;

        var oldSquadId = member.Squad;
        var role = job ?? _originalRoleQuery.CompOrNull(marine)?.Job;
        if (_squadTeamQuery.TryComp(oldSquadId, out var oldSquad))
        {
            oldSquad.Members.Remove(marine);

            if (role != null)
            {
                if (oldSquad.Roles.TryGetValue(role.Value, out var oldJobs) &&
                    oldJobs > 0)
                {
                    oldSquad.Roles[role.Value] = oldJobs - 1;
                }
            }
        }

        RemComp<SquadMemberComponent>(marine);
        if (oldSquadId != null && oldSquad != null)
        {
            var removeEv = new SquadMemberRemovedEvent((oldSquadId.Value, oldSquad), marine);
            RaiseLocalEvent(marine, ref removeEv, true);
        }
    }

    public void UpdateSquadTitle(EntityUid marine)
    {
        var title = GetSquadTitle(marine);
        if (title != string.Empty)
            MarineSetTitle(marine, title);
    }

    public string GetSquadTitle(EntityUid marine)
    {
        if (TryComp<SquadNameOverrideComponent>(marine, out var overrideComp))
            return Loc.GetString(overrideComp.Name);

        var ev = new GetMarineSquadNameEvent();
        RaiseLocalEvent(marine, ref ev);
        return $"{ev.SquadName} {ev.RoleName}".Trim();
    }

    public void MarineSetTitle(EntityUid marine, string title)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(marine))
        {
            if (TryComp(item, out IdCardComponent? idCard))
                _id.TryChangeJobTitle(item, title, idCard);
        }
    }

    public void RefreshSquad(Entity<SquadTeamComponent?> squad)
    {
        if (!_squadTeamQuery.Resolve(squad, ref squad.Comp, false))
            return;

        var toRemove = new List<EntityUid>();
        foreach (var member in squad.Comp.Members)
        {
            if (TerminatingOrDeleted(member) ||
                !_squadMemberQuery.TryComp(member, out var memberComp) ||
                memberComp.Squad != squad)
            {
                toRemove.Add(member);
            }
        }

        squad.Comp.Members.ExceptWith(toRemove);
        Dirty(squad);

        foreach (var member in toRemove)
        {
            var ev = new SquadMemberUpdatedEvent(squad);
            RaiseLocalEvent(member, ref ev);

            var squadEv = new SquadMemberRemovedEvent((squad, squad.Comp), member);
            RaiseLocalEvent(member, ref squadEv, true);
        }
    }

    public bool IsInSquad(Entity<SquadMemberComponent?> member, EntProtoId<SquadTeamComponent> squad)
    {
        if (!Resolve(member, ref member.Comp, false))
            return false;

        return member.Comp.Squad is { } memberSquad && Prototype(memberSquad)?.ID == squad.Id;
    }

    public bool IsInSquad(Entity<SquadMemberComponent?> member, EntityUid squad)
    {
        if (!Resolve(member, ref member.Comp, false))
            return false;

        return member.Comp.Squad is { } memberSquad && memberSquad == squad;
    }

    private void AnnounceSquadLeader(Entity<SquadMemberComponent> leader)
    {
        if (leader.Comp.Squad is not { } squad ||
            Prototype(squad) is not { } squadProto)
        {
            return;
        }

        _marineAnnounce.AnnounceSquad(
            Loc.GetString("rmc-overwatch-console-new-squad-leader-announce", ("leaderName", Name(leader))),
            squadProto.ID);
    }

    private void DemoteSquadLeader(Entity<SquadLeaderComponent> leader)
    {
        if (leader.Comp.Headset is { } headset)
        {
            RemComp<SquadLeaderHeadsetComponent>(headset);
            if (TryComp(headset, out EncryptionKeyHolderComponent? holder))
                _encryptionKey.UpdateChannels(headset, holder);
        }

        if (TryComp(leader, out MarineComponent? marine) &&
            Equals(marine.Icon, leader.Comp.Icon))
        {
            _marine.ClearIcon((leader, marine));
        }

        if (TryComp(leader, out MarineOrdersComponent? orders) &&
            !orders.Intrinsic)
        {
            RemCompDeferred<MarineOrdersComponent>(leader);
        }

        RemComp<SquadLeaderComponent>(leader);

        if (TryComp(leader, out RMCTrackableComponent? trackable) &&
            !trackable.Intrinsic)
        {
            RemComp<RMCTrackableComponent>(leader);
        }

        if (TryComp(leader, out RMCPointingComponent? pointing) &&
            !pointing.Intrinsic)
        {
            RemCompDeferred<RMCPointingComponent>(leader);
        }

        NotifyMemberUpdated(leader.Owner);
    }

    private bool IsActiveOfficialSquadLeader(EntityUid leader)
    {
        return _originalRoleQuery.TryComp(leader, out var role) &&
               role.Job == SquadLeaderJob &&
               (!TryComp<CryostorageContainedComponent>(leader, out var cryo) || cryo.Cryostorage == null);
    }

    private void ReconcileSquadLeaders(Entity<SquadTeamComponent> squad, EntityUid canonicalLeader)
    {
        var leaders = EntityQueryEnumerator<SquadLeaderComponent, SquadMemberComponent>();
        while (leaders.MoveNext(out var uid, out var leader, out var member))
        {
            if (uid == canonicalLeader || member.Squad != squad.Owner)
                continue;

            DemoteSquadLeader((uid, leader));
        }
    }

    private bool SetSquadLeader(Entity<SquadMemberComponent> leader, SpriteSpecifier.Rsi icon)
    {
        var changed = !HasComp<SquadLeaderComponent>(leader);

        var leaders = EntityQueryEnumerator<SquadLeaderComponent, SquadMemberComponent>();
        while (leaders.MoveNext(out var uid, out var otherLeader, out var member))
        {
            if (uid == leader.Owner || member.Squad != leader.Comp.Squad)
                continue;

            changed = true;
            DemoteSquadLeader((uid, otherLeader));
        }

        var newLeader = EnsureComp<SquadLeaderComponent>(leader);
        newLeader.Icon = icon;

        EnsureComp<RMCAwardRecommendationComponent>(leader);
        _awardRecommendation.SetCanRecommend(leader, true);

        if (!EnsureComp(leader, out MarineOrdersComponent orders))
        {
            orders.Intrinsic = false;
            Dirty(leader, orders);
            _marineOrders.StartActionUseDelay((leader, orders));
        }

        if (!EnsureComp(leader, out RMCTrackableComponent trackable))
        {
            trackable.Intrinsic = false;
            Dirty(leader, trackable);
        }

        if (!EnsureComp(leader, out RMCPointingComponent pointing))
        {
            pointing.Intrinsic = false;
            Dirty(leader, pointing);
        }

        var slots = _inventory.GetSlotEnumerator(leader.Owner, SlotFlags.EARS);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } contained)
                continue;

            if (TryComp(contained, out EncryptionKeyHolderComponent? holder))
            {
                newLeader.Headset = contained;
                EnsureComp<SquadLeaderHeadsetComponent>(contained);
                _encryptionKey.UpdateChannels(contained, holder);
                break;
            }
        }

        Dirty(leader, newLeader);
        NotifyMemberUpdated(leader.Owner);
        return changed;
    }

    private void TryRestoreOfficialSquadLeader(
        Entity<SquadMemberComponent> leader,
        Entity<SquadTeamComponent> squad,
        bool announceOnAssignment)
    {
        if (_net.IsClient)
            return;

        EntityUid? activeOfficialLeader = null;
        var leaders = EntityQueryEnumerator<SquadLeaderComponent, SquadMemberComponent>();
        while (leaders.MoveNext(out var uid, out _, out var member))
        {
            if (uid != leader.Owner &&
                member.Squad == squad.Owner &&
                IsActiveOfficialSquadLeader(uid))
            {
                activeOfficialLeader = uid;
                break;
            }
        }

        if (activeOfficialLeader is { } existingLeader)
        {
            Log.Warning($"Refused to assign official Squad Leader {ToPrettyString(leader)} to {ToPrettyString(squad)} because active official Squad Leader {ToPrettyString(existingLeader)} already leads the squad.");
            ReconcileSquadLeaders(squad, existingLeader);
            return;
        }

        if (!SetSquadLeader(leader, squad.Comp.LeaderIcon) && !announceOnAssignment)
            return;

        AnnounceSquadLeader(leader);
    }

    public bool TryStartAnnouncementCooldown(Entity<SquadTeamComponent> squad, out TimeSpan remaining)
    {
        var time = _timing.CurTime;
        if (time < squad.Comp.NextAnnouncement)
        {
            remaining = squad.Comp.NextAnnouncement - time;
            return false;
        }

        squad.Comp.NextAnnouncement = time + squad.Comp.AnnouncementCooldown;
        remaining = TimeSpan.Zero;
        return true;
    }

    public void PromoteSquadLeader(Entity<SquadMemberComponent?> toPromote, EntityUid user, SpriteSpecifier.Rsi icon)
    {
        if (HasComp<SquadLeaderComponent>(toPromote))
            return;

        if (_rmcBan.IsJobBanned(toPromote.Owner, SquadLeaderJob))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-marine-unfit-to-lead", ("marineName", Name(toPromote))), user, PopupType.MediumCaution);
            return;
        }

        if (_mobState.IsDead(toPromote))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-marine-is-kia-exclamation", ("marineName", Name(toPromote))), user, PopupType.MediumCaution);
            return;
        }

        if (!Resolve(toPromote, ref toPromote.Comp, false))
            return;

        SetSquadLeader((toPromote.Owner, toPromote.Comp), icon);

        NotifyMemberUpdated(toPromote);

        var squad = toPromote.Comp?.Squad;
        if (TryComp(toPromote, out ActorComponent? actor))
        {
            var squadStr = Exists(squad) ? $" for {Name(squad.Value)}" : string.Empty;
            var message = Loc.GetString("rmc-overwatch-console-promoted-to-leader", ("squadStr", squadStr));
            _rmcChat.ChatMessageToOne(ChatChannel.Local, message, message, default, false, actor.PlayerSession.Channel, Color.FromHex("#0084FF"), true);
        }

        if (Exists(squad) && Prototype(squad.Value) is { } squadProto)
        {
            _marineAnnounce.AnnounceSquad(Loc.GetString("rmc-overwatch-console-new-squad-leader-announce", ("leaderName", Name(toPromote))), squadProto.ID);
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-new-squad-leader-popup", ("leaderName", Name(toPromote)), ("squadName", Name(squad.Value))), user, PopupType.Medium);
        }
    }

    public bool AreInSameSquad(Entity<SquadMemberComponent?> one, Entity<SquadMemberComponent?> two)
    {
        if (!Resolve(one, ref one.Comp, false) ||
            !Resolve(two, ref two.Comp, false))
        {
            return false;
        }

        if (one.Comp.Squad == null)
            return false;

        return one.Comp.Squad == two.Comp.Squad;
    }

    public bool TryGetSquadLeader(Entity<SquadTeamComponent> squad, out Entity<SquadLeaderComponent> leader)
    {
        var leaders = EntityQueryEnumerator<SquadLeaderComponent, SquadMemberComponent>();
        while (leaders.MoveNext(out var uid, out var leaderComp, out var member))
        {
            if (member.Squad != squad)
                continue;

            leader = (uid, leaderComp);
            return true;
        }

        leader = default;
        return false;
    }

    public bool IsSquadLeader(ProtoId<JobPrototype> job)
    {
        return job == SquadLeaderJob;
    }

    public bool HasSpaceForRole(Entity<SquadTeamComponent> squad, ProtoId<JobPrototype> job)
    {
        if (!squad.Comp.MaxRoles.TryGetValue(job, out var maxRoles))
            return true;

        squad.Comp.Roles.TryGetValue(job, out var currentRoles);
        return currentRoles < maxRoles;
    }

    /// <summary>
    /// Returns the entities with the highest squad among the passed entities.
    /// Uses the specified squad hierarchy.
    /// </summary>
    /// <param name="entities">List of entities to be compared.</param>
    /// <param name="squadHierarchyId">ID of the dataset prototype with the order of squad precedence determined by the index. A non-empty <see cref="DatasetPrototype.Values"/> is expected.</param>
    /// <returns>
    /// List of entities with the highest squad. May be null if no entity has a valid squad. Will also return null and an error if the method is passed a dataset with empty values.
    /// </returns>
    public List<EntityUid>? GetEntitiesWithHighestSquad(List<EntityUid> entities, ProtoId<DatasetPrototype> squadHierarchyId)
    {
        var result = new List<EntityUid>();

        if (!_prototypes.TryIndex<DatasetPrototype>(squadHierarchyId, out var squadHierarchy))
            return null;

        var squadOrder = squadHierarchy.Values.ToList();
        if (squadOrder.Count == 0)
        {
            // The dataset cannot be empty, the person forgot to add values ​​to it
            Logger.Error($"The squad hierarchy dataset '{squadHierarchyId}' has an invalid value: empty. The highest squad cannot be determined.");
            return null;
        }

        var squadScores = new Dictionary<EntityUid, int>();
        var highestSquadIndex = -1;

        foreach (var candidate in entities)
        {
            if (!TryComp<SquadMemberComponent>(candidate, out var squadComp) || squadComp.Squad == null)
                continue;

            var squadIndex = squadComp.Squad != null && squadComp.Squad.ToString() != null
                ? squadOrder.IndexOf(squadComp.Squad.ToString()!)
                : -1;

            if (squadIndex == -1)
                continue;

            squadScores[candidate] = squadIndex;

            if (squadIndex > highestSquadIndex)
                highestSquadIndex = squadIndex;
        }

        if (highestSquadIndex == -1) // No valid squads found
            return null;

        result = squadScores
            .Where(pair => pair.Value == highestSquadIndex)
            .Select(pair => pair.Key)
            .ToList();

        return result;
    }

    public bool TryGetSquadMemberColor(EntityUid entity, out Color color, bool accessible = false)
    {
        color = default;

        if (!TryComp(entity, out SquadMemberComponent? comp))
            return false;

        color = accessible && comp.AccessibleBackgroundColor != null
            ? comp.AccessibleBackgroundColor.Value
            : comp.BackgroundColor;

        return true;
    }

    public void SetSquadMaxRole(Entity<SquadTeamComponent?> squad, ProtoId<JobPrototype> job, int amount)
    {
        if (!Resolve(squad, ref squad.Comp, false))
            return;

        squad.Comp.MaxRoles[job] = amount;
    }

    /// <summary>
    /// Gets all objectives for a squad.
    /// </summary>
    public Dictionary<SquadObjectiveType, string> GetSquadObjectives(Entity<SquadTeamComponent?> squad)
    {
        if (!Resolve(squad, ref squad.Comp, false))
            return new Dictionary<SquadObjectiveType, string>();

        return new Dictionary<SquadObjectiveType, string>(squad.Comp.Objectives);
    }

    /// <summary>
    /// Gets a specific objective for a squad.
    /// </summary>
    public bool TryGetSquadObjective(Entity<SquadTeamComponent?> squad, SquadObjectiveType type, out string objective)
    {
        objective = string.Empty;
        if (!Resolve(squad, ref squad.Comp, false))
            return false;

        if (squad.Comp.Objectives.TryGetValue(type, out var value))
        {
            objective = value ?? string.Empty;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Sets an objective for a squad.
    /// </summary>
    public void SetSquadObjective(Entity<SquadTeamComponent?> squad, SquadObjectiveType type, string objective)
    {
        if (!Resolve(squad, ref squad.Comp, false))
            return;

        if (string.IsNullOrWhiteSpace(objective))
        {
            squad.Comp.Objectives.Remove(type);
        }
        else
        {
            squad.Comp.Objectives[type] = objective;
        }

        Dirty(squad);

        var ev = new SquadObjectivesChangedEvent((squad.Owner, squad.Comp));
        RaiseLocalEvent(squad, ref ev, true);
    }

    /// <summary>
    /// Removes an objective from a squad.
    /// </summary>
    public void RemoveSquadObjective(Entity<SquadTeamComponent?> squad, SquadObjectiveType type)
    {
        if (!Resolve(squad, ref squad.Comp, false))
            return;

        squad.Comp.Objectives.Remove(type);
        Dirty(squad);

        var ev = new SquadObjectivesChangedEvent((squad.Owner, squad.Comp));
        RaiseLocalEvent(squad, ref ev, true);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<SquadGrantAccessComponent>();
        while (query.MoveNext(out var uid, out var grant))
        {
            if (grant.RoleName != null)
                UpdateSquadTitle(uid);

            foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
            {
                if (grant.AccessLevels.Length > 0 &&
                    TryComp(item, out AccessComponent? access))
                {
                    foreach (var level in grant.AccessLevels)
                    {
                        access.Tags.Add(level);
                    }

                    Dirty(item, access);
                }

                if (HasComp<IdCardComponent>(item) &&
                    !EnsureComp<IdCardOwnerComponent>(item, out var owner))
                {
                    owner.Id = uid;
                }
            }

            RemCompDeferred<SquadGrantAccessComponent>(uid);
        }

        foreach (var toUpdate in _membersToUpdate)
        {
            if (TerminatingOrDeleted(toUpdate))
                continue;

            if (!_squadMemberQuery.TryComp(toUpdate, out var member) ||
                !_squadTeamQuery.TryComp(member.Squad, out var squad))
            {
                continue;
            }

            squad.Members.Add(toUpdate);
        }

        _membersToUpdate.Clear();
    }
}
