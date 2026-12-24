using System.Numerics;
using Content.Client._RMC14.Medical.HUD;
using Content.Client._RMC14.NightVision;
using Content.Shared._RMC14.Mobs;
using Content.Shared._RMC14.Shields;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Despoiler.Hypertension;
using Content.Shared._RMC14.Xenonids.Energy;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Finesse;
using Content.Shared._RMC14.Xenonids.HiveTeam;
using Content.Shared._RMC14.Xenonids.Maturing;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Paratoxin;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Stacks;
using Content.Shared._RMC14.Xenonids.Rank;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rounding;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Robust.Shared.Utility.SpriteSpecifier;

namespace Content.Client._RMC14.Xenonids.Hud;

public sealed partial class XenoHudOverlay : Overlay
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly ContainerSystem _container;
    private readonly CMHealthIconsSystem _healthIcons;
    private readonly SharedXenoHiveSystem _hive;
    private readonly MobStateSystem _mobState;
    private readonly MobThresholdSystem _mobThresholds;
    private readonly SpriteSystem _sprite;
    private readonly TransformSystem _transform;
    private readonly XenoShieldSystem _shield;

    private readonly EntityQuery<DamageableComponent> _damageableQuery;
    private readonly EntityQuery<XenoParasiteComponent> _xenoParasiteQuery;
    private readonly EntityQuery<MobStateComponent> _mobStateQuery;
    private readonly EntityQuery<MobThresholdsComponent> _mobThresholdsQuery;
    private readonly EntityQuery<XenoEnergyComponent> _xenoEnergyQuery;
    private readonly EntityQuery<XenoMaturingComponent> _xenoMaturingQuery;
    private readonly EntityQuery<XenoPlasmaComponent> _xenoPlasmaQuery;
    private readonly EntityQuery<TransformComponent> _xformQuery;
    private readonly EntityQuery<XenoShieldComponent> _xenoShieldQuery;
    private readonly EntityQuery<EntityActiveInvisibleComponent> _invisQuery;
    private readonly EntityQuery<XenoComponent> _xenoQuery;
    private readonly EntityQuery<HiveTeamMemberComponent> _hiveTeamMemberQuery;
    private readonly EntityQuery<XenoDespoilerHypertensionComponent> _hyperQuery;

    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => _overlay.HasOverlay<NightVisionOverlay>()
        ? OverlaySpace.WorldSpace
        : OverlaySpace.WorldSpaceBelowFOV;

    private readonly ResPath _rsiPath = new("/Textures/_RMC14/Interface/xeno_hud.rsi");
    private readonly ResPath _rsiPathSlow = new("/Textures/_RMC14/Effects/xeno_stomp.rsi");
    private readonly ResPath _rsiPathFreeze = new("/Textures/_RMC14/Effects/xeno_freeze.rsi");
    private readonly ResPath _rsiPathParatoxin = new("/Textures/_RMC14/Interface/paratoxin_hud.rsi");
    private readonly ResPath _rsiPathHypertension = new("/Textures/_RMC14/Interface/Alerts/hypertension.rsi");

    private readonly int _maxDisplayRank = 9;

    public XenoHudOverlay()
    {
        IoCManager.InjectDependencies(this);

        _container = _entity.System<ContainerSystem>();
        _healthIcons = _entity.System<CMHealthIconsSystem>();
        _hive = _entity.System<SharedXenoHiveSystem>();
        _mobState = _entity.System<MobStateSystem>();
        _mobThresholds = _entity.System<MobThresholdSystem>();
        _sprite = _entity.System<SpriteSystem>();
        _transform = _entity.System<TransformSystem>();
        _shield = _entity.System<XenoShieldSystem>();

        _damageableQuery = _entity.GetEntityQuery<DamageableComponent>();
        _xenoParasiteQuery = _entity.GetEntityQuery<XenoParasiteComponent>();
        _mobStateQuery = _entity.GetEntityQuery<MobStateComponent>();
        _mobThresholdsQuery = _entity.GetEntityQuery<MobThresholdsComponent>();
        _xenoEnergyQuery = _entity.GetEntityQuery<XenoEnergyComponent>();
        _xenoMaturingQuery = _entity.GetEntityQuery<XenoMaturingComponent>();
        _xenoPlasmaQuery = _entity.GetEntityQuery<XenoPlasmaComponent>();
        _xformQuery = _entity.GetEntityQuery<TransformComponent>();
        _xenoShieldQuery = _entity.GetEntityQuery<XenoShieldComponent>();
        _invisQuery = _entity.GetEntityQuery<EntityActiveInvisibleComponent>();
        _xenoQuery = _entity.GetEntityQuery<XenoComponent>();
        _hiveTeamMemberQuery = _entity.GetEntityQuery<HiveTeamMemberComponent>();
        _hyperQuery = _entity.GetEntityQuery<XenoDespoilerHypertensionComponent>();

        _shader = _prototype.Index<ShaderPrototype>("unshaded").Instance();
        ZIndex = 1;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var isAdminGhost = _entity.TryGetComponent(_players.LocalEntity, out GhostComponent? ghost) &&
                           ghost.CanGhostInteract;
        var isXeno = _entity.HasComponent<XenoComponent>(_players.LocalEntity);
        var isGhost = false;

        if (!_entity.HasComponent<CMGhostXenoHudComponent>(_players.LocalEntity))
        {
            if (!isXeno && !isAdminGhost)
                return;
        }
        else
        {
            if (_entity.HasComponent<CMGhostXenoHudComponent>(_players.LocalEntity))
                isGhost = true;
            isXeno = true;
        }
        var handle = args.WorldHandle;
        var eyeRot = args.Viewport.Eye?.Rotation ?? default;

        var scaleMatrix = Matrix3x2.CreateScale(new Vector2(1, 1));
        var rotationMatrix = Matrix3Helpers.CreateRotation(-eyeRot);

        handle.UseShader(_shader);

        if (isXeno)
        {
            DrawBars(in args, scaleMatrix, rotationMatrix);
            if (!isGhost)
                DrawDeadIcon(in args, scaleMatrix, rotationMatrix);

            DrawAcidStacks(in args, scaleMatrix, rotationMatrix);
            DrawMarkedIcons(in args, scaleMatrix, rotationMatrix);
            DrawParatoxinStacks(in args, scaleMatrix, rotationMatrix);
            DrawRank(in args, scaleMatrix, rotationMatrix);
            DrawHiveTeamNumbers(in args, scaleMatrix, rotationMatrix);

            DrawSlow(in args, scaleMatrix, rotationMatrix);
            DrawStun(in args, scaleMatrix, rotationMatrix);
        }

        if (isXeno || isAdminGhost)
        {
            DrawInfectedIcon(in args, scaleMatrix, rotationMatrix);
            DrawSynthIcon(in args, scaleMatrix, rotationMatrix);
        }

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawHiveTeamNumbers(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var query = _entity.AllEntityQueryEnumerator<HiveTeamMemberComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var member, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var texture = _sprite.Frame0(member.Icon);

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var offset = (float) texture.Height / EyeManager.PixelsPerMeter;
            var yOffset = -(bounds.Height / 2f) - sprite.Offset.Y;
            var xOffset = (bounds.Width / 2f) + sprite.Offset.X - (float) texture.Width / EyeManager.PixelsPerMeter;
            handle.DrawTexture(texture, new Vector2(xOffset, yOffset), member.IconColor);
        }
    }

    private void DrawBars(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;

        var localEntity = _players.LocalEntity;
        var canSeeAllHives = localEntity == null ||
            (_entity.TryGetComponent(localEntity, out GhostComponent? ghost) && ghost.CanGhostInteract);

        var xenos = _entity.AllEntityQueryEnumerator<XenoComponent, SpriteComponent, TransformComponent>();
        while (xenos.MoveNext(out var uid, out var xeno, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (!canSeeAllHives && uid != localEntity && localEntity is { } local && !_hive.FromSameHiveOrAlly(local, uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            if (_mobStateQuery.TryComp(uid, out var mobState) &&
                _mobState.IsDead(uid, mobState))
            {
                continue;
            }

            UpdateHealth((uid, xeno, sprite, mobState), handle);
            UpdatePlasma((uid, xeno, sprite), handle);
            UpdateShields((uid, xeno, sprite), handle);
            UpdateEnergy((uid, xeno, sprite), handle);
            UpdateHypertension((uid, xeno, sprite), handle);
        }
    }

    private void DrawDeadIcon(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var icon = _healthIcons.GetDeadIcon().Icon;
        var handle = args.WorldHandle;
        var infected = _entity.AllEntityQueryEnumerator<MobStateComponent, SpriteComponent, TransformComponent>();
        while (infected.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (comp.CurrentState != MobState.Dead)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_xenoParasiteQuery.HasComp(uid))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void DrawAcidStacks(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var stacks = _entity
            .AllEntityQueryEnumerator<VictimXenoAcidStacksComponent, SpriteComponent, TransformComponent>();
        while (stacks.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var level = Math.Clamp(comp.Current, 0, 4);
            var icon = new Rsi(_rsiPath, $"acid_stacks{level}");
            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void DrawRank(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var ranks = _entity.EntityQueryEnumerator<XenoRankComponent, XenoComponent, SpriteComponent, TransformComponent>();
        while (ranks.MoveNext(out var uid, out var comp, out var xeno, out var sprite, out var xform))
        {
            if (comp.Rank < 2 || _xenoMaturingQuery.HasComp(uid))
                continue;

            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var displayRank = Math.Min(comp.Rank, _maxDisplayRank);

            var icon = new Rsi(_rsiPath, $"hudxenoupgrade{displayRank}");
            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var texW = (float)texture.Width / EyeManager.PixelsPerMeter;
            var texH = (float)texture.Height / EyeManager.PixelsPerMeter;
            var scale = xeno.HudRankIconScale;
            var scaledW = texW * scale;
            var scaledH = texH * scale;

            var xLeft = (bounds.Width + sprite.Offset.X) / 2f - texW * bounds.Width + xeno.HudOffset.X + xeno.HudRankIconOffset.X;
            var yTop = (bounds.Height + sprite.Offset.Y) / 2f - texH * bounds.Height + xeno.HudOffset.Y + texH + xeno.HudRankIconOffset.Y;

            handle.DrawTextureRect(texture, new Box2(xLeft, yTop - scaledH, xLeft + scaledW, yTop));
        }
    }

    private void DrawMarkedIcons(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var stacks = _entity
            .AllEntityQueryEnumerator<XenoMarkedComponent, SpriteComponent, TransformComponent>();

        while (stacks.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var icon = new Rsi(_rsiPath, (comp.IsCriticalTag ? $"prae_tag_yellow" : $"prae_tag"));
            var texture = _sprite.GetFrame(icon, _timing.CurTime - comp.TimeAdded, false);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float)texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float)texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void DrawParatoxinStacks(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var stacks = _entity
            .AllEntityQueryEnumerator<ParatoxinAffectedComponent, SpriteComponent, TransformComponent>();

        while (stacks.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var paraStacks = comp.Stacks;

            if (paraStacks < 0)
                paraStacks = 0;
            else if (paraStacks > comp.MaxStacks)
                paraStacks = comp.MaxStacks;

            var icon1 = new Rsi(_rsiPathParatoxin, $"bubble{Math.Min(2, paraStacks / 10) + 1}");
            var texture1 = _sprite.GetFrame(icon1, _timing.CurTime);

            var icon2 = new Rsi(_rsiPathParatoxin, $"{paraStacks}");
            var texture2 = _sprite.GetFrame(icon2, _timing.CurTime);

            var yOffset1 = (bounds.Height + sprite.Offset.Y) / 2f - (float)texture1.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset1 = (bounds.Width + sprite.Offset.X) / 2f - (float)texture1.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var yOffset2 = (bounds.Height + sprite.Offset.Y) / 2f - (float)texture2.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset2 = (bounds.Width + sprite.Offset.X) / 2f - (float)texture2.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position1 = new Vector2(xOffset1, yOffset1);
            handle.DrawTexture(texture1, position1);

            var position2 = new Vector2(xOffset2, yOffset2);
            handle.DrawTexture(texture2, position2);
        }
    }

    private void DrawSlow(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var slows = _entity
            .AllEntityQueryEnumerator<XenoSlowVisualsComponent, SpriteComponent, TransformComponent>();

        while (slows.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            if (_xenoQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var icon = new Rsi(_rsiPathSlow, $"stomp");
            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float)texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float)texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void DrawStun(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var slows = _entity
            .AllEntityQueryEnumerator<XenoImmobileVisualsComponent, SpriteComponent, TransformComponent>();

        while (slows.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            if (_xenoQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var icon = new Rsi(_rsiPathFreeze, $"freeze");
            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float)texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float)texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void DrawInfectedIcon(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var infected = _entity.AllEntityQueryEnumerator<VictimInfectedComponent, SpriteComponent, TransformComponent>();
        while (infected.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var level = Math.Min(comp.CurrentStage, comp.InfectedIcons.Length - 1);
            var icon = comp.InfectedIcons[level];
            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void DrawSynthIcon(in OverlayDrawArgs args, Matrix3x2 scaleMatrix, Matrix3x2 rotationMatrix)
    {
        var handle = args.WorldHandle;
        var synth = _entity.AllEntityQueryEnumerator<SynthComponent, SpriteComponent, TransformComponent>();
        while (synth.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            if (_container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            if (_invisQuery.HasComp(uid))
                continue;

            var bounds = sprite.Bounds;
            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);

            if (!bounds.Translated(worldPos).Intersects(args.WorldAABB))
                continue;

            var worldMatrix = Matrix3x2.CreateTranslation(worldPos);
            var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
            var matrix = Matrix3x2.Multiply(rotationMatrix, scaledWorld);
            handle.SetTransform(matrix);

            var icon = new Rsi(_rsiPath, $"fake_tall");
            var texture = _sprite.GetFrame(icon, _timing.CurTime);

            var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height;
            var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width;

            var position = new Vector2(xOffset, yOffset);
            handle.DrawTexture(texture, position);
        }
    }

    private void UpdateHealth(Entity<XenoComponent, SpriteComponent, MobStateComponent?> ent, DrawingHandleWorld handle)
    {
        var (uid, xeno, sprite, mobState) = ent;
        if (!_damageableQuery.TryComp(uid, out var damageable))
            return;

        var damage = damageable.TotalDamage;

        FixedPoint2? critThresholdNullable = null;
        FixedPoint2? deadThresholdNullable = null;
        if (_mobThresholdsQuery.TryComp(uid, out var mobThresholds))
        {
            _mobThresholds.TryGetThresholdForState(uid, MobState.Critical, out critThresholdNullable, mobThresholds);
            _mobThresholds.TryGetDeadThreshold(uid, out deadThresholdNullable, mobThresholds);
        }

        string state;
        if (_mobState.IsCritical(uid, mobState) ||
            _mobState.IsAlive(uid) &&
            critThresholdNullable != null &&
            damageable.TotalDamage > critThresholdNullable)
        {
            if (critThresholdNullable is not { } critThreshold || deadThresholdNullable is not { } deadThreshold)
                return;

            deadThreshold -= critThreshold;
            damage -= critThreshold;
            var level = ContentHelpers.RoundToLevels(damage.Double(), deadThreshold.Double(), 11);
            var name = level > 0 ? $"{level * 10}" : "1";
            state = $"xenohealth-{name}";
        }
        else
        {
            critThresholdNullable ??= deadThresholdNullable;
            if (critThresholdNullable == null)
                return;

            var level = ContentHelpers.RoundToLevels((critThresholdNullable - damage).Value.Double(), critThresholdNullable.Value.Double(), 11);
            var name = level > 0 ? $"{level * 10}" : "0";
            state = $"xenohealth{name}";
        }

        var icon = new Rsi(_rsiPath, state);
        var rsi = _resourceCache.GetResource<RSIResource>(icon.RsiPath).RSI;
        if (!rsi.TryGetState(icon.RsiState, out _))
            return;

        var texture = _sprite.GetFrame(icon, _timing.CurTime);

        var bounds = sprite.Bounds;
        var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height + xeno.HudOffset.Y;
        var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width + xeno.HudOffset.X;

        var position = new Vector2(xOffset, yOffset);
        handle.DrawTexture(texture, position);
    }

    private void UpdatePlasma(Entity<XenoComponent, SpriteComponent> ent, DrawingHandleWorld handle)
    {
        var (uid, xeno, sprite) = ent;
        if (!_xenoPlasmaQuery.TryComp(uid, out var comp) ||
            comp.MaxPlasma == 0)
        {
            return;
        }

        var plasma = comp.Plasma;
        var max = comp.MaxPlasma;
        var level = ContentHelpers.RoundToLevels(plasma.Double(), max, 11);
        var name = level > 0 ? $"{level * 10}" : "0";
        var state = $"plasma{name}";
        var icon = new Rsi(new ResPath("/Textures/_RMC14/Interface/xeno_hud.rsi"), state);
        var texture = _sprite.GetFrame(icon, _timing.CurTime);

        var bounds = sprite.Bounds;
        var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height + xeno.HudOffset.Y;
        var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width + xeno.HudOffset.X;

        var position = new Vector2(xOffset, yOffset);
        handle.DrawTexture(texture, position);
    }

    private void UpdateHypertension(Entity<XenoComponent, SpriteComponent> ent, DrawingHandleWorld handle)
    {
        var (uid, xeno, sprite) = ent;
        if (!_hyperQuery.TryComp(uid, out var hyper))
            return;

        var level = Math.Clamp(hyper.Stacks, 0, hyper.MaxStacks);
        var icon = new Rsi(_rsiPathHypertension, $"hypertension_{level}");
        var texture = _sprite.GetFrame(icon, _timing.CurTime);

        var bounds = sprite.Bounds;
        var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height + xeno.HudOffset.Y - 0.25f;
        var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width + xeno.HudOffset.X + (float) texture.Width / EyeManager.PixelsPerMeter + 0.15f;

        handle.DrawTexture(texture, new Vector2(xOffset, yOffset));
    }

    private void UpdateShields(Entity<XenoComponent, SpriteComponent> ent, DrawingHandleWorld handle)
    {
        var (uid, xeno, sprite) = ent;

        FixedPoint2 shieldAmount = 0;

        // Check for regular xeno shield
        if (!_xenoShieldQuery.TryComp(uid, out var xenoShield))
            return;

        FixedPoint2? critThresholdNullable = null;
        FixedPoint2? deadThresholdNullable = null;
        if (_mobThresholdsQuery.TryComp(uid, out var mobThresholds))
        {
            _mobThresholds.TryGetThresholdForState(uid, MobState.Critical, out critThresholdNullable, mobThresholds);
            _mobThresholds.TryGetDeadThreshold(uid, out deadThresholdNullable, mobThresholds);
        }

        critThresholdNullable ??= deadThresholdNullable;
        if (critThresholdNullable == null)
            return;

        var shield = _shield.GetTotalShieldValue((uid, xenoShield));
        var max = critThresholdNullable.Value.Double();
        var level = ContentHelpers.RoundToLevels(shield.Double(), max, 11);
        var name = level > 0 ? $"{level * 10}" : "0";
        var state = $"xenoshield{name}";
        var icon = new Rsi(new ResPath("/Textures/_RMC14/Interface/xeno_hud.rsi"), state);
        var texture = _sprite.GetFrame(icon, _timing.CurTime);

        var bounds = sprite.Bounds;
        var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float)texture.Height / EyeManager.PixelsPerMeter * bounds.Height + xeno.HudOffset.Y;
        var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float)texture.Width / EyeManager.PixelsPerMeter * bounds.Width + xeno.HudOffset.X;

        var position = new Vector2(xOffset, yOffset);
        handle.DrawTexture(texture, position);
    }

    private void UpdateEnergy(Entity<XenoComponent, SpriteComponent> ent, DrawingHandleWorld handle)
    {
        if (!_xenoEnergyQuery.TryComp(ent, out var comp) ||
            comp.Max == 0)
        {
            return;
        }

        UpdatePurpleBar(ent, handle, comp.Current, comp.Max, comp.GenerationCap);
    }

    private void UpdatePurpleBar(Entity<XenoComponent, SpriteComponent> ent, DrawingHandleWorld handle, double energy, double max, int? generationCap)
    {
        var (_, xeno, sprite) = ent;
        var level = ContentHelpers.RoundToLevels(energy, max, 11);
        var name = level > 0 ? $"{level * 10}" : "0";
        var state = $"xenoenergy{name}";
        var icon = new Rsi(new ResPath("/Textures/_RMC14/Interface/xeno_hud.rsi"), state);
        var texture = _sprite.GetFrame(icon, _timing.CurTime);

        var bounds = sprite.Bounds;
        var yOffset = (bounds.Height + sprite.Offset.Y) / 2f - (float) texture.Height / EyeManager.PixelsPerMeter * bounds.Height + xeno.HudOffset.Y;
        var xOffset = (bounds.Width + sprite.Offset.X) / 2f - (float) texture.Width / EyeManager.PixelsPerMeter * bounds.Width + xeno.HudOffset.X;

        var position = new Vector2(xOffset, yOffset);
        handle.DrawTexture(texture, position);

        if (generationCap != null && energy >= generationCap)
        {
            var level2 = ContentHelpers.RoundToLevels(generationCap.Value, max, 11);
            var name2 = level2 > 0 ? $"{level2 * 10}" : "0";
            var state2 = $"cap{name2}";
            var icon2 = new Rsi(new ResPath("/Textures/_RMC14/Interface/xeno_hud.rsi"), state2);
            var texture2 = _sprite.GetFrame(icon2, _timing.CurTime);
            handle.DrawTexture(texture2, position);
        }
    }
}
