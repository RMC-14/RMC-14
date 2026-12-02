using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Access;

public sealed class RMCAccessSystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _access = default!;

    public bool HasAccessLevel(EntityUid user, ProtoId<AccessLevelPrototype> accessLevel)
    {
        var accessSources = _access.FindPotentialAccessItems(user);
        var access = _access.FindAccessTags(user, accessSources);
        _access.FindStationRecordKeys(user, out _, accessSources);

        return access.Contains(accessLevel);
    }
}
