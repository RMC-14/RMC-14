using System;
using Content.Shared._RMC14.Vehicle;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._RMC14.Vehicle;

public sealed partial class VehicleAudioRelaySystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float MuffleVolumeDb = -8f;
    private const float MaxFalloffDb = -20f;

    public override void Initialize()
    {
        SubscribeLocalEvent<AudioComponent, MoveEvent>(OnAudioMove);
    }

    private void OnAudioMove(Entity<AudioComponent> ent, ref MoveEvent args)
    {
        var comp = ent.Comp;
        if (comp.Global || comp.Params.Loop || comp.FileName.Length == 0)
            return;

        var soundMap = _transform.GetMapId(args.NewPosition);
        if (soundMap == MapId.Nullspace)
            return;

        var maxDistance = comp.Params.MaxDistance;
        if (maxDistance <= 0f)
            maxDistance = AudioParams.Default.MaxDistance;

        if (_transform.GetMap(ent.Owner) is { } soundMapUid &&
            TryComp(soundMapUid, out VehicleInteriorLinkComponent? interiorLink))
        {
            RelayInteriorToOutsideViewers(interiorLink.Vehicle, comp, args.NewPosition, maxDistance);
            return;
        }

        var links = EntityQueryEnumerator<VehicleInteriorLinkComponent>();
        while (links.MoveNext(out _, out var link))
        {
            var vehicle = link.Vehicle;
            if (Deleted(vehicle) || !TryComp(vehicle, out VehicleInteriorComponent? interior))
                continue;

            if (interior.Passengers.Count == 0 && interior.Xenos.Count == 0)
                continue;

            if (!TryComp(vehicle, out TransformComponent? vehicleXform) || vehicleXform.MapID != soundMap)
                continue;

            if (!args.NewPosition.TryDistance(EntityManager, _transform, vehicleXform.Coordinates, out var distance) ||
                distance > maxDistance)
            {
                continue;
            }

            RelayToOccupants(interior, comp, distance, maxDistance);
        }
    }

    private void RelayInteriorToOutsideViewers(EntityUid vehicle, AudioComponent source, EntityCoordinates position, float maxDistance)
    {
        if (Deleted(vehicle) || !TryComp(vehicle, out VehicleInteriorComponent? interior))
            return;

        if (interior.Passengers.Count == 0 && interior.Xenos.Count == 0)
            return;

        var soundPosition = _transform.ToMapCoordinates(position);
        var specifier = new ResolvedPathSpecifier(source.FileName);

        foreach (var occupant in interior.Passengers)
        {
            RelayInteriorToOccupant(occupant, source, specifier, soundPosition, maxDistance);
        }

        foreach (var occupant in interior.Xenos)
        {
            RelayInteriorToOccupant(occupant, source, specifier, soundPosition, maxDistance);
        }
    }

    private void RelayInteriorToOccupant(
        EntityUid occupant,
        AudioComponent source,
        ResolvedSoundSpecifier specifier,
        MapCoordinates soundPosition,
        float maxDistance)
    {
        if (TerminatingOrDeleted(occupant) ||
            !IsListeningOutside(occupant) ||
            !TryComp(occupant, out ActorComponent? actor))
        {
            return;
        }

        var occupantPosition = _transform.GetMapCoordinates(occupant);
        if (occupantPosition.MapId != soundPosition.MapId)
            return;

        var distance = (occupantPosition.Position - soundPosition.Position).Length();
        if (distance > maxDistance)
            return;

        var falloff = Math.Clamp(distance / maxDistance, 0f, 1f) * MaxFalloffDb;
        var sourceParams = source.Params;
        _audio.PlayGlobal(specifier, actor.PlayerSession, sourceParams.WithVolume(sourceParams.Volume + falloff));
    }

    private void RelayToOccupants(VehicleInteriorComponent interior, AudioComponent source, float distance, float maxDistance)
    {
        var specifier = new ResolvedPathSpecifier(source.FileName);
        var falloff = Math.Clamp(distance / maxDistance, 0f, 1f) * MaxFalloffDb;
        var sourceParams = source.Params;
        var audioParams = sourceParams.WithVolume(sourceParams.Volume + falloff + MuffleVolumeDb);

        foreach (var occupant in interior.Passengers)
        {
            RelayToOccupant(occupant, specifier, audioParams);
        }

        foreach (var occupant in interior.Xenos)
        {
            RelayToOccupant(occupant, specifier, audioParams);
        }
    }

    private void RelayToOccupant(EntityUid occupant, ResolvedSoundSpecifier specifier, AudioParams audioParams)
    {
        if (TerminatingOrDeleted(occupant) ||
            !TryComp(occupant, out ActorComponent? actor) ||
            IsListeningOutside(occupant))
        {
            return;
        }

        _audio.PlayGlobal(specifier, actor.PlayerSession, audioParams);
    }

    private bool IsListeningOutside(EntityUid occupant)
    {
        return TryComp(occupant, out VehicleViewToggleComponent? toggle) && toggle.IsOutside;
    }
}
