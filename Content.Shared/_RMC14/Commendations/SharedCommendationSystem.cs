using System.Linq;
using Content.Shared._RMC14.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Commendations;

public abstract partial class SharedCommendationSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;

    protected readonly List<RoundCommendationEntry> RoundCommendations = new();

    public int CharacterLimit { get; private set; }
    public int MinCharacterLimit { get; private set; }

    /// <summary>
    /// List of entity prototype IDs for medals that can be awarded.
    /// This is the single source of truth for standard awardable medals.
    /// </summary>
    protected static readonly IReadOnlyList<EntProtoId> AwardableMedalIds = new[]
    {
        new EntProtoId("RMCMedalGoldExceptionalHeroism"),
        new EntProtoId("RMCMedalSilverValor"),
        new EntProtoId("RMCMedalBronzeDistinguishedConduct"),
        new EntProtoId("RMCMedalBronzeHeart")
    };

    /// <summary>
    /// List of entity prototype IDs for special medals that can be awarded.
    /// </summary>
    protected static readonly IReadOnlyList<EntProtoId> SpecialMedalIds = new[]
    {
        new EntProtoId("RMCMedalHighCommandHonor")
    };

    protected static readonly IReadOnlyList<EntProtoId> JellyIds = new[]
    {
        new EntProtoId("RMCJellySlaughter"),
        new EntProtoId("RMCJellyResilience"),
        new EntProtoId("RMCJellySabotage"),
        new EntProtoId("RMCJellyProliferation"),
        new EntProtoId("RMCJellyRejuvenation")
    };

    protected static readonly IReadOnlyList<EntProtoId> SpecialJellyIds = new[]
    {
        new EntProtoId("RMCJellySupremacy")
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<CommendationReceiverComponent, PlayerAttachedEvent>(OnCommendationReceiverPlayerAttached);

        Subs.CVar(_config, RMCCVars.RMCCommendationMaxLength, v => CharacterLimit = v, true);
        Subs.CVar(_config, RMCCVars.RMCCommendationMinLength, v => MinCharacterLimit = v, true);
    }

    /// <summary>
    /// Gets the list of entity prototype IDs for standard medals that can be awarded.
    /// </summary>
    public IReadOnlyList<EntProtoId> GetAwardableMedalIds()
    {
        return AwardableMedalIds;
    }

    /// <summary>
    /// Gets the list of entity prototype IDs for special medals.
    /// </summary>
    public IReadOnlyList<EntProtoId> GetSpecialMedalIds()
    {
        return SpecialMedalIds;
    }

    public IReadOnlyList<EntProtoId> GetJellyIds()
    {
        return JellyIds;
    }

    public IReadOnlyList<EntProtoId> GetSpecialJellyIds()
    {
        return SpecialJellyIds;
    }

    // Regular awards first, then special awards.
    public List<EntProtoId> GetAwardIds(CommendationType type)
    {
        return type switch
        {
            CommendationType.Medal => AwardableMedalIds.Concat(SpecialMedalIds).ToList(),
            CommendationType.Jelly => JellyIds.Concat(SpecialJellyIds).ToList(),
            _ => new List<EntProtoId>(),
        };
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        RoundCommendations.Clear();
    }

    private void OnCommendationReceiverPlayerAttached(Entity<CommendationReceiverComponent> ent, ref PlayerAttachedEvent args)
    {
        ent.Comp.LastPlayerId = args.Player.UserId.UserId.ToString();
    }

    public bool ValidCommendation(
        Entity<CommendationGiverComponent?, ActorComponent?> giver,
        Entity<CommendationReceiverComponent?> receiver,
        string text)
    {
        if (!Resolve(giver, ref giver.Comp1, ref giver.Comp2, false) ||
            !Resolve(receiver, ref receiver.Comp, false) ||
            receiver.Comp.LastPlayerId == null)
        {
            return false;
        }

        text = text.Trim();
        if (string.IsNullOrWhiteSpace(text))
            return false;

        return true;
    }

    public virtual void GiveCommendation(
        Entity<CommendationGiverComponent?, ActorComponent?> giver,
        Entity<CommendationReceiverComponent?> receiver,
        string name,
        string text,
        CommendationType type,
        EntProtoId? commendationPrototypeId = null)
    {
    }

    public virtual void GiveCommendationByLastPlayerId(
        Entity<CommendationGiverComponent?, ActorComponent?> giver,
        string lastPlayerId,
        string receiverName,
        string name,
        string text,
        CommendationType type,
        EntProtoId? commendationPrototypeId = null)
    {
    }

    public IReadOnlyList<Commendation> GetCommendations()
    {
        return RoundCommendations.Select(e => e.Commendation).ToList();
    }

    public IReadOnlyList<RoundCommendationEntry> GetRoundCommendationEntries()
    {
        return RoundCommendations;
    }

    public void AddRoundCommendation(RoundCommendationEntry entry)
    {
        RoundCommendations.Add(entry);
    }
}
