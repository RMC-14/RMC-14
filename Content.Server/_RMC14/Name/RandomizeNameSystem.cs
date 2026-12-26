using Content.Shared.DetailExaminable;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;

namespace Content.Server._RMC14.Name;

public sealed partial class RandomizeNameSystem : EntitySystem
{
    [Dependency] private MetaDataSystem _metaData = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RandomizeNameComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<RandomizeNameComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<HumanoidAppearanceComponent>(ent, out var appearance))
        {
            var name = HumanoidCharacterProfile.GetName(appearance.Species, appearance.Gender);
            _metaData.SetEntityName(ent, name);
        }

        RemComp<DetailExaminableComponent>(ent);
        RemComp<RandomizeNameComponent>(ent);
    }
}
