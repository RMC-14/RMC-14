using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCFoamingReactionEffect : RMCReactionIndicatorEffect<RMCFoamingReactionEffect>
{
    [DataField]
    public float Range = 1.5f;

    [DataField]
    public float MissChance = 0.2f;

    [DataField]
    public FixedPoint2 MinVolume = 5;

    [DataField]
    public int MinSplash = 4;

    [DataField]
    public int MaxSplash = 6;

    [DataField]
    public SlotFlags ArmorSlots = SlotFlags.OUTERCLOTHING | SlotFlags.INNERCLOTHING;

    [DataField]
    public float BioArmorMultiplier = 2;

    [DataField]
    public List<string> Chunks = new() { "chunk", "drop", "lump" };

    [DataField]
    public List<string> Foams = new() { "foam", "bubbles", "froth" };

    [DataField]
    public SoundSpecifier? SplashSound = new SoundCollectionSpecifier("XenoAcidSizzle");

    [DataField]
    public Color CorrosiveFlashColor = Color.Red;
}
