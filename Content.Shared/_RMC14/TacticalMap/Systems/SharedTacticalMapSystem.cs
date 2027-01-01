using System.Linq;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Xenonids.Egg;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Inventory;
using Content.Shared.NPC.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.TacticalMap;

public abstract partial class SharedTacticalMapSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private XenoEvolutionSystem _evolution = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SquadSystem _squad = default!;
    [Dependency] protected SharedUserInterfaceSystem UI = default!;

    public int LineLimit { get; private set; }
    public int LabelLimit { get; private set; }
    public int LabelMaxLength { get; private set; }

    public override void Initialize()
    {
        SubscribeLocalEvent<TacticalMapUserComponent, OpenTacticalMapActionEvent>(OnUserOpenAction);
        SubscribeLocalEvent<TacticalMapUserComponent, OpenTacMapAlertEvent>(OnUserOpenAlert);
        SubscribeLocalEvent<TacticalMapUserComponent, TacticalMapCollectAccessEvent>(OnUserCollectAccess);

        SubscribeLocalEvent<TacticalMapComputerComponent, TacticalMapCollectAccessEvent>(OnComputerCollectAccess);

        SubscribeLocalEvent<InventoryComponent, TacticalMapCollectAccessEvent>(OnInventoryCollectAccess);
        SubscribeLocalEvent<GrantTacticalMapComponent, InventoryRelayedEvent<TacticalMapCollectAccessEvent>>(OnGrantCollectAccess);

        SubscribeLocalEvent<TacticalMapComponent, ComponentGetState>(OnMapGetState);
        SubscribeLocalEvent<TacticalMapLiveFeedComponent, ComponentGetState>(OnLiveFeedGetState);

        SubscribeLocalEvent<TacticalMapUserComponent, NewXenoEvolvedEvent>(OnXenoEvolved);
        SubscribeLocalEvent<TacticalMapUserComponent, XenoDevolvedEvent>(OnXenoDevolved);
        SubscribeLocalEvent<ReopenTacticalMapComponent, AfterNewXenoEvolvedEvent>(OnAfterXenoEvolved);

        Subs.CVar(_config, RMCCVars.RMCTacticalMapLineLimit, v => LineLimit = v, true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapLabelLimit, v => LabelLimit = v, true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapLabelMaxLength, v => LabelMaxLength = v, true);
    }

    private void OnUserOpenAction(Entity<TacticalMapUserComponent> ent, ref OpenTacticalMapActionEvent args)
    {
        ToggleUserMap(ent);
    }

    private void OnUserOpenAlert(Entity<TacticalMapUserComponent> ent, ref OpenTacMapAlertEvent args)
    {
        ToggleUserMap(ent);
    }

    private void OnXenoEvolved(Entity<TacticalMapUserComponent> ent, ref NewXenoEvolvedEvent args)
    {
        MaintainUserMapOpen(ent, args.OldXeno);
    }

    private void OnXenoDevolved(Entity<TacticalMapUserComponent> ent, ref XenoDevolvedEvent args)
    {
        MaintainUserMapOpen(ent, args.OldXeno);
    }

    private void MaintainUserMapOpen(Entity<TacticalMapUserComponent> newXeno, EntityUid oldXeno)
    {
        if (UI.IsUiOpen(oldXeno, TacticalMapUserUi.Key, oldXeno))
            EnsureComp<ReopenTacticalMapComponent>(newXeno);
    }

    private void OnAfterXenoEvolved(Entity<ReopenTacticalMapComponent> ent, ref AfterNewXenoEvolvedEvent args)
    {
        if (HasComp<TacticalMapUserComponent>(ent))
            UI.TryOpenUi(ent.Owner, TacticalMapUserUi.Key, ent);

        RemComp<ReopenTacticalMapComponent>(ent);
    }

    private void OnUserCollectAccess(Entity<TacticalMapUserComponent> ent, ref TacticalMapCollectAccessEvent args)
    {
        if (ent.Comp.AllChannels)
            args.AllChannels = true;

        if (ent.Comp.LiveUpdate || HasComp<TacMapLiveUpdateComponent>(ent))
            args.Live = true;

        if (TryComp(ent, out TacticalMapLiveUpdateOnOviComponent? ovi) && ovi.Enabled && _evolution.HasOvipositor())
            args.Live = true;

        if (TryComp(ent, out NpcFactionMemberComponent? factions))
            args.Factions.UnionWith(factions.Factions);

        if (TryComp(ent, out HiveMemberComponent? hive) && hive.Hive is { } hiveId)
            args.Hives.Add(hiveId);

        if (_squad.TryGetMemberSquad(ent.Owner, out var squad))
            args.Squads.Add(squad.Owner);
    }

    private void OnComputerCollectAccess(Entity<TacticalMapComputerComponent> ent, ref TacticalMapCollectAccessEvent args)
    {
        args.Factions.UnionWith(ent.Comp.Factions);
        args.SquadGroups.UnionWith(ent.Comp.SquadGroups);
        args.AllSquads |= ent.Comp.AllSquads;
        args.Live |= ent.Comp.LiveUpdate;
    }

    private void OnInventoryCollectAccess(Entity<InventoryComponent> ent, ref TacticalMapCollectAccessEvent args)
    {
        _inventory.RelayEvent(ent, ref args);
    }

    private void OnGrantCollectAccess(Entity<GrantTacticalMapComponent> ent, ref InventoryRelayedEvent<TacticalMapCollectAccessEvent> args)
    {
        if (ent.Comp.GrantMap)
            args.Args.Factions.UnionWith(ent.Comp.Factions);
    }

    private void OnMapGetState(Entity<TacticalMapComponent> ent, ref ComponentGetState args)
    {
        var comp = ent.Comp;

        // full state the 1st time, then only chunks changed since FromTick plus the key set for removals
        if (args.FromTick <= comp.CreationTick)
        {
            var chunks = new Dictionary<Vector2i, TacticalMapChunkData>(comp.Chunks.Count);
            foreach (var (index, chunk) in comp.Chunks)
            {
                chunks[index] = ToData(chunk);
            }

            args.State = new TacticalMapComponentState(
                comp.DisplayName,
                chunks,
                new Dictionary<Vector2i, string>(comp.AreaLabels),
                comp.HasBounds,
                comp.BoundsMin,
                comp.BoundsMax);
            return;
        }

        var modified = new Dictionary<Vector2i, TacticalMapChunkData>();
        foreach (var (index, chunk) in comp.Chunks)
        {
            if (chunk.LastUpdate < args.FromTick)
                continue;

            modified[index] = ToData(chunk);
        }

        args.State = new TacticalMapComponentDeltaState(
            comp.DisplayName,
            modified,
            new HashSet<Vector2i>(comp.Chunks.Keys),
            new Dictionary<Vector2i, string>(comp.AreaLabels),
            comp.HasBounds,
            comp.BoundsMin,
            comp.BoundsMax);
    }

    private void OnLiveFeedGetState(Entity<TacticalMapLiveFeedComponent> ent, ref ComponentGetState args)
    {
        var comp = ent.Comp;
        var channel = GetNetEntity(comp.Channel) ?? NetEntity.Invalid;

        // same delta scheme as the base map, per blip
        // The feed spawns with CreationTick at zero, so use the tick when we set its channel
        if (comp.Channel is null || args.FromTick <= comp.CreationTick || args.FromTick <= comp.ChannelAssignedTick)
        {
            args.State = new TacticalMapLiveFeedState(channel, new Dictionary<NetEntity, TacticalMapBlip>(comp.Blips));
            return;
        }

        var modified = new Dictionary<NetEntity, TacticalMapBlip>();
        foreach (var (key, tick) in comp.Modified)
        {
            if (tick < args.FromTick || !comp.Blips.TryGetValue(key, out var blip))
                continue;

            modified[key] = blip;
        }

        args.State = new TacticalMapLiveFeedDeltaState(channel, modified, new HashSet<NetEntity>(comp.Blips.Keys));
    }

    private static TacticalMapChunkData ToData(TacticalMapChunk chunk)
    {
        return new TacticalMapChunkData((uint[]) chunk.Colors.Clone(), (uint[]) chunk.Flags.Clone());
    }

    public TacticalMapCollectAccessEvent CollectAccess(EntityUid viewer)
    {
        // relayed to the ears slot so headsets can grant access
        var ev = new TacticalMapCollectAccessEvent(SlotFlags.EARS);
        RaiseLocalEvent(viewer, ref ev);
        return ev;
    }

    public bool TryGetViewer(EntityUid viewer, out IReadOnlyList<EntityUid> channels, out bool live)
    {
        if (TryComp(viewer, out TacticalMapComputerComponent? computer))
        {
            channels = computer.Channels;
            live = computer.Live;
            return true;
        }

        if (TryComp(viewer, out TacticalMapUserComponent? user))
        {
            channels = user.Channels;
            live = user.Live;
            return true;
        }

        channels = Array.Empty<EntityUid>();
        live = false;
        return false;
    }

    public bool IsOnViewerChannels(EntityUid viewer, EntityUid tracked)
    {
        if (!TryGetViewer(viewer, out var channels, out _) ||
            !TryComp(tracked, out ActiveTacticalMapTrackedComponent? active))
        {
            return false;
        }

        foreach (var channel in channels)
        {
            if (active.Channels.Contains(channel))
                return true;
        }

        return false;
    }

    public bool CanDraw(EntityUid actor, EntityUid viewer, EntityUid channel)
    {
        if (!HasComp<TacticalMapCanvasComponent>(channel))
            return false;

        if (!TryGetViewer(viewer, out var channels, out _) || !channels.Contains(channel))
            return false;

        if (TryComp(viewer, out TacticalMapComputerComponent? computer))
        {
            if (!computer.CanDraw || !_skills.HasSkill(actor, computer.Skill, computer.SkillLevel))
                return false;
        }
        // personal map can only be drawn on by its owner
        else if (!TryComp(viewer, out TacticalMapUserComponent? user) || !user.CanDraw || viewer != actor)
        {
            return false;
        }

        var ev = new TacticalMapCanDrawEvent(actor, channel);
        RaiseLocalEvent(viewer, ref ev);
        return !ev.Cancelled;
    }

    protected bool IsCoordinateGridPublisher(EntityUid actor, EntityUid viewer, TacticalMapChannelComponent channel)
    {
        return channel.Scope switch
        {
            TacticalMapChannelScope.Faction => HasComp<MarineCommunicationsComputerComponent>(viewer) &&
                TryComp(viewer, out TacticalMapComputerComponent? computer) &&
                computer.Factions.Contains(channel.Faction),
            TacticalMapChannelScope.Hive => viewer == actor &&
                HasComp<XenoOvipositorCapableComponent>(actor) &&
                TryComp(actor, out HiveMemberComponent? member) &&
                member.Hive is { } hive &&
                TryGetNetEntity(hive, out var owner) &&
                channel.OwnerId == owner,
            _ => false,
        };
    }

    public void OpenComputerMap(Entity<TacticalMapComputerComponent?> computer, EntityUid user)
    {
        if (!Resolve(computer, ref computer.Comp, false))
            return;

        UI.TryOpenUi(computer.Owner, TacticalMapComputerUi.Key, user);
    }

    public virtual void OpenViewer(EntityUid viewer, EntityUid actor)
    {
    }

    public virtual void CloseViewer(EntityUid viewer, EntityUid actor)
    {
    }

    public void SetIcon(Entity<TacticalMapIconComponent?> entity, SpriteSpecifier.Rsi? icon)
    {
        if (!Resolve(entity, ref entity.Comp, false) || Equals(entity.Comp.Icon, icon))
            return;

        entity.Comp.Icon = icon;
        Dirty(entity);
        RaiseIconChanged((entity, entity.Comp));
    }

    public void SetBackground(Entity<TacticalMapIconComponent?> entity, SpriteSpecifier.Rsi? background)
    {
        if (!Resolve(entity, ref entity.Comp, false) || Equals(entity.Comp.Background, background))
            return;

        entity.Comp.Background = background;
        Dirty(entity);
        RaiseIconChanged((entity, entity.Comp));
    }

    private void RaiseIconChanged(Entity<TacticalMapIconComponent> entity)
    {
        OnIconChanged(entity);

        var ev = new TacticalMapIconChangedEvent();
        RaiseLocalEvent(entity, ev);
    }

    protected virtual void OnIconChanged(Entity<TacticalMapIconComponent> ent)
    {
    }

    private void ToggleUserMap(Entity<TacticalMapUserComponent> user)
    {
        if (UI.IsUiOpen(user.Owner, TacticalMapUserUi.Key, user))
        {
            UI.CloseUi(user.Owner, TacticalMapUserUi.Key, user);
            return;
        }

        UI.TryOpenUi(user.Owner, TacticalMapUserUi.Key, user);
    }

    public static uint PackColor(Color color)
    {
        return unchecked((uint) color.ToArgb());
    }

    public static Color UnpackColor(uint packed)
    {
        return new Color(
            (byte) ((packed >> 16) & 0xFF),
            (byte) ((packed >> 8) & 0xFF),
            (byte) (packed & 0xFF),
            (byte) ((packed >> 24) & 0xFF));
    }
}
