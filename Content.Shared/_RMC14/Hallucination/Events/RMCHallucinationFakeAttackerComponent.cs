using Content.Shared.StatusEffect;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeAttackerComponent : Component
{
    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan ProcessEvery = TimeSpan.FromSeconds(0.5);

    [DataField]
    public TimeSpan SyncEvery = TimeSpan.FromSeconds(0.25);

    [DataField]
    public TimeSpan ClonesRefreshEvery = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan Fade = TimeSpan.FromSeconds(1);

    [DataField]
    public float Speed = 4f / 3f;

    [DataField]
    public float SpawnDistance = 10;

    [DataField]
    public float CrossRange = 0.5f;

    [DataField]
    public float HitBackRange = 1.5f;

    [DataField]
    public float HitBackCooldownMultiplier = 0.75f;

    [DataField]
    public float FootstepVolume = 1.5f;

    [DataField]
    public float SkipTurnChance = 0.5f;

    [DataField]
    public float HitChance = 0.15f;

    [DataField]
    public float BackOffChance = 0.15f;

    [DataField]
    public float StumbleChance = 0.3f;

    [DataField]
    public TimeSpan SpeakMin = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan SpeakMax = TimeSpan.FromSeconds(10);

    [DataField]
    public float SpeakRange = 7;

    [DataField]
    public List<string> Lines = new()
    {
        "Your one of them, {0}!",
        "I know what you did!",
        "Stay still!",
        "Its inside you, I have to get it out!",
        "You wont get away this time!",
        "You left us to die!",
        "Come here!",
        "This is for the squad!",
        "I see you, {0}...",
        "Nobody's coming to save you.",
    };

    [DataField]
    public SoundSpecifier WeaponHitSound = new SoundCollectionSpecifier("RMCHallucinationWeaponHit");

    [DataField]
    public SoundSpecifier PunchSound = new SoundCollectionSpecifier("RMCHallucinationPunch");

    [DataField]
    public float BlurChance = 0.2f;

    [DataField]
    public TimeSpan BlurDuration = TimeSpan.FromSeconds(6);

    [DataField]
    public ProtoId<StatusEffectPrototype> BlurStatus = "Blinded";

    [DataField]
    public float BloodChance = 0.33f;

    [DataField]
    public TimeSpan BloodLifetime = TimeSpan.FromSeconds(30);

    [DataField]
    public RMCHallucinationRandomVisual Blood = RMCHallucinationRandomVisual.Blood();
}
